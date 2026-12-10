using System.Collections.Generic;
using PresentationLayer.VFX;
using UnityEngine;

/// <summary>
/// [새 게임+ 전용] 포자 대폭발에 덧붙는 "균사망 연쇄" 한 번의 판정 데이터. 그물(이펙트와 같이 쓰는 시각표)과 마디마다 이을 나무를 들고 있다.
/// 발동마다 하나씩 빌려 쓰고 돌려놓는다(InDungeonObjectManager).
/// </summary>
public sealed class NGPlusMyceliumChain
{
    public readonly NGPlusMyceliumNetwork network = new NGPlusMyceliumNetwork();
    // 마디마다 이은 나무와 이을 때의 자리(0번 뿌리와 막다른 마디는 비어 있다). 터질 때 같은 자리에 살아 있는 나무만 때린다.
    public readonly TreeObj[] trees = new TreeObj[NGPlusMyceliumNetwork.MaxNodes];
    public readonly Vector3[] treePositions = new Vector3[NGPlusMyceliumNetwork.MaxNodes];
    public readonly bool[] popped = new bool[NGPlusMyceliumNetwork.MaxNodes];

    public void Clear()
    {
        System.Array.Clear(trees, 0, trees.Length);
        System.Array.Clear(popped, 0, popped.Length);
        network.count = 0;
    }
}

/// <summary>
/// [새 게임+ 전용] 균사망 그물 만들기. 대폭발 범위 밖의 나무만 잇는다(범위 안 나무는 대폭발이 이미 때렸다).
/// 뿌리(대폭발 중심)에서는 범위 가장자리부터 잰 거리로, 그 밖의 마디에서는 마디끼리 잰 거리(등각)로, 가지를 더 낼 수 있는 마디와
/// 가장 가까운 나무를 하나씩 이어 붙인다(가까움에 나무마다 조금씩 다른 무게를 곱해 매번 모양이 달라진다).
/// 마디마다 가지 수를 묶어 한 덩어리로 뭉치지 않고 덩굴처럼 갈라져 뻗는다. 한 번 건너는 거리(hop)와 중심에서의 거리(reach)를 넘는 나무는 잇지 않는다.
/// 뿌리 가지가 나무를 못 찾아 남으면, 남은 수만큼 밑동에서 범위 밖까지 조금 기다 멈추는 막다른 균사를 비어 있는 방향으로 낸다(빈 땅에서도 균사가 보인다).
/// 막다른 균사는 잔디 위로만 긴다 - 지나는 길(휨·잔가지 폭까지)에 물이나 모래 칸이 끼는 방향은 고르지 않고, 맞는 방향이 없으면 내지 않는다.
/// 발동마다 한 번 계산하고, 할당하지 않는다(주 스레드에서만 부른다).
/// </summary>
public static class NGPlusMyceliumBuilder
{
    private const int CandidateCapacity = 160;
    // 가까움에 곱하는 무게의 흔들림 폭(0이면 늘 가장 가까운 나무)
    private const float BiasSpread = 0.45f;
    // 막다른 균사 길이(월드, 등각) 최소 + 흔들림
    private const float DeadEndLengthMin = 0.7f;
    private const float DeadEndLengthSpread = 0.5f;
    // 막다른 균사 방향을 고를 때 훑는 후보 방향 수
    private const int DeadEndDirectionSteps = 12;
    // 막다른 균사가 지나는 길을 잔디인지 훑는 간격과 옆 폭(월드). 옆 폭은 본줄기 휨(최대 12px)과 잔가지(최대 16px)를 덮는다.
    private const float GroundSampleStep = 0.15f;
    private const float GroundSampleSide = 0.45f;

    private static readonly TreeObj[] candidateTrees = new TreeObj[CandidateCapacity];
    private static readonly Vector2[] candidatePositions = new Vector2[CandidateCapacity];
    // 뿌리(중심)에서의 등각 거리
    private static readonly float[] candidateRootDistances = new float[CandidateCapacity];
    private static readonly float[] candidateBias = new float[CandidateCapacity];
    private static readonly bool[] candidateUsed = new bool[CandidateCapacity];
    private static readonly int[] childCounts = new int[NGPlusMyceliumNetwork.MaxNodes];
    private static readonly float[] rootAngles = new float[NGPlusMyceliumNetwork.MaxNodes];

    /// <summary>
    /// _scan은 뿌리 둘레 _reach 안을 훑은 결과다. _innerRange(대폭발 범위) 안의 나무는 잇지 않는다. _maxLinks그루까지 잇는다.
    /// _rootStartTime은 균사가 뿌리(대폭발 나무 밑동)에서 뻗기 시작하는 시각이다. 시각표까지 채운다.
    /// </summary>
    public static void Build(NGPlusMyceliumChain _chain, Vector3 _rootPosition, List<IStaticCollidable> _scan, int _maxLinks,
        float _innerRange, float _reach, float _hopMax, int _rootChildren, int _childMax, uint _seed,
        float _rootStartTime, float _growSpeed, ITilemapDataProvider _ground)
    {
        _chain.Clear();
        NGPlusMyceliumNetwork network = _chain.network;
        network.Reset(_rootPosition, _innerRange, _rootStartTime);
        childCounts[0] = 0;

        float reachSq = _reach * _reach;
        float innerSq = _innerRange * _innerRange;
        int candidateCount = 0;

        for (int i = 0; i < _scan.Count && candidateCount < CandidateCapacity; i++)
        {
            if (false == (_scan[i] is TreeObj tree)) continue;
            if (false == tree.bCanApplyDamage || tree.bDead || tree.IsPooled) continue;

            Vector3 position = tree.transform.position;
            float dx = position.x - _rootPosition.x;
            float dy = (position.y - _rootPosition.y) * 2f; // 등각 타원 보정 (포자 대폭발과 같은 공식)
            float distSq = dx * dx + dy * dy;
            // 대폭발이 때린 나무(범위 안)는 잇지 않는다.
            if (distSq > reachSq || distSq <= innerSq) continue;

            candidateTrees[candidateCount] = tree;
            candidatePositions[candidateCount] = position;
            candidateRootDistances[candidateCount] = Mathf.Sqrt(distSq);
            candidateBias[candidateCount] = 1f + BiasSpread * NGPlusMyceliumNetwork.Hash01(_seed, i, 7);
            candidateUsed[candidateCount] = false;
            candidateCount++;
        }

        float hopSq = _hopMax * _hopMax;
        int maxNodes = Mathf.Min(NGPlusMyceliumNetwork.MaxNodes, 1 + Mathf.Max(0, _maxLinks));

        while (network.count < maxNodes)
        {
            int bestCandidate = -1;
            int bestParent = -1;
            float bestScore = float.MaxValue;

            for (int c = 0; c < candidateCount; c++)
            {
                if (candidateUsed[c]) continue;

                Vector2 cp = candidatePositions[c];
                for (int n = 0; n < network.count; n++)
                {
                    if (childCounts[n] >= (0 == n ? _rootChildren : _childMax)) continue;

                    float distSq;
                    if (0 == n)
                    {
                        // 뿌리에서는 대폭발 가장자리부터 잰다.
                        float fromRim = candidateRootDistances[c] - _innerRange;
                        distSq = fromRim * fromRim;
                    }
                    else
                    {
                        Vector2 np = network.positions[n];
                        float dx = cp.x - np.x;
                        float dy = (cp.y - np.y) * 2f;
                        distSq = dx * dx + dy * dy;
                    }
                    if (distSq > hopSq) continue;

                    float score = distSq * candidateBias[c];
                    if (score < bestScore)
                    {
                        bestScore = score;
                        bestCandidate = c;
                        bestParent = n;
                    }
                }
            }

            if (bestCandidate < 0) break;

            int index = network.AddNode(candidatePositions[bestCandidate], bestParent, false);
            if (index < 0) break;

            candidateUsed[bestCandidate] = true;
            childCounts[bestParent]++;
            childCounts[index] = 0;
            _chain.trees[index] = candidateTrees[bestCandidate];
            _chain.treePositions[index] = candidateTrees[bestCandidate].transform.position;
        }

        AddDeadEnds(_chain, _rootPosition, _innerRange, _rootChildren, _seed, _ground);

        network.ComputeTimings(_growSpeed, _seed);

        // 다음 발동이 지난 나무를 붙잡고 있지 않게 비운다.
        System.Array.Clear(candidateTrees, 0, candidateCount);
    }

    // 뿌리 가지가 남았으면 남은 수만큼 막다른 균사를 낸다. 방향은 지나는 길이 모두 잔디인 쪽 가운데 이미 난 뿌리 가지들과 가장 멀리 떨어진 쪽(등각 원 각도)을 고른다.
    private static void AddDeadEnds(NGPlusMyceliumChain _chain, Vector3 _rootPosition, float _innerRange, int _rootChildren, uint _seed, ITilemapDataProvider _ground)
    {
        NGPlusMyceliumNetwork network = _chain.network;
        int angleCount = 0;
        for (int n = 1; n < network.count; n++)
        {
            if (0 != network.parents[n]) continue;
            Vector2 p = network.positions[n];
            rootAngles[angleCount++] = Mathf.Atan2((p.y - _rootPosition.y) * 2f, p.x - _rootPosition.x);
        }

        float baseAngle = NGPlusMyceliumNetwork.Hash01(_seed, 77, 0) * Mathf.PI * 2f;
        int deadEnd = 0;
        while (childCounts[0] < _rootChildren && network.count < NGPlusMyceliumNetwork.MaxNodes)
        {
            // 방향을 조금 흔든다(늘 같은 각도로 갈라지지 않게). 흔든 뒤의 방향으로 길을 훑는다.
            float wobble = (NGPlusMyceliumNetwork.Hash01(_seed, 78, deadEnd) - 0.5f) * 0.35f;
            float length = _innerRange + DeadEndLengthMin + DeadEndLengthSpread * NGPlusMyceliumNetwork.Hash01(_seed, 79, deadEnd);
            float bestAngle = baseAngle;
            float bestGap = -1f;
            for (int s = 0; s < DeadEndDirectionSteps; s++)
            {
                float angle = baseAngle + s * (Mathf.PI * 2f / DeadEndDirectionSteps) + wobble;
                float gap = Mathf.PI;
                for (int k = 0; k < angleCount; k++)
                {
                    float d = Mathf.Abs(Mathf.DeltaAngle(angle * Mathf.Rad2Deg, rootAngles[k] * Mathf.Rad2Deg)) * Mathf.Deg2Rad;
                    if (d < gap) gap = d;
                }
                if (gap <= bestGap) continue;
                if (false == IsPathOnGrass(_ground, _rootPosition, angle, 0f, length)) continue;

                bestGap = gap;
                bestAngle = angle;
            }
            // 잔디 위로 낼 방향이 없다.
            if (bestGap < 0f) break;

            Vector2 tip = new Vector2(_rootPosition.x + Mathf.Cos(bestAngle) * length, _rootPosition.y + Mathf.Sin(bestAngle) * length * 0.5f);

            int index = network.AddNode(tip, 0, true);
            if (index < 0) break;

            childCounts[0]++;
            childCounts[index] = 0;
            _chain.trees[index] = null;
            rootAngles[angleCount++] = bestAngle;
            deadEnd++;
        }
    }

    // 뿌리에서 _angle(등각 원 각도) 쪽으로 _from~_to(등각 거리) 구간과 그 양옆 _side 폭이 모두 잔디(물 아님)인지.
    private static bool IsPathOnGrass(ITilemapDataProvider _ground, Vector3 _rootPosition, float _angle, float _from, float _to)
    {
        if (null == _ground) return true;

        float cos = Mathf.Cos(_angle);
        float sin = Mathf.Sin(_angle);
        // 등각 원 위 방향과 그 수직 방향을 월드로(세로는 절반).
        Vector2 along = new Vector2(cos, sin * 0.5f);
        Vector2 across = new Vector2(-sin, cos * 0.5f);
        int steps = Mathf.Max(1, Mathf.CeilToInt((_to - _from) / GroundSampleStep));
        for (int s = 0; s <= steps; s++)
        {
            float distance = Mathf.Lerp(_from, _to, s / (float)steps);
            for (int side = -1; side <= 1; side++)
            {
                Vector2 point = (Vector2)_rootPosition + along * distance + across * (side * GroundSampleSide);
                Vector3Int cell = _ground.WorldToCell(point);
                if (false == _ground.IsGrassTile(cell) || _ground.IsWaterTile(cell)) return false;
            }
        }
        return true;
    }

    /// <summary>마디의 나무가 이을 때 그 자리에 아직 살아 있는지(쓰러져 풀로 돌아갔거나 다른 자리에 다시 쓰였으면 false).</summary>
    public static bool IsSameLiveTree(TreeObj _tree, Vector3 _position)
    {
        if (null == _tree || _tree.IsPooled || _tree.bDead || false == _tree.bCanApplyDamage) return false;
        return (_tree.transform.position - _position).sqrMagnitude < 0.0001f;
    }
}
