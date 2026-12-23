using System.Collections.Generic;
using PresentationLayer.VFX;
using UnityEngine;

/// <summary>
/// [새 게임+ 전용] 2스테이지 전리품(몽글 씨앗+/꽃+/나무+) 효과. 나무를 벌목하면 확률로 폭발하고, 그 자리에 몽글포자 장판이 깔린다.
/// 발동 확률과 조건은 본편 포자 대폭발과 같고(InDungeonObjectManager.OnTreeDead), 발동한 뒤의 판정·소리·연출은 모두 여기서 맡는다.
///
///  - 폭발: 이펙트가 터지는 순간(VFX_NGPlusSporeField.BurstDelay) 범위 안 나무에 한 번 피해를 준다.
///  - 장판: 포자가 쏟아진 뒤 NGPlusTuning.SporeFieldTickPeriod마다 물결이 가운데서 바깥으로 지나가며, 물결이 닿는 순간 나무에 피해를 준다.
///  - 폭발이나 장판에 한 번이라도 닿은 나무는 포자막·배리어가 깨지고(다시 돋지 않는다), 이후 받는 피해가 영구히 늘어난다.
///  - 겹친 장판은 저마다 피해를 준다. 피해 증폭은 겹치지 않고 큰 값만 남는다(TreeObj.ApplySporeDamageAmplify).
///
/// 숲에 들어올 때 새 게임+이고 전리품이 있을 때만 만들어지고(Prepare), 씬이 내려가면 함께 사라진다. 할 일이 없으면 Update가 바로 끝난다.
/// </summary>
public sealed class NGPlusSporeFieldSystem : MonoBehaviour
{
    // 폭발음 음원은 재생 후 약 0.1초에 터지는 소리가 시작된다(본편 포자 대폭발과 같은 음원).
    private const float SoundLead = 0.1f;

    private struct Field
    {
        public Vector3 center;
        public int tier;
        public float burstAt;
        public bool bSoundPlayed;
        public bool bBurstDone;
        public int tick;      // 지금 지나가는(또는 다음) 물결 번호
        public int tickCount;
        public float swept;   // 이번 물결이 이미 지나간 거리(가운데 0 ~ 가장자리 1). 음수면 아직 시작하지 않았다.
    }

    private static NGPlusSporeFieldSystem instance;

    private readonly List<Field> fields = new List<Field>(16);
    private readonly List<IStaticCollidable> scanResults = new List<IStaticCollidable>(128);
    private uint playCount;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        instance = null;
    }

    /// <summary>첫 발동 프레임에 메쉬를 만들지 않게 숲 입장 때 미리 만들어 둔다. 재질이 없으면 연출 없이 판정만 돈다.</summary>
    public static void Prepare(Material _material)
    {
        GetOrCreate();
        VFX_NGPlusSporeField.Prepare(_material);
    }

    /// <summary>폭발 하나를 시작한다. 판정은 벌목 판정 루프 밖(다음 Update부터)에서 일어난다.</summary>
    public static void Trigger(Vector3 _center, int _tier, int _treeLayerMask, InDungeonVFXManager _vfxManager, ITilemapDataProvider _ground)
    {
        GetOrCreate().Begin(_center, Mathf.Clamp(_tier, 1, 3), _treeLayerMask, _vfxManager, _ground);
    }

    /// <summary>기다리던 폭발과 남은 장판을 모두 지운다(던전 정리).</summary>
    public static void StopAll()
    {
        if (null != instance) instance.fields.Clear();
        VFX_NGPlusSporeField.StopAll();
    }

    /// <summary>
    /// 2-3에서는 이 전리품을 반드시 얻고 졸업하도록, 이번 방문에서 이만큼 베면 확률과 무관하게 떨어뜨린다
    /// (본편은 3-1부터 보장한다). _killCount는 이번 방문에서 드랍 굴림을 한 나무 수.
    /// </summary>
    public static bool IsLootGuaranteed(ForestType _forest, int _killCount)
    {
        return ForestType.FluffySporeForest_3 == _forest && NGPlusTuning.SporeSeedGuaranteeKills <= _killCount;
    }

    private static NGPlusSporeFieldSystem GetOrCreate()
    {
        if (null == instance) instance = new GameObject("[NGPlus] SporeFieldSystem").AddComponent<NGPlusSporeFieldSystem>();
        return instance;
    }

    private int treeLayerMask;

    private void Begin(Vector3 _center, int _tier, int _treeLayerMask, InDungeonVFXManager _vfxManager, ITilemapDataProvider _ground)
    {
        treeLayerMask = _treeLayerMask;

        float duration = NGPlusTuning.SporeFieldDuration(_tier);
        fields.Add(new Field
        {
            center = _center,
            tier = _tier,
            burstAt = Time.time + VFX_NGPlusSporeField.BurstDelay,
            tickCount = Mathf.RoundToInt(duration / NGPlusTuning.SporeFieldTickPeriod),
            swept = -1f,
        });

        if (null != _vfxManager) _vfxManager.PlaySporeBigExplosionVFX(_center, NGPlusTuning.SporeBurstRange * VFX_NGPlusSporeField.BurstRangeScale, _tier);
        VFX_NGPlusSporeField.Play(_center, NGPlusTuning.SporeFieldRange, duration, _tier, NextSeed(_center), _ground);
    }

    // 본편의 전역 난수 순서를 건드리지 않도록 자리와 발동 횟수로 씨앗을 만든다.
    private uint NextSeed(Vector3 _center)
    {
        unchecked
        {
            uint h = ++playCount * 2654435761u;
            h ^= (uint)Mathf.RoundToInt(_center.x * 32f) * 73856093u;
            h ^= (uint)Mathf.RoundToInt(_center.y * 32f) * 19349663u;
            h ^= (uint)Time.frameCount * 83492791u;
            return h | 1u;
        }
    }

    private void Update()
    {
        if (0 == fields.Count) return;

        // 진행 상태는 늘 때리기 전에 적어 둔다. 때리는 도중 문제가 생기거나 던전이 정리돼도 같은 타격을 되풀이하지 않는다.
        float now = Time.time;
        for (int i = 0; i < fields.Count; i++)
        {
            Field field = fields[i];

            if (false == field.bSoundPlayed && field.burstAt - SoundLead <= now)
            {
                field.bSoundPlayed = true;
                fields[i] = field;
                Sound.Play(SoundID.SporeBigExplosion, field.center);
            }

            if (false == field.bBurstDone && field.burstAt <= now)
            {
                field.bBurstDone = true;
                fields[i] = field;
                Strike(field.center, NGPlusTuning.SporeBurstRange, -1f, 1f, NGPlusTuning.SporeBurstDamage(field.tier), field.tier, true);
            }

            // 물결은 앞 프레임까지 지나간 거리와 지금 거리 사이의 나무만 때린다. 프레임이 길어져도 빠뜨리거나 두 번 때리지 않는다.
            while (true == field.bBurstDone && field.tick < field.tickCount && i < fields.Count)
            {
                float front = (now - field.burstAt - VFX_NGPlusSporeField.FirstTickDelay - field.tick * NGPlusTuning.SporeFieldTickPeriod) / VFX_NGPlusSporeField.WaveTime;
                if (front < 0f) break;

                front = Mathf.Min(front, 1f);
                float from = field.swept;
                bool bWaveDone = 1f <= front;
                if (true == bWaveDone) field.tick++;
                field.swept = (true == bWaveDone) ? -1f : front;
                fields[i] = field;

                Strike(field.center, NGPlusTuning.SporeFieldRange, from, front, NGPlusTuning.SporeFieldTickDamage(field.tier), field.tier, false);
                if (false == bWaveDone) break;
            }
        }

        for (int i = fields.Count - 1; 0 <= i; i--)
        {
            if (fields[i].tickCount <= fields[i].tick) fields.RemoveAt(i);
        }
    }

    // 등각 타원(가로 반지름 _range) 안에서 가운데부터의 거리가 (_from, _to]인 나무를 때린다. 거리는 가운데 0 ~ 가장자리 1.
    private void Strike(Vector3 _center, float _range, float _from, float _to, float _damage, int _tier, bool _bBurst)
    {
        if (null == CollisionSystem.Instance) return;

        float damageAmplify = NGPlusTuning.SporeDamageAmplify(_tier);
        bool bHaptic = _bBurst;

        // 이번에 쓰러지는 나무들의 타일맵 쓰기를 한 번에 반영한다(TreeTileWriteBatch 참고).
        TreeTileWriteBatch.Begin();
        try
        {
            CollisionSystem.Instance.GetCollidablesInRadius(_center, _range, treeLayerMask, scanResults);

            for (int i = 0; i < scanResults.Count; i++)
            {
                if (false == (scanResults[i] is TreeObj tree) || false == tree.bCanApplyDamage) continue;

                Vector3 position = tree.transform.position;
                float dx = position.x - _center.x;
                float dy = (position.y - _center.y) * 2f;
                float distance = Mathf.Sqrt(dx * dx + dy * dy) / _range;
                if (distance <= _from || _to < distance) continue;

                // 막을 먼저 걷어, 이어지는 피해가 막에 흡수되지 않고 체력에 들어가게 한다(유성우와 같은 순서).
                tree.BreakSporeShield();
                tree.BreakBarrier(_center);

                if (true == _bBurst)
                {
                    // 진동은 폭발 한 번에 한 번만 낸다.
                    tree.TakeDamage(_damage, bHaptic);
                    bHaptic = false;
                }
                else
                {
                    tree.TakeNGPlusSplashDamage(_damage, false);
                }

                // 맞은 뒤에 건다(처음 닿은 타격은 늘리지 않는다). 이 타격으로 쓰러져 풀로 돌아간 나무는 다시 쓰일 때 지워진다.
                tree.ApplySporeDamageAmplify(damageAmplify);
            }
        }
        finally
        {
            TreeTileWriteBatch.End();
            scanResults.Clear();
        }
    }
}
