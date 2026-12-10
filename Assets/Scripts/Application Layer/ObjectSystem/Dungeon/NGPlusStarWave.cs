using PresentationLayer.VFX;
using UnityEngine;

/// <summary>
/// [새 게임+ 전용] 별빛 나침반 유성우의 "별빛 물결". 발동하면 화면 밖 먼 곳에서 출발한 숲의 숨결 물결(3스테이지의 푸른 빛 물결)이
/// 땅을 따라 화면을 한쪽에서 반대쪽으로 쓸고 지나가고, 유성이 그 앞머리를 따라 화면 전체에 빽빽하게 쏟아진다.
///
/// - 낙하 목록(BuildImpacts): 발동 순간 화면 전체에 격자 없이 흩어 놓은 자리마다, 물결 앞머리(흔들림 포함)가 닿아 가장 밝아질 즈음에
///   떨어진다. 앞머리에 딱 맞추지 않고 몇몇은 살짝 앞서고 대부분 조금씩, 몇몇은 꼬리 쪽에 늦게 떨어진다.
///   이펙트(VFX_StarRain.PlayImpacts)와 피해 판정이 이 목록 하나를 같이 쓴다.
///   앞머리는 첫 낙하 시각(0.9초)에 화면에 들어와 끝 무렵 화면을 다 지나간다. 빠르기는 처음·끝이 느리고 가운데가 빠르며,
///   몰아쳤다 늦춰지는 박자가 세 번 실린다(유성도 그 박자로 몰렸다 뜸해진다).
/// - 물결(Begin/Tick/End): StageForestBreath의 물결 전역값을 넘겨받아 같은 셰이더로 나무·물·꽃 장식이 물든다(모든 숲).
///   땅이 숨결을 직접 그리지 않는 스테이지는 바닥 위에 겹쳐 그리는 쿼드(NGPlusStarWaveGround)로 땅 달빛·이슬 반짝임을 낸다.
/// 물결과 낙하 자리는 발동 순간 월드에 고정된다(캐릭터를 따라가지 않는다). 일반 모드에서는 쓰지 않는다.
/// 발동마다 한 번 계산하고, 프레임마다 할당하지 않는다.
/// </summary>
public static class NGPlusStarWave
{
    // 물결 중심을 화면 가장자리에서 이만큼 더 바깥(땅 거리)에 둔다(StageForestBreath와 같다 - 앞머리가 완만하게 굽어 보인다).
    private const float OriginMargin = 8f;
    // 첫 낙하가 닿는 시각과 지속시간 끝에 남기는 시간(VFX_StarRain과 같다)
    private const float FirstImpactTime = 0.9f;
    private const float TailMargin = 0.2f;
    // 낙하 자리를 고르는 화면 안쪽 여백(월드). 위쪽은 떨어지는 별이 화면 밖에서 들어오므로 조금만 둔다.
    private const float AreaInsetSide = 0.5f;
    private const float AreaInsetTop = 0.3f;
    private const float AreaInsetBottom = 0.5f;
    // 앞머리에서 이만큼(차오름 폭의 배수) 뒤, 가장 밝아지는 띠 안에 떨어진다.
    private const float LandInsetRatio = 0.6f;
    // 나무 별점이 늦게 반짝이는 몫(StageForestBreath.TreeStarSpreadRatio와 같다). 물결 꼬리 길이에 넣는다.
    private const float TreeStarSpreadRatio = 1.5f;
    // 물결 꼬리가 발동 화면을 다 지나간 뒤 남은 물결(캐릭터가 따라간 경우)을 서서히 끄는 시간(초)
    private const float FadeOutDuration = 0.6f;
    // 카메라가 없을 때 쓰는 기준 화면(가로 20, 16:9)
    private const float FallbackHalfHeight = 5.625f;
    private const float FallbackHalfWidth = 10f;
    // 땅 겹쳐 그리기 쿼드: 발동 화면에서 바깥으로 넓히는 폭(월드)과 정렬 자리(바닥 타일 위, 그림자·물체 아래)
    private const float OverlayMargin = 6f;
    private const string OverlaySortingLayer = "Tiles";
    private const int OverlaySortingOrder = 32767;

    // 낙하 자리 고르기: 후보를 이만큼 뽑아 이미 놓인 자리에서 가장 먼 것을 고른다(적을수록 뭉침·빈 곳이 자연스럽게 생기고, 많을수록 고르다).
    private const int PlaceCandidates = 4;
    // 앞머리가 닿은 뒤 떨어지기까지 늦는 시간(초). 대부분 짧게, 드물게 길게(꼬리 쪽으로 흩어지는 비) - 늦음 = 최대 x 난수^지수.
    private const float LagMax = 0.55f;
    private const float LagPower = 2.2f;
    // 앞머리보다 살짝 먼저 떨어지는 선두 유성의 비율과 최대 앞섬(초)
    private const float VanguardChance = 0.12f;
    private const float VanguardLead = 0.12f;
    // 앞머리 빠르기 완급: 처음·끝은 느리고 가운데가 빠른 몫(0 = 일정) + 몰아쳤다 늦춰지는 물결 박자(횟수·세기)
    private const float SpeedEase = 0.5f;
    private const float SurgeCount = 3f;
    private const float SurgeStrength = 0.4f;
    // 앞머리 위치 표(정규화한 누적 거리, 시간 0~1을 이만큼 나눈다)
    private const int ProfileSteps = 64;
    private static readonly float[] profile = new float[ProfileSteps + 1];
    private static float profileStartSlope = 1f;
    private static float profileEndSlope = 1f;

    // 마지막으로 만든 물결 계획(앞머리 거리: 시각 planT0 → planD0, planT1 → planD1, 사이는 profile 표)
    private static Vector2 planOrigin;
    private static float planT0;
    private static float planT1;
    private static float planD0;
    private static float planD1;
    private static float planFadeStartTime;
    private static Rect planOverlayRect;

    // 도는 물결과 그 번호(Begin마다 오른다 - 앞 물결의 Tick이 새 물결을 움직이지 않게 한다)
    private static bool bActive;
    private static int waveId;

    // 땅 겹쳐 그리기
    private static GameObject overlayObject;
    private static MeshRenderer overlayRenderer;
    private static Mesh overlayMesh;
    private static readonly Vector3[] overlayVertices = new Vector3[4];
    private static readonly int[] overlayTriangles = { 0, 1, 2, 0, 2, 3 };

    /// <summary>물결이 돌고 있는지(Begin ~ End).</summary>
    public static bool IsActive => bActive;

    /// <summary>마지막 BuildImpacts가 정한 물결 중심(화면 밖, 월드). 유성은 이 점에서 멀어지는 쪽(물결이 퍼지는 쪽)으로 떨어진다.</summary>
    public static Vector2 WaveOrigin => planOrigin;

    /// <summary>
    /// 지금 화면을 기준으로 물결 경로를 정하고(다음 Begin이 쓴다), 그 앞머리를 따라 떨어지는 낙하 _count개의 자리·시각을 _results에 채운다.
    /// 자리·시각은 이펙트 픽셀·틱에 맞춘 값이라 VFX_StarRain.PlayImpacts에 그대로 넘긴다. 돌려주는 값은 채운 개수.
    /// </summary>
    public static int BuildImpacts(Vector3 _caster, float _duration, int _count, int _seed, ForestBreathSettings _look, StarRainImpact[] _results)
    {
        if (null == _look || null == _results)
        {
            return 0;
        }

        // 발동 화면(월드)
        Vector2 center;
        float halfHeight;
        float halfWidth;
        Camera camera = Camera.main;
        if (null != camera && camera.orthographic)
        {
            center = camera.transform.position;
            halfHeight = camera.orthographicSize;
            halfWidth = halfHeight * camera.aspect;
        }
        else
        {
            center = _caster;
            halfHeight = FallbackHalfHeight;
            halfWidth = FallbackHalfWidth;
        }

        float minX = center.x - halfWidth + AreaInsetSide;
        float maxX = center.x + halfWidth - AreaInsetSide;
        float minY = center.y - halfHeight + AreaInsetBottom;
        float maxY = center.y + halfHeight - AreaInsetTop;

        uint rng = unchecked((uint)_seed * 2654435761u) | 1u;

        // 물결 중심: 화면 밖 아무 방향(땅 거리로 화면 모서리보다 OriginMargin 더 먼 곳)
        float angle = NextFloat(ref rng) * Mathf.PI * 2f;
        float screenReach = Mathf.Sqrt(halfWidth * halfWidth + 4f * halfHeight * halfHeight);
        Vector2 origin = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle) * 0.5f) * (screenReach + OriginMargin);

        // 낙하 자리가 놓이는 사각형까지 땅 거리(가장 가까운 곳 / 가장 먼 모서리)
        Vector2 nearest = new Vector2(Mathf.Clamp(origin.x, minX, maxX), Mathf.Clamp(origin.y, minY, maxY));
        float near = GroundDistance(nearest - origin);
        float far = Mathf.Max(
            Mathf.Max(GroundDistance(new Vector2(minX, minY) - origin), GroundDistance(new Vector2(maxX, minY) - origin)),
            Mathf.Max(GroundDistance(new Vector2(minX, maxY) - origin), GroundDistance(new Vector2(maxX, maxY) - origin)));

        float wobble = Mathf.Max(0f, _look.frontWobble);
        float rise = Mathf.Max(_look.riseWidth, 0.05f);
        float fall = Mathf.Max(_look.fallWidth, 0.05f);
        float landInset = rise * LandInsetRatio;

        // 앞머리(흔들림 포함)가 가장 가까운 낙하 자리에 닿는 때 = 첫 낙하, 가장 먼 자리에 닿는 때 = 마지막 앞머리 도착.
        // 마지막 도착 뒤에는 늦게 떨어지는 유성 몫(LagMax의 60%)을 남겨 둔다.
        float tFirst = FirstImpactTime;
        float tLast = Mathf.Max(tFirst + 0.5f, _duration - TailMargin);
        float tArriveEnd = Mathf.Max(tFirst + 0.4f, tLast - LagMax * 0.6f);
        float dMin = near - wobble + landInset;
        float dMax = far + wobble + landInset;

        planOrigin = origin;
        planT0 = tFirst;
        planT1 = tArriveEnd;
        planD0 = dMin;
        planD1 = Mathf.Max(dMin + 0.5f, dMax);
        BuildProfile(NextFloat(ref rng) * Mathf.PI * 2f);

        // 꼬리(잦아듦 + 별점이 늦게 반짝이는 몫 + 흔들림)까지 발동 화면을 다 지나간 때부터 남은 물결을 끈다.
        float tail = rise + fall + rise * TreeStarSpreadRatio + wobble;
        float screenFar = Mathf.Max(
            Mathf.Max(GroundDistance(new Vector2(center.x - halfWidth, center.y - halfHeight) - origin), GroundDistance(new Vector2(center.x + halfWidth, center.y - halfHeight) - origin)),
            Mathf.Max(GroundDistance(new Vector2(center.x - halfWidth, center.y + halfHeight) - origin), GroundDistance(new Vector2(center.x + halfWidth, center.y + halfHeight) - origin)));
        planFadeStartTime = TimeAtRadius(screenFar + tail);
        planOverlayRect = Rect.MinMaxRect(center.x - halfWidth - OverlayMargin, center.y - halfHeight - OverlayMargin, center.x + halfWidth + OverlayMargin, center.y + halfHeight + OverlayMargin);

        int count = Mathf.Clamp(_count, 0, Mathf.Min(_results.Length, VFX_StarRain.WaveMaxCount));
        float areaWidth = maxX - minX;
        float areaHeight = maxY - minY;

        for (int k = 0; k < count; k++)
        {
            // 낙하 자리: 후보 몇 개 중 이미 놓인 자리에서 가장 먼(땅 거리) 것. 칸 격자 없이 화면 전체에 흩어지되 줄지어 보이지 않는다.
            Vector3 position = Vector3.zero;
            float best = -1f;
            for (int c = 0; c < PlaceCandidates; c++)
            {
                float px = minX + NextFloat(ref rng) * areaWidth;
                float py = minY + NextFloat(ref rng) * areaHeight;
                Vector3 candidate = VFX_StarRain.QuantizeImpactPosition(new Vector3(px, py, _caster.z));
                float closest = float.MaxValue;
                for (int p = 0; p < k; p++)
                {
                    float d = GroundDistanceSqr((Vector2)candidate - (Vector2)_results[p].position);
                    if (d < closest) closest = d;
                }

                if (closest > best)
                {
                    best = closest;
                    position = candidate;
                }
            }

            // 앞머리 흔들림까지 셰이더와 같은 식으로 잰 거리에 물결이 닿는 때
            Vector2 pos2 = position;
            float reach = GroundDistance(pos2 - origin) + StageForestBreath.FrontWobble(_look, pos2) + landInset;
            float arrive = Mathf.Clamp(TimeAtRadius(reach), tFirst, tArriveEnd);

            // 앞머리에 딱 맞춰 떨어지지 않게: 드물게 살짝 앞서고, 대부분 조금 늦고, 몇몇은 꼬리 쪽에 늦게 떨어진다.
            float roll = NextFloat(ref rng);
            float shape = NextFloat(ref rng);
            float time;
            if (roll < VanguardChance)
            {
                time = arrive - VanguardLead * shape;
            }
            else
            {
                float lag = LagMax * Mathf.Pow(shape, LagPower);
                // 끝 무렵 도착한 자리는 늦음을 남은 시간 안으로 줄인다(마지막 시각에 몰리지 않게).
                lag *= Mathf.Clamp01((tLast - arrive) / LagMax);
                time = arrive + lag;
            }

            _results[k].position = position;
            _results[k].time = VFX_StarRain.QuantizeImpactTime(Mathf.Clamp(time, tFirst, tLast));
        }

        return count;
    }

    // 앞머리 빠르기 v(u) = (처음·끝 느리고 가운데 빠름) x (1 + 몰아침 박자)를 적분해 정규화한 누적 거리 표를 만든다. _phase는 박자 위상(발동마다 다름).
    private static void BuildProfile(float _phase)
    {
        profile[0] = 0f;
        float sum = 0f;
        float startSpeed = 0f;
        float endSpeed = 0f;
        for (int i = 0; i <= ProfileSteps; i++)
        {
            float u = i / (float)ProfileSteps;
            float v = ProfileSpeed(u, _phase);
            if (0 == i) startSpeed = v;
            if (ProfileSteps == i) endSpeed = v;
            if (0 < i)
            {
                float uPrev = (i - 1) / (float)ProfileSteps;
                sum += 0.5f * (ProfileSpeed(uPrev, _phase) + v) / ProfileSteps;
                profile[i] = sum;
            }
        }

        for (int i = 1; i <= ProfileSteps; i++)
        {
            profile[i] /= sum;
        }

        profileStartSlope = Mathf.Max(0.05f, startSpeed / sum);
        profileEndSlope = Mathf.Max(0.05f, endSpeed / sum);
    }

    private static float ProfileSpeed(float _u, float _phase)
    {
        float ease = (1f - SpeedEase) + SpeedEase * 6f * _u * (1f - _u);
        float surge = 1f + SurgeStrength * Mathf.Sin(2f * Mathf.PI * SurgeCount * _u + _phase);
        return ease * surge;
    }

    // 발동 후 _t초의 앞머리 거리(땅 거리). 계획 구간 밖은 양 끝 빠르기로 이어 간다.
    private static float RadiusAt(float _t)
    {
        float span = Mathf.Max(0.01f, planT1 - planT0);
        float range = planD1 - planD0;
        float u = (_t - planT0) / span;
        if (u <= 0f) return planD0 + range * profileStartSlope * u;
        if (u >= 1f) return planD1 + range * profileEndSlope * (u - 1f);

        float f = u * ProfileSteps;
        int i = Mathf.Min(ProfileSteps - 1, (int)f);
        return planD0 + range * Mathf.Lerp(profile[i], profile[i + 1], f - i);
    }

    // RadiusAt의 거꾸로: 앞머리가 땅 거리 _radius에 닿는 시각
    private static float TimeAtRadius(float _radius)
    {
        float span = Mathf.Max(0.01f, planT1 - planT0);
        float x = (_radius - planD0) / Mathf.Max(0.01f, planD1 - planD0);
        if (x <= 0f) return planT0 + span * x / profileStartSlope;
        if (x >= 1f) return planT1 + span * (x - 1f) / profileEndSlope;

        int lo = 0;
        int hi = ProfileSteps;
        while (hi - lo > 1)
        {
            int mid = (lo + hi) >> 1;
            if (profile[mid] <= x) lo = mid;
            else hi = mid;
        }

        float seg = Mathf.Max(1e-6f, profile[hi] - profile[lo]);
        float u = (lo + (x - profile[lo]) / seg) / ProfileSteps;
        return planT0 + span * u;
    }

    /// <summary>
    /// 마지막 BuildImpacts가 정한 물결을 시작한다. _groundMaterial(NGPlusStarWaveGround)은 땅이 숨결을 직접 그리지 않는 스테이지에서만 쓴다.
    /// 이미 도는 물결이 있으면 끊고 새로 시작한다. 돌려주는 번호를 Tick에 넘긴다(시작하지 못했으면 0).
    /// </summary>
    public static int Begin(ForestBreathSettings _look, Material _groundMaterial)
    {
        if (null == _look)
        {
            return 0;
        }

        End();

        bActive = true;
        waveId = waveId == int.MaxValue ? 1 : waveId + 1;
        StageForestBreath.BeginOverride(_look);
        StageForestBreath.SetOverrideWave(planOrigin, RadiusAt(0f), 1f);

        if (null != _groundMaterial && false == StageForestBreath.HasGroundBreath)
        {
            ShowOverlay(_groundMaterial, planOverlayRect);
        }

        return waveId;
    }

    /// <summary>
    /// _id 물결을 _elapsed(발동 후 초, 이펙트·판정과 같은 시계)까지 나아가게 한다. 물결이 끝났거나 다른 물결로 바뀌었으면 false(끝났으면 정리한다).
    /// </summary>
    public static bool Tick(int _id, float _elapsed)
    {
        if (false == bActive || _id != waveId)
        {
            return false;
        }

        float fade = 1f;
        if (_elapsed >= planFadeStartTime)
        {
            fade = 1f - (_elapsed - planFadeStartTime) / FadeOutDuration;
            if (fade <= 0f)
            {
                End();
                return false;
            }
        }

        StageForestBreath.SetOverrideWave(planOrigin, RadiusAt(_elapsed), fade);
        return true;
    }

    /// <summary>물결을 바로 끝내고 숲의 숨결에 전역값을 돌려준다. 돌고 있지 않으면 아무것도 하지 않는다.</summary>
    public static void End()
    {
        if (false == bActive)
        {
            return;
        }

        bActive = false;
        StageForestBreath.EndOverride();
        if (null != overlayRenderer && overlayRenderer.enabled)
        {
            overlayRenderer.enabled = false;
        }
    }

    private static void ShowOverlay(Material _material, Rect _rect)
    {
        if (null == overlayRenderer)
        {
            overlayObject = new GameObject("[NGPlusStarWaveGround]");
            overlayObject.AddComponent<MeshFilter>().sharedMesh = GetOverlayMesh();
            overlayRenderer = overlayObject.AddComponent<MeshRenderer>();
            overlayRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            overlayRenderer.receiveShadows = false;
            overlayRenderer.sortingLayerName = OverlaySortingLayer;
            overlayRenderer.sortingOrder = OverlaySortingOrder;
        }

        overlayVertices[0] = new Vector3(_rect.xMin, _rect.yMin, 0f);
        overlayVertices[1] = new Vector3(_rect.xMin, _rect.yMax, 0f);
        overlayVertices[2] = new Vector3(_rect.xMax, _rect.yMax, 0f);
        overlayVertices[3] = new Vector3(_rect.xMax, _rect.yMin, 0f);
        Mesh mesh = GetOverlayMesh();
        mesh.vertices = overlayVertices;
        mesh.RecalculateBounds();

        overlayObject.transform.position = Vector3.zero;
        if (overlayRenderer.sharedMaterial != _material)
        {
            overlayRenderer.sharedMaterial = _material;
        }
        overlayRenderer.enabled = true;
    }

    private static Mesh GetOverlayMesh()
    {
        if (null == overlayMesh)
        {
            overlayMesh = new Mesh { name = "NGPlusStarWaveGround" };
            overlayMesh.vertices = overlayVertices;
            overlayMesh.triangles = overlayTriangles;
        }

        return overlayMesh;
    }

    private static float GroundDistance(Vector2 _offset)
    {
        _offset.y *= 2f;
        return _offset.magnitude;
    }

    private static float GroundDistanceSqr(Vector2 _offset)
    {
        _offset.y *= 2f;
        return _offset.sqrMagnitude;
    }

    // 시드 하나로 이어지는 난수(0 이상 1 미만). 발동마다 할당 없이 같은 시드면 같은 값을 낸다.
    private static float NextFloat(ref uint _state)
    {
        _state ^= _state << 13;
        _state ^= _state >> 17;
        _state ^= _state << 5;
        return (_state >> 8) * (1f / 16777216f);
    }
}
