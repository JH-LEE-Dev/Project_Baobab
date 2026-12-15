using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Sprites;
using UnityEngine.UI;

internal sealed class AbilityExperienceProjectile : MaskableGraphic
{
    private const float SpeedMultiplier = 1.25f;
    internal const float FlightDuration = 0.38f / SpeedMultiplier;
    private const float ImpactDuration = 0.12f / SpeedMultiplier;
    private const float CurveEnd = 0.44f;
    private const float TrailWindow = 0.44f;
    private const int TrailSegments = 24;
    private const int SparkPathSamples = 48;
    private const float SparkDuration = 0.12f;
    private static readonly Vector2 DefaultSolidUv = new Vector2(0.5f, 0.5f);
    private readonly List<Shot> shots = new List<Shot>(8);
    private readonly List<Spark> sparks = new List<Spark>(24);
    private readonly System.Random pathRandom = new System.Random();
    private double currentTime;
    private Sprite[] sparkFrames;
    private Texture2D sparkAtlas;
    private Vector2 solidUv = DefaultSolidUv;
    private Vector2 gridOrigin;

    public override Texture mainTexture => sparkAtlas != null ? sparkAtlas : Texture2D.whiteTexture;

    private struct Shot
    {
        public Vector2 Source;
        public RectTransform SourceRect;
        public RectTransform Target;
        public Color StartColor;
        public Color EndColor;
        public double StartedAt;
        public float LaunchAngle;
        public float ArcScale;
        public float TurnDistance;
        public float PullbackScale;
        public int SparkPathSample;
        public Vector2 LastSparkPathPoint;
        public float DistanceUntilSpark;
    }

    private struct Spark
    {
        public Vector2 Position;
        public Color Tint;
        public double StartedAt;
    }

    private struct FlightPath
    {
        public Vector2 Start;
        public Vector2 Target;
        public Vector2 Turn;
        public Vector2 Pullback;
        public Vector2 Approach;
    }

    internal float Launch(RectTransform source, RectTransform target, Color startColor, Color endColor, double now, float side)
    {
        LoadSparkFrames();
        if (side == 0f)
            side = pathRandom.Next(2) == 0 ? -1f : 1f;

        // 출발 노드는 스크롤·줌으로 움직이므로 RectTransform을 들고 매 프레임 다시 읽는다(Advance)
        Vector2 localSource = GetLocalTarget(source);
        shots.Add(new Shot
        {
            Source = localSource,
            SourceRect = source,
            Target = target,
            StartColor = startColor,
            EndColor = endColor,
            StartedAt = now,
            LaunchAngle = RandomBetween(0f, 85f) * side * Mathf.Deg2Rad,
            ArcScale = RandomBetween(0.76f, 1.24f),
            TurnDistance = RandomBetween(0.24f, 0.36f),
            PullbackScale = RandomBetween(0.88f, 1.12f),
            LastSparkPathPoint = localSource,
            DistanceUntilSpark = NextSparkGap()
        });
        currentTime = now;
        SetVerticesDirty();
        return side;
    }

    internal void Advance(double now)
    {
        if (shots.Count == 0 && sparks.Count == 0)
            return;

        currentTime = now;
        for (int i = shots.Count - 1; i >= 0; i--)
        {
            Shot shot = shots[i];
            FollowSource(ref shot);
            if (shot.Target != null)
                EmitSparks(ref shot, now);

            if (shot.Target == null || now - shot.StartedAt >= FlightDuration * (1f + TrailWindow))
                shots.RemoveAt(i);
            else
                shots[i] = shot;
        }

        for (int i = sparks.Count - 1; i >= 0; i--)
            if (now - sparks[i].StartedAt >= SparkDuration)
                sparks.RemoveAt(i);
        SetVerticesDirty();
    }

    internal void Clear()
    {
        shots.Clear();
        sparks.Clear();
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        gridOrigin = GetGridOrigin();
        foreach (Spark spark in sparks)
            DrawSpark(mesh, spark);

        for (int i = 0; i < shots.Count; i++)
        {
            // 스크롤이 Advance 뒤(LateUpdate 등)에 반영돼도 같은 프레임 노드 자리에서 그린다
            Shot shot = shots[i];
            FollowSource(ref shot);
            shots[i] = shot;
            if (shot.Target == null)
                continue;

            Vector2 target = GetLocalTarget(shot.Target);
            float age = (float)(currentTime - shot.StartedAt);
            DrawFlight(mesh, shot, target, Mathf.Max(0f, age / FlightDuration));
            if (age >= FlightDuration && age < FlightDuration + ImpactDuration)
                DrawImpact(mesh, target, shot.EndColor, Mathf.Clamp01((age - FlightDuration) / ImpactDuration));
        }
    }

    private void LoadSparkFrames()
    {
        if (sparkFrames != null)
            return;

        sparkFrames = Resources.LoadAll<Sprite>("Basic/Shiny_02");
        if (sparkFrames.Length == 0)
            return;

        System.Array.Sort(sparkFrames, (left, right) => left.rect.x.CompareTo(right.rect.x));
        Sprite first = sparkFrames[0];
        sparkAtlas = first.texture;
        Vector4 uv = DataUtility.GetOuterUV(first);
        // The center of the first + frame is a solid white texel.
        solidUv = new Vector2(Mathf.Lerp(uv.x, uv.z, 0.5f - 0.5f / first.rect.width),
            Mathf.Lerp(uv.y, uv.w, 0.5f + 0.5f / first.rect.height));
        SetMaterialDirty();
    }

    private float RandomBetween(float min, float max) => Mathf.Lerp(min, max, (float)pathRandom.NextDouble());

    private float NextSparkGap() => Mathf.Min(RandomBetween(5f, 30f), RandomBetween(5f, 30f));

    private Vector2 GetGridOrigin()
    {
        if (canvas == null || !(canvas.rootCanvas.transform is RectTransform root))
            return Vector2.zero;

        Vector2 origin = rectTransform.InverseTransformPoint(root.TransformPoint(root.rect.min));
        return new Vector2(origin.x - Mathf.Floor(origin.x), origin.y - Mathf.Floor(origin.y));
    }

    private Vector2 GetLocalTarget(RectTransform target) => rectTransform.InverseTransformPoint(target.TransformPoint(target.rect.center));

    // 출발 노드가 움직인 만큼 곡선 출발점과 불꽃 거리 기준점을 같이 옮긴다. 노드가 사라지면 마지막 자리에 둔다.
    private void FollowSource(ref Shot shot)
    {
        if (shot.SourceRect == null)
            return;

        Vector2 source = GetLocalTarget(shot.SourceRect);
        shot.LastSparkPathPoint += source - shot.Source;
        shot.Source = source;
    }

    private void EmitSparks(ref Shot shot, double now)
    {
        if (sparkFrames.Length == 0 || shot.SparkPathSample >= SparkPathSamples)
            return;

        float age = (float)(now - shot.StartedAt);
        int lastSample = Mathf.FloorToInt(Mathf.Clamp01(age / FlightDuration) * SparkPathSamples);
        if (shot.SparkPathSample >= lastSample)
            return;

        FlightPath path = MakeFlightPath(shot, GetLocalTarget(shot.Target));
        // Track distance along the curve so the gaps stay spatial even when the projectile accelerates.
        while (shot.SparkPathSample < lastSample)
        {
            Vector2 start = shot.LastSparkPathPoint;
            float progress = ++shot.SparkPathSample / (float)SparkPathSamples;
            Vector2 end = FlightPoint(progress, path);
            float length = Vector2.Distance(start, end);
            float travelled = 0f;
            while (length - travelled >= shot.DistanceUntilSpark)
            {
                travelled += shot.DistanceUntilSpark;
                float fraction = travelled / length;
                float sparkleProgress = (shot.SparkPathSample - 1f + fraction) / SparkPathSamples;
                double tailPassedAt = shot.StartedAt + (sparkleProgress + TrailWindow) * FlightDuration;
                if (now - tailPassedAt < SparkDuration)
                {
                    sparks.Add(new Spark
                    {
                        Position = Vector2.LerpUnclamped(start, end, fraction),
                        Tint = Color.Lerp(shot.StartColor, shot.EndColor, sparkleProgress),
                        StartedAt = tailPassedAt
                    });
                }
                shot.DistanceUntilSpark = NextSparkGap();
            }
            shot.DistanceUntilSpark -= length - travelled;
            shot.LastSparkPathPoint = end;
        }
    }

    private void DrawSpark(VertexHelper mesh, Spark spark)
    {
        if (currentTime < spark.StartedAt)
            return;

        float age = (float)((currentTime - spark.StartedAt) / SparkDuration);
        int frameIndex = Mathf.Clamp((int)(age * sparkFrames.Length), 0, sparkFrames.Length - 1);
        Sprite frame = sparkFrames[frameIndex];
        Vector2 center = SnapToGrid(spark.Position);
        Vector2 halfSize = frame.rect.size * 0.5f;
        AddRect(mesh, center - halfSize, center + halfSize, spark.Tint, DataUtility.GetOuterUV(frame));
    }

    private static FlightPath MakeFlightPath(Shot shot, Vector2 target)
    {
        Vector2 delta = target - shot.Source;
        float arc = Mathf.Clamp(delta.magnitude * 0.24f, 12f, 38f) * shot.ArcScale;
        Vector2 forward = delta.normalized;
        Vector2 lateral = Vector2.right * (arc * Mathf.Sin(shot.LaunchAngle));
        Vector2 towardCamera = Vector2.down * (arc * Mathf.Cos(shot.LaunchAngle));
        Vector2 turn = shot.Source + delta * shot.TurnDistance + lateral + towardCamera * 0.55f;
        return new FlightPath
        {
            Start = shot.Source,
            Target = target,
            Turn = turn,
            Pullback = shot.Source + (lateral + towardCamera) * shot.PullbackScale -
                Vector2.up * (forward.y * arc * 0.65f),
            Approach = turn - (target - turn).normalized * arc
        };
    }

    private void DrawFlight(VertexHelper mesh, Shot shot, Vector2 target, float progress)
    {
        FlightPath path = MakeFlightPath(shot, target);
        float tailStart = Mathf.Max(0f, progress - TrailWindow);
        float head = Mathf.Min(progress, 1f);
        Vector2Int previous = GetGridPixel(FlightPoint(tailStart, path));
        for (int i = 1; i <= TrailSegments; i++)
        {
            float along = i / (float)TrailSegments;
            float time = Mathf.Lerp(tailStart, head, along);
            float strength = 1f - (progress - time) / TrailWindow;
            Vector2Int point = GetGridPixel(FlightPoint(time, path));
            Color tint = Color.Lerp(shot.StartColor, shot.EndColor, time);
            tint.a = Mathf.Clamp01(strength) * 0.85f;
            DrawPixelLine(mesh, previous, point, tint, strength > 0.35f);
            previous = point;
        }

        if (progress >= 1f)
            return;

        Color headColor = Color.Lerp(shot.StartColor, shot.EndColor, progress);
        // Front-facing launches briefly grow by one whole dot as they move toward the viewer.
        float depth = Mathf.Cos(shot.LaunchAngle) * Mathf.Sin(Mathf.PI * Mathf.Clamp01(progress / (CurveEnd * 1.5f)));
        AddCross(mesh, previous, depth > 0.55f ? 2 : 1, headColor);
        AddSolidRect(mesh, previous, Vector2.one, Color.Lerp(headColor, Color.white, 0.55f));
    }

    // Lumi's shot pulls back into a curved turn and then accelerates straight to its target.
    private static Vector2 FlightPoint(float progress, FlightPath path)
    {
        if (progress >= CurveEnd)
        {
            float t = (progress - CurveEnd) / (1f - CurveEnd);
            return Vector2.LerpUnclamped(path.Turn, path.Target, t * (0.35f + 0.65f * t));
        }

        float u = progress / CurveEnd;
        float v = 1f - u;
        return v * v * v * path.Start + 3f * v * v * u * path.Pullback +
            3f * v * u * u * path.Approach + u * u * u * path.Turn;
    }

    private void DrawImpact(VertexHelper mesh, Vector2 target, Color tint, float progress)
    {
        tint.a = 1f - progress;
        AddCross(mesh, GetGridPixel(target), Mathf.RoundToInt(Mathf.Lerp(3f, 0f, progress)), tint);
        for (int i = 0; i < 4; i++)
        {
            float angle = (i + 0.5f) * Mathf.PI * 0.5f;
            Vector2 offset = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * Mathf.Lerp(3f, 9f, progress);
            AddSolidRect(mesh, GetGridPixel(target + offset), Vector2.one, tint);
        }
    }

    private Vector2Int GetGridPixel(Vector2 point) => Vector2Int.FloorToInt(point - gridOrigin);

    private Vector2 SnapToGrid(Vector2 point) => Vector2Int.RoundToInt(point - gridOrigin) + gridOrigin;

    private void DrawPixelLine(VertexHelper mesh, Vector2Int start, Vector2Int end, Color tint, bool thick)
    {
        int dx = Mathf.Abs(end.x - start.x);
        int dy = -Mathf.Abs(end.y - start.y);
        int stepX = start.x < end.x ? 1 : -1;
        int stepY = start.y < end.y ? 1 : -1;
        int error = dx + dy;
        Vector2Int edge = dx >= -dy ? Vector2Int.up : Vector2Int.right;
        Color edgeTint = tint;
        edgeTint.a *= 0.65f;
        while (start != end)
        {
            int twiceError = 2 * error;
            if (twiceError >= dy)
            {
                error += dy;
                start.x += stepX;
            }
            if (twiceError <= dx)
            {
                error += dx;
                start.y += stepY;
            }
            AddSolidRect(mesh, start, Vector2.one, tint);
            if (thick)
                AddSolidRect(mesh, start + edge, Vector2.one, edgeTint);
        }
    }

    private void AddCross(VertexHelper mesh, Vector2Int center, int radius, Color tint)
    {
        AddSolidRect(mesh, center + Vector2Int.left * radius, new Vector2(radius * 2 + 1, 1f), tint);
        if (radius == 0)
            return;

        AddSolidRect(mesh, center + Vector2Int.down * radius, new Vector2(1f, radius), tint);
        AddSolidRect(mesh, center + Vector2Int.up, new Vector2(1f, radius), tint);
    }

    private void AddSolidRect(VertexHelper mesh, Vector2Int pixel, Vector2 size, Color tint)
    {
        Vector2 min = pixel + gridOrigin;
        AddRect(mesh, min, min + size, tint, new Vector4(solidUv.x, solidUv.y, solidUv.x, solidUv.y));
    }

    private static void AddRect(VertexHelper mesh, Vector2 min, Vector2 max, Color tint, Vector4 uv)
    {
        int index = mesh.currentVertCount;
        mesh.AddVert(min, tint, new Vector2(uv.x, uv.y));
        mesh.AddVert(new Vector2(min.x, max.y), tint, new Vector2(uv.x, uv.w));
        mesh.AddVert(max, tint, new Vector2(uv.z, uv.w));
        mesh.AddVert(new Vector2(max.x, min.y), tint, new Vector2(uv.z, uv.y));
        mesh.AddTriangle(index, index + 1, index + 2);
        mesh.AddTriangle(index, index + 2, index + 3);
    }
}
