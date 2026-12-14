using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;

namespace PresentationLayer.VFX
{
    /// <summary>
    /// 희귀 노드 장식 공유 층 두 장(뒤 층 / 앞 층)의 조정자. AbilityContent(moveTarget)에 붙어 확대·이동을 그대로 따라간다.
    /// - 뒤 층은 노드보다 먼저(맨 앞 형제), 앞 층은 마지막 노드 바로 뒤(선택 커서 · 지역 아이콘 · 툴팁보다는 앞)에 그려진다. 순서는 Arrange가 맞춘다.
    /// - 희귀 노드(UI_TraitRareNodeFx)가 켜지면 등록하고 꺼지면 해제한다. 30fps 틱이 바뀔 때, 또는 등록 노드의 위치·흐림이 바뀌었을 때 모든 등록 노드의 장식을 다시 채운다.
    /// - 정점 배열은 (노드당 상한 x 등록 수)만큼 미리 잡는다. 재생 중 힙 할당이 없다(배열이 모자랄 때의 두 배 확장은 제외).
    /// </summary>
    public class UI_TraitRareLayers : MonoBehaviour
    {
        public const int QuadsPerNode = 64;

        private static readonly ProfilerMarker emitMarker = new ProfilerMarker("TraitRareLayers.Emit");
        private static readonly ProfilerMarker evaluateMarker = new ProfilerMarker("TraitRareLayers.Evaluate");

        public static UI_TraitRareLayers Current { get; private set; }

        //외부 의존성
        [SerializeField] private UI_TraitRareLayer back;
        [SerializeField] private UI_TraitRareLayer front;

        //내부 의존성
        private readonly List<UI_TraitRareNodeFx> nodes = new List<UI_TraitRareNodeFx>(128);

        //상태 변수
        private long lastTickIndex = long.MinValue;
        private int startIndex;
        private bool bHasContent;

        public int RegisteredCount => nodes.Count;
        public UI_TraitRareLayer Back => back;
        public UI_TraitRareLayer Front => front;

        // 퍼블릭 초기화 및 제어 메서드

        /// <summary>
        /// 뒤 층을 맨 앞 형제로, 앞 층을 마지막 노드 바로 뒤로 옮긴다. 노드를 모두 만든 뒤 한 번 부른다.
        /// 그 뒤에 오는 선택 커서 · 지역 아이콘 · 툴팁은 기존 SetAsLastSibling 정렬이 계속 앞 층보다 위로 보낸다.
        /// </summary>
        public void Arrange(Transform _nodeParent, List<AbilityNode> _nodes)
        {
            if (null == back || null == front) return;

            back.transform.SetAsFirstSibling();
            front.transform.SetAsLastSibling();

            int lastNodeIndex = -1;
            for (int i = 0; i < _nodes.Count; i++)
            {
                AbilityNode node = _nodes[i];
                if (null == node || node.transform.parent != _nodeParent) continue;

                lastNodeIndex = Mathf.Max(lastNodeIndex, node.transform.GetSiblingIndex());
            }

            if (0 <= lastNodeIndex) front.transform.SetSiblingIndex(lastNodeIndex + 1);
            lastTickIndex = long.MinValue;
        }

        public void Register(UI_TraitRareNodeFx _node)
        {
            if (true == nodes.Contains(_node)) return;

            nodes.Add(_node);
            lastTickIndex = long.MinValue;
        }

        public void Unregister(UI_TraitRareNodeFx _node)
        {
            if (false == nodes.Remove(_node)) return;

            lastTickIndex = long.MinValue;
            if (0 == nodes.Count) ClearLayers();
        }

        /// <summary>시각 _time(초)의 모습으로 채운다. Update가 매 프레임 부르고, 검수 하네스도 직접 부른다. 틱이 같고 위치·흐림도 그대로면 아무것도 하지 않는다(_bForce면 항상).</summary>
        public void Evaluate(double _time, bool _bForce)
        {
            using (evaluateMarker.Auto())
            {
                EvaluateCore(_time, _bForce);
            }
        }

        // 일반 비즈니스 로직 및 내부 메서드

        private void EvaluateCore(double _time, bool _bForce)
        {
            if (0 == nodes.Count || null == back || null == front) return;

            long tickIndex = TraitFxShared.TickIndex(_time);
            bool bNeed = true == _bForce || tickIndex != lastTickIndex;
            if (false == bNeed)
            {
                Transform space = back.transform;
                for (int i = 0; i < nodes.Count; i++)
                {
                    if (false == nodes[i].IsPlacementChanged(space)) continue;

                    bNeed = true;
                    break;
                }
            }

            if (false == bNeed) return;

            lastTickIndex = tickIndex;
            Rebuild(tickIndex / 30.0);
        }

        private void Rebuild(double _tq)
        {
            using (emitMarker.Auto())
            {
                int count = nodes.Count;
                back.Begin();
                front.Begin();
                back.Reserve(count * QuadsPerNode);
                front.Reserve(count * QuadsPerNode);

                // 한 층이 가득 차면(정점 65,535 제한) 남은 노드는 다음 틱으로 미룬다. 다음 틱은 그 노드부터 시작한다.
                int nextStart = 0;
                int first = startIndex < count ? startIndex : 0;
                for (int k = 0; k < count; k++)
                {
                    int index = (first + k) % count;
                    if (false == back.HasRoom(QuadsPerNode) || false == front.HasRoom(QuadsPerNode))
                    {
                        nextStart = index;
                        break;
                    }

                    nodes[index].Emit(back, front, _tq);
                }

                startIndex = nextStart;
                back.Commit();
                front.Commit();
                bHasContent = true;
            }
        }

        private void ClearLayers()
        {
            if (false == bHasContent) return;

            bHasContent = false;
            if (null != back) back.Clear();
            if (null != front) front.Clear();
        }

        // 유니티 라이프사이클 이벤트 함수

        private void Update()
        {
            Evaluate(Time.unscaledTimeAsDouble, false);
        }

        private void OnEnable()
        {
            Current = this;
        }

        private void OnDisable()
        {
            if (this == Current) Current = null;
        }
    }
}
