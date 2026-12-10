using UnityEngine;

namespace PresentationLayer.VFX
{
    /// <summary>
    /// [새 게임+ 전용] 포자 대폭발에 덧붙는 "균사망 연쇄" 한 번의 그물 모양과 시각표. 판정(InDungeonObjectManager)과 이펙트(VFX_NGPlusMycelium)가
    /// 이 값 하나를 같이 써서, 균사가 나무에 닿는 순간과 나무가 터지는 순간이 그림과 판정에서 같다.
    ///
    /// 0번 마디는 대폭발 중심(뿌리 - 대폭발을 일으킨 나무 밑동)이다. 뿌리에서 나가는 균사는 밑동 둘레 작은 등각 타원 위의 서로 다른 자리
    /// (자기 방향 쪽으로 조금씩 흔들린 곳)에서 조금씩 엇갈린 시각에 돋아 사방으로 퍼진다 - 한 점에 딱 붙어 나오지 않는다.
    /// 마디는 부모보다 늦게 추가되므로 번호 순서대로 시각을 계산할 수 있다. 시각은 발동 순간을 0으로 한 초 단위다.
    ///  - 뿌리: 대폭발이 터지는 순간(rootReachTime) 밑동에서 균사가 뻗기 시작한다.
    ///  - 뻗기: 거리 / growSpeed 만에 다음 나무에 닿고, 밑동을 감는 동안(PopDelay) 뒤 그 나무가 터진다(PopTime).
    ///  - 이어 뻗기: 나무가 터지는 순간 그 나무에서 다음 균사가 돋아 뻗는다(멈춤 없이 이어지는 연쇄).
    /// 막다른 마디(deadEnds)는 나무 없이 땅을 조금 기다 멈춘 균사 끝이다. 터지지 않는다.
    /// </summary>
    public sealed class NGPlusMyceliumNetwork
    {
        public const int MaxNodes = 16;
        // 균사가 밑동에 닿고 감은 뒤 나무가 터지기까지
        public const float PopDelay = 0.08f;
        // 뿌리 균사가 돋는 자리: 밑동에서 떨어진 거리(월드, 등각 가로) 최소 + 흔들림, 자기 방향에서 틀어지는 각(라디안)
        private const float RootStartRadiusMin = 0.18f;
        private const float RootStartRadiusSpread = 0.22f;
        private const float RootStartAngleJitter = 0.6f;
        // 뿌리 균사가 돋는 시각의 엇갈림(초, 0~이 값)
        private const float RootStartStagger = 0.08f;

        // 마디 위치(월드, 나무 밑동 / 막다른 끝)
        public readonly Vector2[] positions = new Vector2[MaxNodes];
        // 부모 마디 번호(뿌리는 -1)
        public readonly int[] parents = new int[MaxNodes];
        // 나무 없이 끝나는 균사 끝
        public readonly bool[] deadEnds = new bool[MaxNodes];
        // 부모 쪽에서 이 마디로 가는 균사가 출발하는 자리(부모 마디 - 뿌리 자식은 대폭발 나무 밑동)
        public readonly Vector2[] linkStarts = new Vector2[MaxNodes];
        // 부모에서 이 마디로 균사가 뻗기 시작하는 시각
        public readonly float[] linkStartTimes = new float[MaxNodes];
        // 균사가 이 마디에 닿는 시각
        public readonly float[] reachTimes = new float[MaxNodes];
        // 이 마디의 나무가 터지는 시각(막다른 끝은 닿는 시각과 같다, 뿌리는 뻗기 시작하는 시각)
        public readonly float[] popTimes = new float[MaxNodes];

        public int count;
        // 뿌리 둘레 등각 타원의 장반경(대폭발 범위)
        public float rootRadius;

        public void Reset(Vector2 _rootPosition, float _rootRadius, float _rootReachTime)
        {
            count = 1;
            positions[0] = _rootPosition;
            parents[0] = -1;
            deadEnds[0] = false;
            linkStarts[0] = _rootPosition;
            linkStartTimes[0] = 0f;
            reachTimes[0] = Mathf.Max(0f, _rootReachTime);
            popTimes[0] = reachTimes[0];
            rootRadius = Mathf.Max(0f, _rootRadius);
        }

        /// <summary>마디를 하나 붙인다. 자리가 없으면 -1.</summary>
        public int AddNode(Vector2 _position, int _parent, bool _bDeadEnd)
        {
            if (MaxNodes <= count || _parent < 0 || count <= _parent) return -1;

            int index = count++;
            positions[index] = _position;
            parents[index] = _parent;
            deadEnds[index] = _bDeadEnd;
            return index;
        }

        /// <summary>마디를 다 붙인 뒤 부른다. 뻗는 빠르기(월드/초)로 시각표를 채운다. _seed는 뿌리 균사가 돋는 자리·시각을 흔든다.</summary>
        public void ComputeTimings(float _growSpeed, uint _seed)
        {
            float grow = Mathf.Max(0.1f, _growSpeed);

            for (int i = 1; i < count; i++)
            {
                int parent = parents[i];
                Vector2 start = positions[parent];
                float startDelay = 0f;

                if (0 == parent)
                {
                    // 뿌리 균사는 밑동 둘레에서 자기 방향 쪽 자리로 흩어져 돋는다(등각: 세로 절반).
                    Vector2 delta = positions[i] - start;
                    float angle = Mathf.Atan2(delta.y * 2f, delta.x);
                    angle += (Hash01(_seed, 9100, i) * 2f - 1f) * RootStartAngleJitter;
                    float radius = RootStartRadiusMin + RootStartRadiusSpread * Hash01(_seed, 9200, i);
                    float isoLength = Mathf.Sqrt(delta.x * delta.x + delta.y * delta.y * 4f);
                    radius = Mathf.Min(radius, isoLength * 0.5f);
                    start += new Vector2(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius * 0.5f);
                    startDelay = RootStartStagger * Hash01(_seed, 9300, i);
                }

                float length = Vector2.Distance(start, positions[i]);

                linkStarts[i] = start;
                // 부모 나무가 터지는 순간 다음 균사가 돋는다(뿌리는 대폭발이 터지는 순간부터 조금씩 엇갈려).
                linkStartTimes[i] = popTimes[parent] + startDelay;
                reachTimes[i] = linkStartTimes[i] + length / grow;
                popTimes[i] = reachTimes[i] + (deadEnds[i] ? 0f : PopDelay);
            }
        }

        /// <summary>이 마디의 나무가 터지는 시각.</summary>
        public float PopTime(int _index)
        {
            return popTimes[_index];
        }

        public float LastPopTime()
        {
            float last = popTimes[0];
            for (int i = 1; i < count; i++)
            {
                if (last < popTimes[i]) last = popTimes[i];
            }

            return last;
        }

        public void CopyFrom(NGPlusMyceliumNetwork _source)
        {
            count = _source.count;
            rootRadius = _source.rootRadius;
            System.Array.Copy(_source.positions, positions, count);
            System.Array.Copy(_source.parents, parents, count);
            System.Array.Copy(_source.deadEnds, deadEnds, count);
            System.Array.Copy(_source.linkStarts, linkStarts, count);
            System.Array.Copy(_source.linkStartTimes, linkStartTimes, count);
            System.Array.Copy(_source.reachTimes, reachTimes, count);
            System.Array.Copy(_source.popTimes, popTimes, count);
        }

        /// <summary>씨앗과 두 번호로 정해지는 0~1 난수. 일꾼 스레드에서도 쓸 수 있다(공유 상태 없음).</summary>
        public static float Hash01(uint _seed, int _a, int _b)
        {
            uint h = _seed ^ unchecked((uint)_a * 0x9E3779B1u) ^ unchecked((uint)_b * 0x85EBCA77u);
            h ^= h >> 16;
            h = unchecked(h * 0x7FEB352Du);
            h ^= h >> 15;
            h = unchecked(h * 0x846CA68Bu);
            h ^= h >> 16;
            return (h >> 8) * (1f / 16777216f);
        }
    }
}
