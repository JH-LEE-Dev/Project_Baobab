using System.Collections.Generic;
using UnityEngine;

namespace PresentationLayer.VFX
{
    /// <summary>
    /// [새 게임+ 전용] 블랙홀이 끌어당기는 동안 나무의 바람 흔들림을 점점 격하게 만든다. 나무 셰이더가 이미 가진 흔들림 값만 속성 블록으로 바꾸고
    /// (재질·게임 판정·나무 위치는 그대로), 끝나면 재질 값으로 되돌린다.
    ///
    /// 셰이더의 흔들림은 sin(시간 x 속도 + 위상)이라 속도를 그냥 바꾸면 나무가 툭 튄다. 바꾸는 순간 시간 x 속도가 정확히 2π의 배수만큼
    /// 달라지는 속도를 골라, 지금 기운 자세 그대로 이어서 빨라지게 한다. 흔들리는 폭은 부르는 쪽이 매 프레임 정한다.
    /// </summary>
    public sealed class NGPlusTreePullSway
    {
        // 격하게 흔들릴 때의 빠르기(라디안/초)와 가장 크게 기우는 각(도)
        private const float MainSpeed = 10.5f;
        private const float DetailSpeed = 23f;
        private const float MaxRotation = 5.5f;
        private const float MaxDetailWeight = 0.55f;

        private static readonly int RotationID = Shader.PropertyToID("_SwayRotationAmplitude");
        private static readonly int MainSpeedID = Shader.PropertyToID("_SwayMainSpeed");
        private static readonly int DetailSpeedID = Shader.PropertyToID("_SwayDetailSpeed");
        private static readonly int DetailWeightID = Shader.PropertyToID("_SwayDetailWeight");

        private static readonly List<SpriteRenderer> shadowBuffer = new List<SpriteRenderer>(2);
        private static MaterialPropertyBlock block;

        private readonly List<SpriteRenderer> renderers = new List<SpriteRenderer>(8);
        // renderers에서 이 번호부터는 블록이 없던 그림자. 나무가 그림자의 블록은 비워 주지 않으므로 끝날 때 여기서 비운다.
        private int emptyFrom;
        private float startTime = -1f;
        private float applied = -1f;

        /// <summary>나무 한 그루의 흔들림을 잡는다. _now는 셰이더 시간과 같은 Time.time.</summary>
        public void Begin(TreeVisualComponent _visual, float _now)
        {
            End();
            if (null == _visual) return;

            _visual.CollectLaunchRenderers(renderers, shadowBuffer);
            for (int i = 0; i < shadowBuffer.Count; i++)
            {
                if (true == shadowBuffer[i].HasPropertyBlock()) renderers.Add(shadowBuffer[i]);
            }
            emptyFrom = renderers.Count;
            for (int i = 0; i < shadowBuffer.Count; i++)
            {
                if (false == shadowBuffer[i].HasPropertyBlock()) renderers.Add(shadowBuffer[i]);
            }
            shadowBuffer.Clear();
            startTime = _now;
            applied = -1f;
        }

        /// <summary>격한 정도(0 ~ 1)를 맞춘다. 나무가 블록을 비울 수 있으므로(번쩍임이 끝날 때 등) 매 프레임 부른다. 바뀐 것이 없는 그림은 건너뛴다.</summary>
        public void Apply(float _strength)
        {
            bool bChanged = applied != _strength;
            applied = _strength;
            block ??= new MaterialPropertyBlock();
            for (int i = 0; i < renderers.Count; i++)
            {
                SpriteRenderer renderer = renderers[i];
                if (null == renderer) continue;

                Material material = renderer.sharedMaterial;
                if (null == material || false == material.HasFloat(RotationID)) continue;

                renderer.GetPropertyBlock(block);
                if (false == bChanged && true == block.HasFloat(RotationID)) continue;

                block.SetFloat(RotationID, Mathf.Lerp(material.GetFloat(RotationID), MaxRotation, _strength));
                block.SetFloat(DetailWeightID, Mathf.Lerp(material.GetFloat(DetailWeightID), MaxDetailWeight, _strength));
                block.SetFloat(MainSpeedID, MatchSpeed(material.GetFloat(MainSpeedID), MainSpeed));
                block.SetFloat(DetailSpeedID, MatchSpeed(material.GetFloat(DetailSpeedID), DetailSpeed));
                renderer.SetPropertyBlock(block);
            }
        }

        /// <summary>재질이 가진 원래 흔들림으로 되돌린다.</summary>
        public void End()
        {
            if (startTime >= 0f)
            {
                block ??= new MaterialPropertyBlock();
                for (int i = 0; i < renderers.Count; i++)
                {
                    SpriteRenderer renderer = renderers[i];
                    Material material = null != renderer ? renderer.sharedMaterial : null;
                    if (null == material || false == material.HasFloat(RotationID)) continue;

                    if (emptyFrom <= i)
                    {
                        renderer.SetPropertyBlock(null);
                        continue;
                    }

                    renderer.GetPropertyBlock(block);
                    block.SetFloat(RotationID, material.GetFloat(RotationID));
                    block.SetFloat(DetailWeightID, material.GetFloat(DetailWeightID));
                    block.SetFloat(MainSpeedID, material.GetFloat(MainSpeedID));
                    block.SetFloat(DetailSpeedID, material.GetFloat(DetailSpeedID));
                    renderer.SetPropertyBlock(block);
                }
            }
            renderers.Clear();
            startTime = -1f;
        }

        // startTime에서 원래 속도와 자세가 똑같아지는 속도 중 _target에 가장 가까운 것
        private float MatchSpeed(float _original, float _target)
        {
            if (startTime < 1f) return _target;

            float turn = 2f * Mathf.PI / startTime;
            return _original + Mathf.Round((_target - _original) / turn) * turn;
        }
    }
}
