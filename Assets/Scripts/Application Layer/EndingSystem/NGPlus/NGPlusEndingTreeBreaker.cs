using PresentationLayer.VFX;
using UnityEngine;

/// <summary>
/// [새 게임+ 전용] 프로펠러기 날개에 부딪힌 나무를 부순다. 본편 나무 사망 이펙트(InDungeonVFXManager와 같은 프리팹·같은 색 규칙)를 그대로 내고,
/// 파괴 소리는 엔딩 음악을 가리지 않게 30% 크기로 낸다. 이펙트는 스테이지마다 처음 쓸 때 만들고 Dispose로 지운다.
/// </summary>
public sealed class NGPlusEndingTreeBreaker
{
    // 날개가 닿는 거리(길 가운데에서 나무 밑동까지 칸 수). 날개 끝은 2.8칸이고 밑동에서 반 칸 남짓은 수관이 닿는다.
    private const int WingReachCells = 3;
    // 날개 앞날이 바퀴보다 앞서는 줄 수 / 날개 뒤로 다시 심긴 나무를 살피는 줄 수
    private const float WingLeadRows = 1.2f;
    private const int WingTailRows = 1;
    private const float BreakVolume = 0.3f;
    // 여러 그루가 한꺼번에 부서져도 소리는 이 간격으로만 낸다.
    private const float SoundInterval = 0.06f;
    private const int EmitterCapacity = 24;
    // 이펙트를 부서진 나무 바로 앞에 그린다.
    private const int SortingAhead = 40;

    private readonly EndingForest forest;
    private readonly NGPlusEndingSet set;
    private readonly SharedBurstEmitter[] tops = new SharedBurstEmitter[4];
    private readonly SharedBurstEmitter[] bottoms = new SharedBurstEmitter[4];
    private SharedBurstEmitter leafImpact;
    private int lastRow = int.MinValue;
    private float lastSoundTime = float.NegativeInfinity;

    public NGPlusEndingTreeBreaker(EndingForest _forest, NGPlusEndingSet _set)
    {
        forest = _forest;
        set = _set;
    }

    /// <summary>출발하기 전에 이미 지나온 자리의 나무를 소리·연출 없이 치운다.</summary>
    public void ClearBehind(float _row, int _rowsBehind)
    {
        lastRow = Mathf.FloorToInt(_row + WingLeadRows);
        forest.BreakTreesAcrossRoad(lastRow - _rowsBehind, lastRow, WingReachCells, null);
    }

    /// <summary>비행기가 _row까지 왔다. 지난번 뒤로 날개가 지나간 줄의 나무를 부순다.</summary>
    public void Advance(float _row)
    {
        int row = Mathf.FloorToInt(_row + WingLeadRows);
        int from = Mathf.Min(lastRow + 1, row - WingTailRows - 1);
        lastRow = row;
        forest.BreakTreesAcrossRoad(from, row, WingReachCells, Break);
    }

    private void Break(TreeVisualComponent _tree, int _stage)
    {
        TreeDeadVfxPose pose = TreeDeadVfxPose.From(_tree);
        int order = -Mathf.RoundToInt(pose.bottomPosition.y * 100f) + SortingAhead;

        if (_stage <= 0)
        {
            // 1스테이지: 나무 색으로 칠한 수관·밑동 + 고유 색 임팩트
            Emit(ref tops[0], set.leafTop, pose.topPosition, order, true, pose.topColor);
            Emit(ref bottoms[0], set.leafBottom, pose.bottomPosition, order, true, pose.bottomColor);
            Emit(ref leafImpact, set.leafImpact, pose.topPosition, order, false, default);
        }
        else if (_stage < tops.Length)
        {
            Emit(ref tops[_stage], Pick(set.stageTops, _stage - 1), pose.topPosition, order, false, default);
            Emit(ref bottoms[_stage], Pick(set.stageBottoms, _stage - 1), pose.bottomPosition, order, false, default);
        }

        if (Time.time - lastSoundTime < SoundInterval) return;
        lastSoundTime = Time.time;
        Sound.Play(SoundID.TreeDead, pose.bottomPosition, BreakVolume);
    }

    private static ParticleSystem Pick(ParticleSystem[] _prefabs, int _index)
    {
        return null != _prefabs && _index < _prefabs.Length ? _prefabs[_index] : null;
    }

    private static void Emit(ref SharedBurstEmitter _emitter, ParticleSystem _prefab, Vector3 _position, int _order, bool _bTint, ParticleColorSet _color)
    {
        if (null == _prefab) return;
        if (null == _emitter) _emitter = new SharedBurstEmitter(_prefab, EmitterCapacity, "NGPlusEnding_" + _prefab.name);
        if (null == _emitter.RootObject) return;

        // 길이 화면 아래로 계속 이어져 정렬 순서가 크게 바뀌므로 이펙트도 부서진 나무 자리를 따라간다.
        ParticleSystemRenderer[] renderers = _emitter.RootObject.GetComponentsInChildren<ParticleSystemRenderer>(true);
        for (int i = 0; i < renderers.Length; i++) renderers[i].sortingOrder = _order + i;

        // 이미터 뿌리는 회전 없이 놓여 있고 나무도 서 있으므로 회전은 넣지 않는다.
        _emitter.Emit(_position, Quaternion.identity, _bTint, _color.startColor, _color.overrideChildrenColor);
    }

    public void Dispose()
    {
        for (int i = 0; i < tops.Length; i++)
        {
            tops[i]?.Dispose();
            bottoms[i]?.Dispose();
            tops[i] = null;
            bottoms[i] = null;
        }
        leafImpact?.Dispose();
        leafImpact = null;
    }
}
