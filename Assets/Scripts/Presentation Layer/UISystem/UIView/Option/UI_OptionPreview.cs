using System;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

/// <summary>옵션 미리보기 창의 장면. 값은 셰이더의 장면 번호와 같습니다.</summary>
public enum EOptionPreviewScene
{
    Fire = 0,
    Highlight = 1,
    Crosshair = 2,
    Constellation = 3
}

/// <summary>
/// 옵션 목록 오른쪽의 미리보기 창 하나를 맡습니다. 보기 전용이라 선택·클릭에 걸리지 않습니다.
/// 찍어 둔 장면을 UI 셰이더(UI/OptionPreview) 한 장으로 그리고, 설정값은 읽기만 합니다.
/// 시간 정지(ESC) 중에도 움직여야 하므로 unscaledDeltaTime을 씁니다. 창이 보일 때만 Update가 돕니다.
/// 텍스처는 옵션을 열 때 비동기로 불러오고 닫으면 내립니다.
/// 별 연결고리 장면(블룸 효과 줄)만 작은 그림판에 바탕·안개·연결고리를 그리고 블룸을 계산합니다(UI/OptionPreviewBloom).
/// 그림판은 그 장면이 보이거나 넘어가는 동안에만 만들어 둡니다.
/// </summary>
public class UI_OptionPreview : MonoBehaviour
{
    private const string ResourceRoot = "OptionPreview/";
    private const int GradeAssetIndex = 10;
    private const int StarTextureIndex = 11;    // StarTiles, StarMap, StarPalette, StarAbove
    private const int StarLineIndex = 15;
    private const int GradeHeader = 5;          // 블룸 배율 셋(모닥불, 크로스헤어, 별 바탕), 별 장면 한가운데의 월드 x·y
    private const int GradeStride = 5;          // 색(3), 밝기, 채도 배율
    private const int LutSize = 32;
    private const int GradeTableLength = LutSize * LutSize * LutSize * GradeStride;     // 1스테이지 표 다음에 3스테이지 표
    private const int FrameCount = 300;         // 10초 반복
    private const float FramesPerSecond = 30f;
    private const int StarFrameCount = 270;     // 9초 반복(초당 30장)
    private const int StarSceneWidth = 300;     // 창 안쪽(100x176)의 3배. 연결고리의 점이 아트 격자에 맞지 않는다.
    private const int StarSceneHeight = 528;
    // 게임 블룸(Global Post Process Volume Profile 2)의 값. 세기는 셰이더의 STAR_BLOOM.
    private const int BloomMipCount = 6;
    private const float BloomThreshold = 1.345f;
    private const float BloomScatter = 0.7f;
    private const int BasePass = 0;
    private const int LinePass = 1;
    private const int PrefilterPass = 2;
    private const int BlurHorizontalPass = 3;
    private const int BlurVerticalPass = 4;
    private const int UpsamplePass = 5;
    private const float MaxStep = 0.05f;
    private const float FollowRate = 16f;
    private const float FollowSnap = 0.2f;
    private const float SceneFadeSeconds = 0.2f;
    private const float LateFadeSeconds = 0.16f;
    private const float ChromaFocused = 0.5f;   // 지진 때의 세기
    private const float ChromaRate = 12f;
    private const float ShakeSeconds = 0.3f;
    private const float ShakeStrength = 5f;
    private const float ShakePeriod = 1.5f;
    private const float ShakeFirstDelay = 0.25f;
    private const float BlinkSeconds = 0.15f;
    private const float BlinkTwiceSeconds = 0.35f;
    private const float BlinkSecondStart = 0.2f;

    // 창 안쪽이 640×360 화면에서 놓이는 자리(색수차 계산용)
    private static readonly Vector4 InnerRect = new Vector4(476f, 92f, 100f, 176f);

    private static readonly string[] AssetNames =
    {
        "FireTiles", "FireMap", "FirePalette", "GlowIndex", "GlowPalette",
        "FireBase", "CrossBase", "CrossMask", "CrossGlow", "Highlight", "Grade",
        "StarTiles", "StarMap", "StarPalette", "StarAbove", "StarLine"
    };

    private static readonly int[] TextureIds =
    {
        Shader.PropertyToID("_FireTiles"), Shader.PropertyToID("_FireMap"), Shader.PropertyToID("_FirePalette"),
        Shader.PropertyToID("_GlowIndex"), Shader.PropertyToID("_GlowPalette"), Shader.PropertyToID("_FireBase"),
        Shader.PropertyToID("_CrossBase"), Shader.PropertyToID("_CrossMask"), Shader.PropertyToID("_CrossGlow"),
        Shader.PropertyToID("_Highlight")
    };

    private static readonly int LutId = Shader.PropertyToID("_Lut");
    private static readonly int EvId = Shader.PropertyToID("_Ev");
    private static readonly int BloomId = Shader.PropertyToID("_Bloom");
    private static readonly int ChromaId = Shader.PropertyToID("_Chroma");
    private static readonly int FrameId = Shader.PropertyToID("_Frame");
    private static readonly int CrossId = Shader.PropertyToID("_Cross");
    private static readonly int MixId = Shader.PropertyToID("_Mix");
    private static readonly int SceneFromId = Shader.PropertyToID("_SceneFrom");
    private static readonly int SceneToId = Shader.PropertyToID("_SceneTo");
    private static readonly int BlinkId = Shader.PropertyToID("_Blink");
    private static readonly int GlowScaleId = Shader.PropertyToID("_GlowScale");
    private static readonly int CrossGlowScaleId = Shader.PropertyToID("_CrossGlowScale");
    private static readonly int HighlightModeId = Shader.PropertyToID("_HighlightMode");
    private static readonly int HighlightColorId = Shader.PropertyToID("_HighlightColor");
    private static readonly int OffsetId = Shader.PropertyToID("_Offset");
    private static readonly int ScreenId = Shader.PropertyToID("_Screen");
    private static readonly int StarLutId = Shader.PropertyToID("_StarLut");
    private static readonly int StarSceneId = Shader.PropertyToID("_StarScene");
    private static readonly int StarBloomId = Shader.PropertyToID("_StarBloom");

    // UI/OptionPreviewBloom
    private static readonly int[] StarTextureIds =
    {
        Shader.PropertyToID("_StarTiles"), Shader.PropertyToID("_StarMap"), Shader.PropertyToID("_StarPalette"),
        Shader.PropertyToID("_StarAbove")
    };
    private static readonly int StarFrameId = Shader.PropertyToID("_StarFrame");
    private static readonly int StarHotId = Shader.PropertyToID("_StarHot");
    private static readonly int StarCenterId = Shader.PropertyToID("_StarCenter");
    private static readonly int PreviewTimeId = Shader.PropertyToID("_PreviewTime");
    private static readonly int SourceId = Shader.PropertyToID("_Source");
    private static readonly int LowId = Shader.PropertyToID("_Low");
    private static readonly int DestId = Shader.PropertyToID("_Dest");
    private static readonly int TexelId = Shader.PropertyToID("_Texel");
    private static readonly int ScatterId = Shader.PropertyToID("_Scatter");

    // 게임 재질에서 읽어 오는 값(재질은 고치지 않는다)
    private static readonly string[] HazeVectors = { "_HazeColor", "_HazeDrift" };
    private static readonly string[] HazeFloats =
    {
        "_HazeMaxAlpha", "_HazeScale", "_HazeCoverage", "_HazeSoftness", "_HazeEvolve", "_HazeWarp", "_HazeSteps"
    };
    private static readonly string[] LineVectors = { "_ShimmerColor" };
    private static readonly string[] LineFloats =
    {
        "_EmissionIntensity", "_EdgeFadeLength", "_PulseSpeed", "_TwinkleSpeed", "_ColorShiftSpeed", "_EnablePingPong",
        "_FlowSpeed", "_FlowWidth", "_FlowIntensity", "_EnablePixelWave", "_WaveSpeed", "_WaveFrequency", "_WaveAmplitudePixels"
    };

    // 흔들림에 쓰는 1차원 그레이디언트 잡음 두 줄
    private static readonly float[] ShakeGradients = CreateShakeGradients();

    // 텍스처는 창끼리 함께 쓴다. 쓰는 창이 없으면 내린다.
    private static ResourceRequest[] requests;
    private static int holderCount = 0;
    private static Action<AsyncOperation> cachedOnLoaded;

    //외부 의존성
    [SerializeField] private RawImage screen;
    [SerializeField] private Shader previewShader;
    [SerializeField] private Shader bloomShader;
    [SerializeField, Tooltip("3스테이지 안개 재질(값만 읽음)")] private Material hazeMaterial;
    [SerializeField, Tooltip("별 연결고리 재질(값만 읽음)")] private Material lineMaterial;

    private SettingsManager settings;

    //내부 의존성
    private RectTransform rectTransform;
    private Vector2 basePosition;
    private Material material;
    private Texture3D lutTexture;
    private NativeArray<float> gradeTable;
    private Texture3D starLutTexture;
    private Material bloomMaterial;
    private CommandBuffer commands;
    private MaterialPropertyBlock drawBlock;
    private Mesh starLine;
    private RenderTexture starScene;
    private readonly RenderTexture[] bloomDown = new RenderTexture[BloomMipCount];
    private readonly RenderTexture[] bloomUp = new RenderTexture[BloomMipCount];
    private readonly System.Random random = new System.Random();    // 게임의 난수 흐름을 건드리지 않는다

    // 값 따라가기: 색수차, 명도, 채도, 블룸, 흔들림, 크로스헤어
    private float chromaValue;
    private float brightnessValue;
    private float saturationValue;
    private float bloomValue;
    private float shakeValue;
    private float crossValue;
    private float shakeSetting;

    //상태 변수
    private bool isShown = false;
    private bool isHolding = false;
    private bool isReady = false;
    private bool isFrozen = false;
    private bool needsSnap = true;
    private bool isChromaFocused = false;
    private bool isShakeFocused = false;
    private bool isStarStageOn = false;
    private EOptionPreviewScene scene = EOptionPreviewScene.Fire;
    private EOptionPreviewScene sceneFrom = EOptionPreviewScene.Fire;
    private EOptionPreviewScene sceneTo = EOptionPreviewScene.Fire;
    private float sceneMix = 1f;
    private float appearAlpha = 1f;
    private float lateFadeTime = LateFadeSeconds;
    private double elapsed = 0.0;
    private float noiseTime = 0f;
    private double shakeStart = -9.0;
    private float chromaAmount = 0f;
    private float blinkTime = 0f;
    private float blinkNext = 2f;
    private int blinkCount = 1;

    // 값이 바뀔 때만 재질에 쓰기 위한 마지막 값
    private float writtenEv;
    private float writtenBloom;
    private float writtenChroma;
    private float writtenFrame;
    private float writtenCross;
    private float writtenMix;
    private float writtenBlink;
    private float writtenHighlightMode;
    private int writtenHighlightColor;
    private int writtenSceneFrom;
    private int writtenSceneTo;
    private Vector2 writtenOffset;
    private float writtenDrop;
    private float lutSaturation;

    /// <summary>창 자리를 차지하고 있는지입니다. (불러오는 중이어도 true)</summary>
    public bool IsShown => isShown;

    //퍼블릭 초기화 및 제어 메서드
    public void Initialize(SettingsManager _settings)
    {
        settings = _settings;
        rectTransform = (RectTransform)transform;
        basePosition = rectTransform.anchoredPosition;

        if (null == material && null != previewShader)
        {
            material = new Material(previewShader) { hideFlags = HideFlags.HideAndDontSave };
            material.SetVector(ScreenId, InnerRect);
        }
        if (null == bloomMaterial && null != bloomShader && null != hazeMaterial && null != lineMaterial)
        {
            bloomMaterial = new Material(bloomShader) { hideFlags = HideFlags.HideAndDontSave };
            CopyValues(hazeMaterial, HazeVectors, HazeFloats);
            CopyValues(lineMaterial, LineVectors, LineFloats);
            bloomMaterial.SetFloat(ScatterId, Mathf.Lerp(0.05f, 0.95f, BloomScatter));
            commands = new CommandBuffer { name = "OptionPreviewBloom" };
            drawBlock = new MaterialPropertyBlock();
        }
        if (null != screen)
        {
            screen.material = material;
            screen.raycastTarget = false;
            screen.enabled = false;
        }
        enabled = false;
    }

    /// <summary>옵션을 열 때 부릅니다. _canShow면 창이 보이지 않는 탭이어도 미리 불러옵니다.</summary>
    public void Open(bool _canShow)
    {
        isFrozen = false;
        needsSnap = true;
        isChromaFocused = false;
        isShakeFocused = false;
        scene = EOptionPreviewScene.Fire;
        if (true == _canShow) Hold();
    }

    public void SetVisible(bool _bVisible)
    {
        if (isShown == _bVisible) return;

        isShown = _bVisible;
        enabled = _bVisible;
        if (null == screen) return;

        if (false == _bVisible)
        {
            screen.enabled = false;
            ReleaseStarStage();
            return;
        }

        Hold();
        needsSnap = true;
        if (true == isReady)
        {
            // 첫 프레임부터 지금 값이 보이게 바로 그린다.
            Step(0f);
            screen.enabled = true;
            ApplyAlpha();
        }
    }

    public void SetScene(EOptionPreviewScene _scene)
    {
        scene = _scene;
    }

    /// <summary>색수차·카메라 흔들림 항목을 고르고 있는 동안 켭니다.</summary>
    public void SetEffects(bool _isChromaFocused, bool _isShakeFocused)
    {
        if (true == _isShakeFocused && false == isShakeFocused) shakeStart = elapsed + ShakeFirstDelay;
        isChromaFocused = _isChromaFocused;
        isShakeFocused = _isShakeFocused;
    }

    /// <summary>닫기 시작할 때 부릅니다. 되돌린 값이 비치지 않게 보이던 장면에서 멈춥니다.</summary>
    public void Freeze()
    {
        isFrozen = true;
    }

    /// <summary>열기·탭 넘기기의 투명도와 아래로 밀린 거리입니다. (1, 0)이면 원래 모습입니다.</summary>
    public void SetAppear(float _alpha, float _y)
    {
        if (null == rectTransform) return;

        appearAlpha = _alpha;
        Vector2 _position = basePosition + new Vector2(0f, _y);
        if (rectTransform.anchoredPosition != _position) rectTransform.anchoredPosition = _position;
        ApplyAlpha();
    }

    /// <summary>옵션이 닫힌 뒤 부릅니다. 창을 끄고 텍스처를 내립니다.</summary>
    public void Release()
    {
        isShown = false;
        enabled = false;
        isFrozen = false;
        if (null != screen) screen.enabled = false;
        DestroyStarStage();

        if (true == isReady)
        {
            isReady = false;
            gradeTable = default;
            if (null != material)
            {
                for (int i = 0; TextureIds.Length > i; i++) material.SetTexture(TextureIds[i], null);
                material.SetTexture(LutId, null);
                material.SetTexture(StarLutId, null);
            }
            if (null != bloomMaterial)
            {
                for (int i = 0; StarTextureIds.Length > i; i++) bloomMaterial.SetTexture(StarTextureIds[i], null);
            }
            starLine = null;
        }
        if (null != lutTexture)
        {
            Destroy(lutTexture);
            lutTexture = null;
        }
        if (null != starLutTexture)
        {
            Destroy(starLutTexture);
            starLutTexture = null;
        }
        if (true == isHolding)
        {
            isHolding = false;
            holderCount--;
            UnloadIfUnused();
        }
    }

    /// <summary>_dt만큼 진행해 재질에 씁니다. 정한 시각의 모습을 확인할 때도 씁니다.</summary>
    public void Step(float _dt)
    {
        if (false == isReady || null == settings) return;

        SettingsData _data = settings.Current;
        elapsed += _dt;
        noiseTime += _dt;

        bool _snap = needsSnap;
        needsSnap = false;

        float _blend = 1f - Mathf.Exp(-_dt * FollowRate);
        chromaValue = Follow(chromaValue, _data.chromaticAberration, _blend, _snap);
        brightnessValue = Follow(brightnessValue, _data.brightness, _blend, _snap);
        saturationValue = Follow(saturationValue, _data.saturation, _blend, _snap);
        bloomValue = Follow(bloomValue, _data.bloom, _blend, _snap);
        shakeValue = Follow(shakeValue, _data.cameraShake, _blend, _snap);
        crossValue = Follow(crossValue, _data.crosshairBrightness, _blend, _snap);

        // 흔들림 값을 바꾸면 바로 한 번, 고르고 있으면 주기마다
        if (false == _snap && shakeSetting != _data.cameraShake) shakeStart = elapsed;
        shakeSetting = _data.cameraShake;
        if (true == isShakeFocused && ShakePeriod < elapsed - shakeStart) shakeStart = elapsed;

        StepBlink(_dt);
        StepScene(_dt, _snap);

        float _chromaTarget = (true == isChromaFocused) ? ChromaFocused : 0f;
        chromaAmount += (_chromaTarget - chromaAmount) * (1f - Mathf.Exp(-_dt * ChromaRate));
        if (0.0005f > Mathf.Abs(chromaAmount - _chromaTarget)) chromaAmount = _chromaTarget;

        Write(_data, _snap);

        if (EOptionPreviewScene.Constellation == sceneTo || (EOptionPreviewScene.Constellation == sceneFrom && 1f > sceneMix))
        {
            DrawStarStage((float)elapsed, (int)(elapsed * FramesPerSecond) % StarFrameCount);
        }
        else
        {
            ReleaseStarStage();
        }
    }

    /// <summary>별 연결고리 장면의 그림판과 블룸 층을 그립니다. 정한 시각·바탕 프레임의 모습을 확인할 때도 씁니다.</summary>
    public void DrawStarStage(float _time, int _frame)
    {
        if (false == isReady || null == bloomMaterial) return;

        PrepareStarStage();
        bloomMaterial.SetFloat(PreviewTimeId, _time);
        bloomMaterial.SetFloat(StarFrameId, _frame);

        commands.Clear();
        commands.SetRenderTarget(starScene, RenderBufferLoadAction.DontCare, RenderBufferStoreAction.Store);
        drawBlock.Clear();
        commands.DrawProcedural(Matrix4x4.identity, bloomMaterial, BasePass, MeshTopology.Triangles, 3, 1, drawBlock);
        commands.DrawMesh(starLine, Matrix4x4.identity, bloomMaterial, 0, LinePass);

        float _threshold = Mathf.GammaToLinearSpace(BloomThreshold);
        AddBlit(starScene, bloomDown[0], PrefilterPass, new Vector2(_threshold, _threshold * 0.5f), null);
        for (int i = 1; BloomMipCount > i; i++)
        {
            AddBlit(bloomDown[i - 1], bloomUp[i], BlurHorizontalPass, Vector2.zero, null);
            AddBlit(bloomUp[i], bloomDown[i], BlurVerticalPass, Vector2.zero, null);
        }
        for (int i = BloomMipCount - 2; 0 <= i; i--)
        {
            AddBlit(bloomDown[i], bloomUp[i], UpsamplePass, Vector2.zero, (BloomMipCount - 2 == i) ? bloomDown[i + 1] : bloomUp[i + 1]);
        }

        RenderTexture _previous = RenderTexture.active;
        Graphics.ExecuteCommandBuffer(commands);
        RenderTexture.active = _previous;
    }

    //내부 메서드
    private static float[] CreateShakeGradients()
    {
        System.Random _random = new System.Random(7);
        float[] _gradients = new float[512];
        float[] _values = { 1f, -1f, 1f, -1f, 0f };
        for (int i = 0; _gradients.Length > i; i++) _gradients[i] = _values[_random.Next(_values.Length)];
        return _gradients;
    }

    private static float Noise(int _line, float _x)
    {
        int _i = Mathf.FloorToInt(_x);
        float _f = _x - _i;
        float _u = _f * _f * _f * ((_f * ((_f * 6f) - 15f)) + 10f);
        float _left = ShakeGradients[(_line * 256) + (_i & 255)] * _f * (1f - _u);
        float _right = ShakeGradients[(_line * 256) + ((_i + 1) & 255)] * (_f - 1f) * _u;
        return 0.674f * (_left + _right);
    }

    private static float Follow(float _shown, float _target, float _blend, bool _snap)
    {
        if (true == _snap) return _target;

        _shown += (_target - _shown) * _blend;
        return (FollowSnap > Mathf.Abs(_shown - _target)) ? _target : _shown;
    }

    // 2~5초마다 0.15초, 1~2회 감는다.
    private void StepBlink(float _dt)
    {
        blinkTime += _dt;
        float _since = blinkTime - blinkNext;
        if (((2 == blinkCount) ? BlinkTwiceSeconds : BlinkSeconds) <= _since)
        {
            blinkTime = 0f;
            blinkNext = 2f + ((float)random.NextDouble() * 3f);
            blinkCount = 1 + random.Next(2);
        }
    }

    private bool IsEyeShut()
    {
        float _since = blinkTime - blinkNext;
        if (0f > _since) return false;
        return BlinkSeconds > _since || (2 == blinkCount && BlinkSecondStart <= _since && BlinkTwiceSeconds > _since);
    }

    // 장면이 바뀔 때는 겹쳐 넘긴다. 넘기는 중에 되돌아가면 그 자리에서 거꾸로 간다.
    private void StepScene(float _dt, bool _snap)
    {
        if (true == _snap)
        {
            sceneFrom = scene;
            sceneTo = scene;
            sceneMix = 1f;
            return;
        }

        if (scene != sceneTo)
        {
            if (scene == sceneFrom && 1f > sceneMix)
            {
                sceneFrom = sceneTo;
                sceneTo = scene;
                sceneMix = 1f - sceneMix;
            }
            else if (1f <= sceneMix)
            {
                sceneFrom = sceneTo;
                sceneTo = scene;
                sceneMix = 0f;
            }
        }
        sceneMix = Mathf.Min(1f, sceneMix + (_dt / SceneFadeSeconds));
    }

    private void Write(in SettingsData _data, bool _force)
    {
        SetFloat(EvId, -2f * (1f - (brightnessValue * 0.01f)), ref writtenEv, _force);
        SetFloat(BloomId, 0.5f + (0.005f * bloomValue), ref writtenBloom, _force);
        SetFloat(ChromaId, chromaAmount * chromaValue * 0.01f, ref writtenChroma, _force);
        SetFloat(FrameId, (int)(elapsed * FramesPerSecond) % FrameCount, ref writtenFrame, _force);
        SetFloat(CrossId, crossValue * 0.01f, ref writtenCross, _force);
        SetFloat(MixId, sceneMix, ref writtenMix, _force);
        SetFloat(BlinkId, (true == IsEyeShut()) ? 1f : 0f, ref writtenBlink, _force);
        SetFloat(HighlightModeId, (int)_data.characterHighlight, ref writtenHighlightMode, _force);

        if (true == _force || writtenSceneFrom != (int)sceneFrom)
        {
            writtenSceneFrom = (int)sceneFrom;
            material.SetFloat(SceneFromId, writtenSceneFrom);
        }
        if (true == _force || writtenSceneTo != (int)sceneTo)
        {
            writtenSceneTo = (int)sceneTo;
            material.SetFloat(SceneToId, writtenSceneTo);
        }
        if (true == _force || writtenHighlightColor != (int)_data.characterHighlightColor)
        {
            writtenHighlightColor = (int)_data.characterHighlightColor;
            // 색 변환 없이 sRGB 값 그대로 넘긴다.
            Color _color = CharacterHighlightOverlay.GetHighlightColor(_data.characterHighlightColor);
            material.SetVector(HighlightColorId, new Vector4(_color.r, _color.g, _color.b, 1f));
        }

        Vector2 _offset = Vector2.zero;
        float _sinceShake = (float)(elapsed - shakeStart);
        if (0f <= _sinceShake && ShakeSeconds > _sinceShake)
        {
            float _amount = ShakeStrength * shakeValue * 0.01f * (1f - (_sinceShake / ShakeSeconds)) * 0.1f * 32f;
            _offset = new Vector2(Noise(0, noiseTime * 25f), Noise(1, (noiseTime * 25f) + 7.3f)) * _amount;
        }
        if (true == _force || writtenOffset != _offset)
        {
            writtenOffset = _offset;
            material.SetVector(OffsetId, _offset);
        }

        // 1.08: 게임의 채도 +8(1·3스테이지 공통). 표는 새로 만들었거나 채도 값이 바뀐 프레임에만 다시 채운다.
        float _saturation = saturationValue * 0.0108f;
        if (lutSaturation != _saturation)
        {
            lutSaturation = _saturation;
            FillLut(lutTexture, GradeHeader, _saturation);
            FillLut(starLutTexture, GradeHeader + GradeTableLength, _saturation);
        }
    }

    private void SetFloat(int _id, float _value, ref float _written, bool _force)
    {
        if (false == _force && _written == _value) return;

        _written = _value;
        material.SetFloat(_id, _value);
    }

    private void FillLut(Texture3D _lut, int _offset, float _saturation)
    {
        NativeArray<Color32> _pixels = _lut.GetPixelData<Color32>(0);
        for (int i = 0; _pixels.Length > i; i++)
        {
            float _luma = gradeTable[_offset + 3];
            float _scale = _saturation * gradeTable[_offset + 4];
            _pixels[i] = new Color32(
                ToByte(_luma + (_scale * (gradeTable[_offset] - _luma))),
                ToByte(_luma + (_scale * (gradeTable[_offset + 1] - _luma))),
                ToByte(_luma + (_scale * (gradeTable[_offset + 2] - _luma))),
                255);
            _offset += GradeStride;
        }
        _lut.Apply(false, false);
    }

    private static Texture3D CreateLut()
    {
        return new Texture3D(LutSize, LutSize, LutSize, TextureFormat.RGBA32, false, true)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.HideAndDontSave
        };
    }

    private void CopyValues(Material _source, string[] _vectors, string[] _floats)
    {
        for (int i = 0; _vectors.Length > i; i++) bloomMaterial.SetVector(_vectors[i], _source.GetVector(_vectors[i]));
        for (int i = 0; _floats.Length > i; i++) bloomMaterial.SetFloat(_floats[i], _source.GetFloat(_floats[i]));
    }

    // 게임과 같은 HDR 정밀도(R11G11B10)를 쓴다.
    private static RenderTexture CreateTarget(int _width, int _height)
    {
        RenderTextureFormat _format = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RGB111110Float)
            ? RenderTextureFormat.RGB111110Float
            : RenderTextureFormat.DefaultHDR;
        return new RenderTexture(_width, _height, 0, _format)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.HideAndDontSave
        };
    }

    // 그림판은 처음 쓸 때 만들고, 장면에서 벗어나면 그래픽 메모리만 내렸다가 다시 올린다.
    private void PrepareStarStage()
    {
        if (null == starScene)
        {
            starScene = CreateTarget(StarSceneWidth, StarSceneHeight);
            int _width = StarSceneWidth;
            int _height = StarSceneHeight;
            for (int i = 0; BloomMipCount > i; i++)
            {
                _width = Mathf.Max(1, _width >> 1);
                _height = Mathf.Max(1, _height >> 1);
                bloomDown[i] = CreateTarget(_width, _height);
                bloomUp[i] = CreateTarget(_width, _height);
            }
        }
        if (true == isStarStageOn && true == starScene.IsCreated()) return;

        isStarStageOn = true;
        starScene.Create();
        for (int i = 0; BloomMipCount > i; i++)
        {
            bloomDown[i].Create();
            bloomUp[i].Create();
        }
        material.SetTexture(StarSceneId, starScene);
        material.SetTexture(StarBloomId, bloomUp[0]);
    }

    private void ReleaseStarStage()
    {
        if (false == isStarStageOn) return;

        isStarStageOn = false;
        if (null != material)
        {
            material.SetTexture(StarSceneId, null);
            material.SetTexture(StarBloomId, null);
        }
        if (null != starScene) starScene.Release();
        for (int i = 0; BloomMipCount > i; i++)
        {
            if (null != bloomDown[i]) bloomDown[i].Release();
            if (null != bloomUp[i]) bloomUp[i].Release();
        }
    }

    private void DestroyStarStage()
    {
        ReleaseStarStage();
        if (null == starScene) return;

        Destroy(starScene);
        starScene = null;
        for (int i = 0; BloomMipCount > i; i++)
        {
            Destroy(bloomDown[i]);
            Destroy(bloomUp[i]);
            bloomDown[i] = null;
            bloomUp[i] = null;
        }
    }

    // _threshold는 기준 통과 단계만, _low는 올려 섞기 단계만 씁니다.
    private void AddBlit(RenderTexture _source, RenderTexture _target, int _pass, Vector2 _threshold, RenderTexture _low)
    {
        drawBlock.Clear();
        drawBlock.SetTexture(SourceId, _source);
        if (null != _low) drawBlock.SetTexture(LowId, _low);
        drawBlock.SetVector(DestId, new Vector4(1f / _target.width, 1f / _target.height, _threshold.x, _threshold.y));
        drawBlock.SetVector(TexelId, new Vector4(1f / _source.width, 1f / _source.height, 0f, 0f));
        commands.SetRenderTarget(_target, RenderBufferLoadAction.DontCare, RenderBufferStoreAction.Store);
        commands.DrawProcedural(Matrix4x4.identity, bloomMaterial, _pass, MeshTopology.Triangles, 3, 1, drawBlock);
    }

    private static byte ToByte(float _value)
    {
        int _byte = (int)((_value * 255f) + 0.5f);
        return (byte)((0 > _byte) ? 0 : (255 < _byte) ? 255 : _byte);
    }

    private void ApplyAlpha()
    {
        if (null == screen) return;

        float _late = (LateFadeSeconds > lateFadeTime) ? lateFadeTime / LateFadeSeconds : 1f;
        screen.canvasRenderer.SetAlpha(appearAlpha * _late);

        // 창이 내려와 있는 만큼 색수차 기준 자리도 옮긴다.
        float _drop = basePosition.y - rectTransform.anchoredPosition.y;
        if (null != material && writtenDrop != _drop)
        {
            writtenDrop = _drop;
            material.SetVector(ScreenId, new Vector4(InnerRect.x, InnerRect.y + _drop, InnerRect.z, InnerRect.w));
        }
    }

    private void Hold()
    {
        if (true == isHolding) return;

        isHolding = true;
        holderCount++;
        if (null != requests) return;

        if (null == cachedOnLoaded) cachedOnLoaded = OnAssetLoaded;
        requests = new ResourceRequest[AssetNames.Length];
        for (int i = 0; AssetNames.Length > i; i++)
        {
            Type _type = (GradeAssetIndex == i) ? typeof(TextAsset) : (StarLineIndex == i) ? typeof(Mesh) : typeof(Texture2D);
            requests[i] = Resources.LoadAsync(ResourceRoot + AssetNames[i], _type);
            requests[i].completed += cachedOnLoaded;
        }
    }

    // 다 불러오기 전에 모두 닫은 경우는 불러오기가 끝날 때 내린다.
    private static void OnAssetLoaded(AsyncOperation _operation)
    {
        UnloadIfUnused();
    }

    private static void UnloadIfUnused()
    {
        if (0 < holderCount || null == requests) return;

        for (int i = 0; requests.Length > i; i++)
        {
            if (null == requests[i] || false == requests[i].isDone) return;
        }
        for (int i = 0; requests.Length > i; i++)
        {
            if (null != requests[i].asset) Resources.UnloadAsset(requests[i].asset);
        }
        requests = null;
    }

    // 다 불러왔으면 재질에 연결합니다.
    private bool TryBind()
    {
        if (null == requests || null == material) return false;

        for (int i = 0; requests.Length > i; i++)
        {
            if (false == requests[i].isDone) return false;
        }
        for (int i = 0; requests.Length > i; i++)
        {
            if (null == requests[i].asset)
            {
                Debug.LogError("[UI_OptionPreview] 텍스처를 불러오지 못했습니다: " + ResourceRoot + AssetNames[i]);
                enabled = false;
                return false;
            }
        }

        for (int i = 0; TextureIds.Length > i; i++) material.SetTexture(TextureIds[i], (Texture2D)requests[i].asset);

        gradeTable = ((TextAsset)requests[GradeAssetIndex].asset).GetData<float>();
        material.SetFloat(GlowScaleId, gradeTable[0]);
        material.SetFloat(CrossGlowScaleId, gradeTable[1]);

        starLine = (Mesh)requests[StarLineIndex].asset;
        if (null != bloomMaterial)
        {
            for (int i = 0; StarTextureIds.Length > i; i++) bloomMaterial.SetTexture(StarTextureIds[i], (Texture2D)requests[StarTextureIndex + i].asset);
            bloomMaterial.SetFloat(StarHotId, gradeTable[2]);
            bloomMaterial.SetVector(StarCenterId, new Vector4(gradeTable[3], gradeTable[4], 0f, 0f));
        }

        lutTexture = CreateLut();
        starLutTexture = CreateLut();
        material.SetTexture(LutId, lutTexture);
        material.SetTexture(StarLutId, starLutTexture);
        lutSaturation = -1f;    // 새 표는 다음 Step에서 채운다

        isReady = true;
        needsSnap = true;
        return true;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        requests = null;
        holderCount = 0;
        cachedOnLoaded = null;
    }

    //유니티 이벤트 함수
    private void Update()
    {
        if (true == isFrozen) return;

        float _dt = Mathf.Min(Time.unscaledDeltaTime, MaxStep);
        if (false == isReady)
        {
            if (false == TryBind()) return;

            // 창이 이미 보였어야 하는 때에 다 불러왔으면 갑자기 나타나지 않게 옅게 시작한다.
            lateFadeTime = (0f < appearAlpha) ? 0f : LateFadeSeconds;
            Step(0f);
            screen.enabled = true;
            ApplyAlpha();
            return;
        }

        if (LateFadeSeconds > lateFadeTime)
        {
            lateFadeTime += _dt;
            ApplyAlpha();
        }
        Step(_dt);
    }

    private void OnDestroy()
    {
        Release();
        if (null != material)
        {
            Destroy(material);
            material = null;
        }
        if (null != bloomMaterial)
        {
            Destroy(bloomMaterial);
            bloomMaterial = null;
        }
        if (null != commands)
        {
            commands.Release();
            commands = null;
        }
        settings = null;
    }
}
