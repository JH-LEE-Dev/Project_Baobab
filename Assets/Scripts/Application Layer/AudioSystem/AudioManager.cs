using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

public class AudioManager : MonoBehaviour
{
    public static AudioManager Instance { get; private set; }

    [Header("Database")]
    [SerializeField] private AudioDatabase database;

    [Header("Pool Settings")]
    // 시작 시 미리 만들어 두는 소스 수. 드론·부메랑·과열까지 갖춘 후반 캐릭터는 점화음(3.5초)·드론 타격음(1.6초)·
    // 사망음처럼 긴 소리가 상한만큼 상주해 동시 재생이 55~60개까지 올라간다. 50이면 풀이 상시 포화돼 새 소리가
    // 매번 다른 소리를 끊었다.
    [SerializeField] private int poolSize = 96;
    // 빈 슬롯이 없으면 이 수까지 소스를 즉석에서 더 만든다. 풀이 모자라 소리를 끊거나 버리는 일은 이 상한에 닿은
    // 뒤에만 생기고, 그때는 PlayInternal 경고와 디버그 오버레이에 드러난다. 쉬는 AudioSource는 비용이 거의 없으므로
    // 넉넉히 잡는다. 프로젝트 설정의 Max Real Voices는 이 값 + BGM 2개보다 커야 가상화(무음 처리)가 생기지 않는다.
    [SerializeField] private int maxPoolSize = 192;

    [Header("3D Sound Distance Settings")]
    // 해상도 설정(16:9/16:10 등)에 따라 PixelPerfectCamera의 orthographicSize가 실제로 달라지므로,
    // 고정값 대신 재생 시점마다 Camera.main의 현재 값을 읽어 매번 다시 계산한다 (EnsureDistanceRolloffUpToDate 참고).
    // 화면 대각선(가장 먼 화면 안 지점) 기준으로 이 배율만큼 여유를 둔 지점부터 완전 무음 처리한다.
    [SerializeField] private float farDistanceBuffer = 1.05f;
    // 3D 소스의 스테레오 스프레드(0~360도). 0이면 화면 가장자리 소리가 한쪽 채널로 완전히 쏠린다.
    // 좌우 위치감은 남기되 쏠림을 줄이기 위한 값으로, 재생 시점마다 적용해 플레이 중 인스펙터에서 바로 튜닝할 수 있다.
    [SerializeField, Range(0f, 360f)] private float spatialSpread = 90f;
    // Camera.main을 찾을 수 없을 때만 쓰이는 대비용 기본값 (16:9, orthographicSize 5.625 기준).
    private const float FallbackOrthographicSize = 5.625f;
    private const float FallbackAspect = 16f / 9f;

    private float cachedNearDistance = -1f;
    private float cachedFarDistance = -1f;

    [Header("BGM Settings")]
    [SerializeField] private float bgmFadeDuration = 1f;

    [Header("Duck Settings")]
    [SerializeField] private AudioMixer mixer;
    [SerializeField] private AudioDuckSettings duckSettings;
    // Main.mixer의 Exposed Parameter 이름. Duckable 그룹(BGM+Gameplay)의 Lowpass Cutoff와,
    // Gameplay 그룹(SFX+Ambience)의 볼륨이다. UI 그룹은 둘 다의 바깥(Master 직속)에 있어서
    // 팝업 조작음은 먹먹해지지도, 일시정지에 꺼지지도 않는다.
    private const string DuckCutoffParam = "DuckCutoffFreq";
    // 피로도 긴박감 연출용 Cutoff. BGM(Lowpass가 BGM 그룹에 직접 걸림)과 Gameplay(SFX+Ambience,
    // Lowpass가 Gameplay 그룹에 직접 걸림)를 따로 걸었다 - 실측해보니 BGM은 에너지가 500~1000Hz
    // 아래에 몰려있는 반면 동전 줍기 같은 일부 SFX는 20kHz 근처까지 써서, 같은 커브를 공유하면
    // 한쪽에 맞추면 다른 쪽이 어색해진다. 두 Lowpass 모두 DuckCutoffFreq보다 하위(BGM/Gameplay
    // 그룹) 단에 있어서, 팝업 덕킹(DuckCutoffFreq)과는 직렬로 자연히 합쳐진다 - 더 낮은 Cutoff가
    // 항상 이긴다. 그래서 코드에서 따로 Min()으로 합칠 필요가 없다.
    private const string BgmTensionCutoffParam = "BgmTensionCutoffFreq";
    private const string GameplayTensionCutoffParam = "GameplayTensionCutoffFreq";
    private const string GameplayVolumeParam = "GameplayVolume";
    // 옵션 볼륨 슬라이더용. 효과음 슬라이더는 Gameplay가 아니라 그 아래의 SFX/Ambience에 건다 -
    // Gameplay는 일시정지 음소거가 쓰고 있어서, 같은 파라미터를 공유하면 일시정지가 풀릴 때
    // 유저가 맞춰둔 볼륨을 덮어써 버린다. 중첩 그룹이라 두 값은 자연스럽게 곱해진다.
    private const string MasterVolumeParam = "MasterVolume";
    private const string BgmVolumeParam = "BgmVolume";
    private const string SfxVolumeParam = "SfxVolume";
    private const string AmbienceVolumeParam = "AmbienceVolume";
    private const string UiVolumeParam = "UiVolume";
    private const string UIMixerGroupName = "UI";
    private AudioMixerGroup uiMixerGroup;

#if UNITY_EDITOR
    // ` 키로 소리를 내는 테스트 기능이라 빌드에서는 코드째 뺀다.
    [Header("Debug Settings (빌드에는 포함되지 않음)")]
    [SerializeField] private bool enableDebugSound = false;
    [SerializeField] private SoundID debugSoundId;
#endif

    private Queue<AudioEvent> eventQueue = new Queue<AudioEvent>(100);
    private List<AudioSource> sourcePool = new List<AudioSource>();
    private float[] sourceStartTime;
    // 슬롯이 재생 중인 사운드의 DB 기준 볼륨(defaultVolume × 큐 랜덤 보정). SetTrackedVolume이
    // Play(volume)과 동일하게 "0~1 배율"을 받도록 하기 위한 기준값이다.
    private float[] sourceBaseVolume;
    // 위 기준값에 호출부가 지정한 배율까지 곱한 "의도한 볼륨". 실제 src.volume은 여기에
    // 연출용 전역 계수(production3DVolumeFactor)를 한 번 더 곱해서 정해진다(ApplySourceVolume 참고).
    private float[] sourceTargetVolume;
    private int[] sourcePlayId;
    // 슬롯별 페이드 세대. 페이드아웃/파워다운/볼륨 램프 코루틴은 시작할 때 세대를 올리고 매 프레임 자기 세대인지
    // 확인한다. 나중에 시작된 페이드나 CancelTrackedFadeOut이 세대를 올리면 앞서 돌던 코루틴은 조용히 끝나므로,
    // 꺼지는 중인 루프를 되살려도(화상 중 재점화) 이전 페이드아웃이 끝에서 소스를 멈추는 일이 없다.
    private int[] sourceFadeGen;
    // 슬롯이 페이드아웃/파워다운으로 꺼지는 중인지. 루프 상한(maxConcurrentVoices) 집계에서 제외하기 위한 값으로,
    // 사그라드는 루프 4개가 상한을 차지해 그 0.35초 안에 불붙은 나무가 루프를 영영 못 받는 일을 막는다.
    private bool[] sourceFadingOut;
    // 슬롯이 지금 재생 중인 사운드의 ID. 같은 SoundID가 동시에 몇 개나 겹쳐 재생 중인지 세어
    // 폴리포니 제한/감쇠(maxConcurrentVoices, polyphonyAttenuationStrength)를 적용하는 데 쓴다.
    private SoundID[] sourceSoundID;
    // 재생 시작 시점에 계산된 폴리포니 감쇠 계수(0~1, 미적용 시 1). SetTrackedVolume이 볼륨을
    // 다시 계산할 때 이 계수를 빼먹으면 감쇠가 통째로 풀려 소리가 원래 크기로 튄다.
    private float[] sourcePolyphonyAttenuation;
    // 슬롯이 playAllClips 큐의 덧붙인 레이어(첫 클립 외 나머지)인지. 한 번의 재생에 딸린 소리라 같은 SoundID의
    // 상한·감쇠 집계(CountActiveVoices)에서 뺀다 - 세면 포자 대폭발 한 번이 상한 3을 혼자 채워 버린다.
    private bool[] sourceIsCueLayer;
    // 직전 TryPlayOnAvailableSource가 계산한 폴리포니 감쇠 계수(같은 클립 보정 전). PlayAllCueClips 전용.
    private float lastPlayPolyphonyAttenuation = 1f;
    // ─── 함께 시작한 같은 클립 보정 ───
    // 같은 순간에 Play()된 같은 클립은 같은 오디오 버퍼에서 샘플 단위로 맞춰 시작하므로 파형(특히 타격 순간)이 그대로
    // 더해진다(n개면 n배). 1/sqrt 감쇠는 시작 시각이 제각각인 소리를 전제로 한 것이라, 범위 공격으로 한 번에 여러 그루를
    // 때리면 같은 타격음 6개가 실제로는 4.6배(+13dB)로 쌓였다(공식이 예상한 합은 1.9배).
    // 그래서 누가 재생했든 모든 원샷에서, 함께 시작한 같은 클립끼리 들리는 진폭 합이 sqrt(Σ진폭²)가 되도록 나중 소리를
    // 줄인다(서로 다른 순간에 시작한 소리처럼 들리는 크기). SoundID가 달라도 클립이 같으면 똑같이 더해지므로 클립으로 묶는다.
    // 음높이가 다르면 시작 직후부터 파형이 어긋나 원래 제곱합 정도로만 커지므로 묶지 않는다(CoherentPitchTolerance).
    // 루프는 시작 순간의 보정이 끝까지 남으므로 줄이지 않고, 대신 재생 위치를 흩어 파형이 아예 겹치지 않게 한다.
    // 슬롯이 재생을 시작한 프레임/오디오 시각(AudioSettings.dspTime). 같은 프레임에 Play()된 소리는 같은 오디오
    // 업데이트에서 함께 시작하고, 프레임이 오디오 버퍼보다 짧은 고FPS에서는 연달은 프레임의 소리도 같은 버퍼에서
    // 시작하므로 둘 중 하나가 같으면 "함께 시작했다"고 본다.
    private int[] sourceStartFrame;
    private double[] sourceStartDsp;
    // 원샷의 "보정 전" 들리는 진폭(볼륨 × 겹침 감쇠 × 거리 감쇠). 루프는 0.
    private float[] sourceCoherentAmplitude;
    // 오디오 시각이 같더라도 이 시간(초)보다 먼저 시작한 소리는 함께 시작한 것으로 보지 않는다. 출력 장치가 끊겨
    // DSP 시계가 멈추면 그 뒤 재생한 소리의 dspTime이 전부 같아져, 시간차를 두고 난 소리까지 한꺼번에 줄이기 때문이다.
    // 오디오 버퍼 하나(512샘플, 약 11ms)보다 충분히 길다.
    private const float CoherentStartMaxAge = 0.1f;
    // 이 비율 안의 음높이 차이만 "같은 파형"으로 본다. 타격음은 나무 체력에 따라 음높이가 1.0~1.6으로 달라지고 cue는
    // ±5% 무작위로 흔드는데, 그런 소리까지 묶으면 겹침 감쇠에 더해 한 번 더 깎여 지나치게 작아진다. 1% 차이면 타격음
    // 첫 순간(수 ms) 동안은 파형이 거의 맞아 함께 튀므로 묶는다.
    private const float CoherentPitchTolerance = 0.01f;
    // 함께 시작한 같은 클립 루프는 먼저 시작한 루프 수 × Step(초)에 Jitter(초)만큼 흔든 위치에서 시작한다. 몇 ms 차이로만
    // 어긋나면 빗살 필터처럼 울리므로 루프끼리 Step 넘게 떨어뜨리되, 파형만 어긋나면 되므로 짧게 둔다 - 클립 전체에서
    // 고르면 압축 클립(Fire_Loop, 약 70초)이 멀리 건너뛰느라 디코딩 비용이 든다.
    private const float LoopDecorrelateStep = 0.12f;
    private const float LoopDecorrelateJitter = 0.04f;
    private int playIdCounter;
    private Dictionary<AudioCueData, int> cueLastIndexCache = new Dictionary<AudioCueData, int>();

    // 같은 SoundID의 동시 재생 상한(maxConcurrentVoices)에 걸렸을 때, 이어받을 "가장 오래된" 슬롯이 이 시간(초)
    // 안에 시작된 것이면 새 재생을 아예 버린다. 과열 충격파는 한 프레임에 같은 타격음/사망음을 수십 번 요청하는데,
    // 상한만으로는 방금 시작한 소리를 Stop()하고 다시 시작하는 일이 연쇄로 일어나 타격음이 끊겨 들렸다(씹힘).
    // 거의 같은 순간에 시작된 같은 소리가 하나 더 겹쳐 봐야 들리는 차이는 없으므로 버리는 쪽이 낫다.
    // 시작 시각(sourceStartTime)은 unscaledTime이라 일시정지(timeScale 0) 중에도 판정이 멈추지 않는다.
    private const float PolyphonyStealMinAge = 0.05f;

    // 원샷이 상한에 걸렸을 때 빈 슬롯이 있으면, 새 소리는 빈 슬롯에서 바로 시작하고 가장 오래된 같은 소리는 이 시간(초)
    // 동안 페이드아웃시킨다. 예전엔 같은 슬롯에서 Stop 후 Play해 앞 소리가 뚝 끊기며 클릭이 났고, 드론 타격음처럼
    // 1.6초짜리 소리가 초당 여러 발 겹치는 경우 그 끊김이 "씹힘"으로 들렸다. 빈 슬롯이 없을 때만 예전처럼 즉시 빼앗는다.
    private const float PolyphonyStealFadeDuration = 0.06f;

    // Camera.main 조회와 리스너 위치는 프레임당 한 번만 갱신한다. 폭주 프레임엔 재생 요청이 100회를 넘기도 해서
    // (과열 충격파 한 번에 수십 그루), 요청마다 다시 읽으면 비용이 쌓인다.
    private int listenerCacheFrame = -1;
    private Camera cachedListenerCamera;
    private Vector3 cachedListenerPosition;

    // 디버그 통계. "풀이 모자라는 것 같다" 같은 제보를 검증할 수 있도록 세어 두고, 에디터/개발 빌드에서
    // showDebugOverlay가 켜져 있으면 화면에 표시한다(OnGUI). 카운트 자체는 정수 증가뿐이라 항상 센다.
    private int statRequestsThisFrame;
    private int statRequestsLastFrame;
    private int statPeakRequests;
    private int statDroppedTotal;
    private int statStolenTotal;
    private int statFailedTotal;
    private float statPeakWindowEnd;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
    [Header("Debug")]
    [Tooltip("재생 중 슬롯 수, 프레임당 재생 요청, 드롭/강탈/실패 횟수를 화면 좌상단에 표시한다. 에디터/개발 빌드 전용.")]
    [SerializeField] private bool showDebugOverlay = false;
#endif

    private float production3DVolumeFactor = 1f;
    private Coroutine productionVolumeCoroutine;

    private int duckRequestCount;
    private bool gameplayMuted;
    private bool audioPreviewMode;
    private Coroutine duckCoroutine;
    private Coroutine pauseMuteCoroutine;
    private bool mixerSetupWarned;
    private bool volumeParamsChecked;
    private bool volumeParamsReady;
    private bool tensionParamsChecked;
    private bool tensionParamsReady;
    // 팝업 덕킹이 걸린 동안 피로도 Cutoff를 얼마나 열어둘지(0 = 피로도 그대로, 1 = 완전히 열림).
    // 덕킹과 피로도 Lowpass는 직렬이라 그냥 두면 겹쳐서 과하게 먹먹해지므로, UI가 떠 있는 동안에는
    // 피로도 쪽을 열어 UI 덕킹만 남긴다. 즉시 전환하면 밝아졌다 어두워지는 티가 나서 서서히 넘긴다.
    private float fatigueSuppression;
    // 지금 향하고 있는 목표값. 같은 목표로 다시 요청이 와도 코루틴을 재시작하지 않기 위한 것으로,
    // NaN은 "아직 한 번도 설정한 적 없음"을 뜻해 최초 1회는 반드시 반영되게 한다.
    private float cutoffTarget = float.NaN;
    private float gameplayVolumeTarget = float.NaN;

    // BGM은 소스 두 개를 번갈아 쓴다. 하나뿐이면 전환할 때 페이드아웃 → 무음 → 페이드인이 되어 스테이지 전환마다
    // 음악이 끊기지만, 둘이면 나가는 곡과 들어오는 곡을 동시에 페이드해 이어진다. 지금 곡은 activeBgmIndex가 가리킨다.
    private readonly AudioSource[] bgmSources = new AudioSource[2];
    private int activeBgmIndex;
    private Coroutine bgmFadeCoroutine;
    // 지금 도는 bgmFadeCoroutine이 FadeOutBGM(정지로 가는 페이드)인지. 같은 곡을 다시 요청받았을 때 크로스페이드
    // 진행 중이면 그대로 두고, 페이드아웃 중이면 끊지 않고 되살려야 해서 둘을 구분한다.
    private bool bgmFadingOut;

    // 2D 게임이므로 카메라(리스너)의 Z축 거리가 3D 사운드 감쇠/패닝에 영향을 주면 안 된다.
    // 발음원의 Z를 카메라의 고정 Z값으로 맞춰서 거리 계산이 X/Y(화면상 좌우/상하)만으로 이뤄지게 한다.
    private const float ListenerZ = -8.34f;

    private Vector3 FlattenToListenerZ(Vector3 worldPosition)
    {
        return new Vector3(worldPosition.x, worldPosition.y, ListenerZ);
    }

    private void Awake()
    {
        if (Instance == null)
            Instance = this;
        else
        {
            Destroy(gameObject);
            return;
        }

        if (transform.parent != null)
            DontDestroyOnLoad(transform.parent.gameObject);
        else
            DontDestroyOnLoad(gameObject);

        CreatePool();
        CreateBGMSources();
        ResetMixerToDefaults();
        CacheUIMixerGroup();

        AudioSettings.OnAudioConfigurationChanged -= HandleAudioConfigurationChanged;
        AudioSettings.OnAudioConfigurationChanged += HandleAudioConfigurationChanged;
    }

    // // 오디오 출력 장치 변경
    // 헤드셋을 꽂거나 빼거나 윈도우 기본 출력 장치가 바뀌면 엔진이 오디오를 다시 초기화하며 재생 중이던 소스를 모두
    // 멈춘다. BGM은 다음 PlayBGM(씬 전환)까지, 루프 효과음은 발음체가 끌 때까지 무음으로 남았다(핸들은 그대로라
    // 발음체는 아직 재생 중인 줄 안다). 프레임 끝(LateUpdate)에 재생 중이던 BGM · 루프 소스와 재생 위치를 기억했다가
    // 그 자리에서 다시 튼다(루프는 같은 클립끼리 위치를 흩어 두었으므로 0부터 틀면 겹쳐 커진다). 원샷은 짧아 되살리지 않는다.
    // 명시적으로 끈 소스(StopTracked · StopAll3DSounds · StopBGM)는 기록에서 바로 뺀다 - 같은 프레임에 장치 변경이
    // 겹쳐도 되살아나지 않게.
    private readonly bool[] bgmPlayingLastFrame = new bool[2];
    private readonly int[] bgmTimeSamplesLastFrame = new int[2];
    private bool[] sourceIsLoop;
    private bool[] loopPlayingLastFrame;
    private int[] loopTimeSamplesLastFrame;
    private volatile bool bAudioConfigurationChanged;

    // 엔진이 부르는 스레드를 가정하지 않고 표시만 해 두고, 다음 Update에서 처리한다.
    private void HandleAudioConfigurationChanged(bool _deviceWasChanged)
    {
        bAudioConfigurationChanged = true;
    }

    private void RestartSourcesStoppedByAudioReset()
    {
        int restarted = 0;

        for (int i = 0; i < bgmSources.Length; i++)
        {
            AudioSource src = bgmSources[i];
            if (false == bgmPlayingLastFrame[i] || null == src || src.isPlaying || null == src.clip) continue;

            RestartAt(src, bgmTimeSamplesLastFrame[i]);
            restarted++;
        }

        int count = sourcePool.Count;
        for (int i = 0; i < count; i++)
        {
            if (false == loopPlayingLastFrame[i]) continue;

            AudioSource src = sourcePool[i];
            if (null == src || src.isPlaying || false == src.loop || null == src.clip) continue;

            RestartAt(src, loopTimeSamplesLastFrame[i]);
            restarted++;
        }

        Debug.Log($"[AudioManager] Audio configuration changed; restarted {restarted} BGM/loop source(s).");
    }

    private static void RestartAt(AudioSource _src, int _timeSamples)
    {
        _src.Play();
        int samples = _src.clip.samples;
        if (samples > 0) _src.timeSamples = Mathf.Clamp(_timeSamples, 0, samples - 1);
    }

    // 다음 프레임에 장치 변경이 오면 되살릴 대상. BGM 두 개와 루프로 재생한 슬롯만 본다.
    // 이 프레임의 Update · 코루틴 · 재생 큐가 끄고 켠 결과까지 반영되도록 LateUpdate 끝에서 부른다.
    private void RecordPlayingSourcesForAudioReset()
    {
        for (int i = 0; i < bgmSources.Length; i++)
        {
            AudioSource src = bgmSources[i];
            bool bPlaying = null != src && src.isPlaying && null != src.clip;
            bgmPlayingLastFrame[i] = bPlaying;
            if (bPlaying) bgmTimeSamplesLastFrame[i] = src.timeSamples;
        }

        int count = sourcePool.Count;
        for (int i = 0; i < count; i++)
        {
            AudioSource src = sourcePool[i];
            bool bPlaying = sourceIsLoop[i] && null != src && src.isPlaying;
            loopPlayingLastFrame[i] = bPlaying;
            if (bPlaying) loopTimeSamplesLastFrame[i] = src.timeSamples;
        }
    }

    // bypassDucking으로 재생되는 소리를 보낼 그룹. UI 그룹은 Duckable/Gameplay 바깥(Master 직속)이라
    // 덕킹도 일시정지 음소거도 받지 않는다. 인스펙터에 따로 물리지 않아도 되도록 이미 연결된
    // mixer에서 이름으로 찾아 캐싱한다.
    private void CacheUIMixerGroup()
    {
        if (mixer == null) return;

        AudioMixerGroup[] found = mixer.FindMatchingGroups(UIMixerGroupName);
        for (int i = 0; i < found.Length; i++)
        {
            if (found[i] != null && found[i].name == UIMixerGroupName)
            {
                uiMixerGroup = found[i];
                return;
            }
        }

        Debug.LogWarning($"[AudioManager] AudioMixer에서 '{UIMixerGroupName}' 그룹을 찾지 못했다. " +
                         "bypassDucking 재생이 원래 그룹으로 나가 덕킹을 그대로 받는다.");
    }

    // AudioMixer의 SetFloat 오버라이드는 에디터에서 플레이 세션을 넘어 남아있을 수 있어서, 이전
    // 실행이 덕킹/음소거 상태로 끝나면 다음 실행이 먹먹하거나 조용한 채로 시작된다. 시작 시점에
    // 항상 기준값으로 맞춰 그런 상태가 새어나오지 않게 한다.
    private void ResetMixerToDefaults()
    {
        duckRequestCount = 0;
        gameplayMuted = false;
        audioPreviewMode = false;
        cutoffTarget = float.NaN;
        gameplayVolumeTarget = float.NaN;
        fatigueSuppression = 0f;

        if (mixer == null || duckSettings == null) return;

        mixer.SetFloat(DuckCutoffParam, duckSettings.openCutoffHz);
        mixer.SetFloat(BgmTensionCutoffParam, duckSettings.openCutoffHz);
        mixer.SetFloat(GameplayTensionCutoffParam, duckSettings.openCutoffHz);
        mixer.SetFloat(GameplayVolumeParam, duckSettings.normalVolumeDb);
    }

    private void Start()
    {
        if (Instance != this) return;

        // 저장된 볼륨 설정을 부팅 시 한 번 반영한다. SettingsManager의 적용 이벤트는 옵션 창을
        // 닫을 때만 발행되므로, 이게 없으면 게임을 껐다 켰을 때 저장된 볼륨이 무시된다.
        SettingsManager settings = SettingsManager.Instance;
        settings.OnAudioSettingsAppliedEvent -= ApplyVolumeSettings;
        settings.OnAudioSettingsAppliedEvent += ApplyVolumeSettings;
        ApplyVolumeSettings(settings.Current);
    }

    private void OnDestroy()
    {
        if (Instance != this) return;

        AudioSettings.OnAudioConfigurationChanged -= HandleAudioConfigurationChanged;

        // 종료 중에 Instance 게터를 쓰면 싱글턴이 되살아나므로 HasInstance로 확인한다.
        if (SettingsManager.HasInstance)
            SettingsManager.Instance.OnAudioSettingsAppliedEvent -= ApplyVolumeSettings;
    }

    /// <summary>
    /// 옵션의 볼륨 슬라이더 값(0~100)을 믹서 그룹 볼륨에 반영한다.
    /// </summary>
    public void ApplyVolumeSettings(SettingsData data)
    {
        if (false == AreVolumeParamsReady()) return;

        mixer.SetFloat(MasterVolumeParam, SliderToDecibel(data.masterVolume, duckSettings.masterZeroDbValue));

        float bgmDb = SliderToDecibel(data.bgmVolume, duckSettings.mixZeroDbValue);
        mixer.SetFloat(BgmVolumeParam, bgmDb);

        // 효과음 슬라이더는 SFX·환경음뿐 아니라 UI 조작음까지 함께 담당한다. UI 그룹을 빼두면
        // 유저가 효과음을 0으로 내려도 메뉴 클릭음·호버음이 원래 크기로 계속 울려서 고장으로 보인다.
        float sfxDb = SliderToDecibel(data.sfxVolume, duckSettings.mixZeroDbValue);
        mixer.SetFloat(SfxVolumeParam, sfxDb);
        mixer.SetFloat(AmbienceVolumeParam, sfxDb);
        mixer.SetFloat(UiVolumeParam, sfxDb);
    }

    // 볼륨 반영은 슬라이더를 드래그하는 동안 매 프레임 호출된다. 믹서에 파라미터가 없으면 SetFloat이
    // 호출마다 경고를 찍어 콘솔이 초당 수백 줄로 도배되므로, 준비 여부는 최초 1회만 확인해 캐싱한다.
    // (GetFloat 자체도 파라미터가 없으면 경고를 남기기 때문에 매번 확인해서는 안 된다)
    private bool AreVolumeParamsReady()
    {
        if (volumeParamsChecked) return volumeParamsReady;

        volumeParamsChecked = true;
        volumeParamsReady = mixer != null && duckSettings != null && mixer.GetFloat(MasterVolumeParam, out _);

        if (false == volumeParamsReady)
            WarnMixerSetupOnce("볼륨 Exposed Parameter(MasterVolume 등)를 찾을 수 없다. 옵션의 볼륨 슬라이더가 동작하지 않는다.");

        return volumeParamsReady;
    }

    // 슬라이더는 0~100 선형이지만 믹서 볼륨은 dB(로그) 단위다. 비율을 그대로 dB에 대입하면
    // 절반으로 내려도 거의 안 줄어들다가 끝에서 갑자기 사라지는, 고장난 것 같은 조작감이 된다.
    // zeroDbValue는 "원본 그대로(0dB)에 해당하는 슬라이더 값"이다 - 마스터는 100, BGM/효과음은
    // 50이라서, 기본값 상태가 지금 들리는 소리와 정확히 같아지고 위로 더 키울 여지가 남는다.
    // 볼륨 "배율"(0~1)을 dB로 바꾼다. 진폭이 절반이면 20*log10(0.5) = 약 -6.02dB이므로,
    // 설정에 0.5를 넣으면 실제로 소리 크기가 정확히 절반이 된다.
    private float ScaleToDecibel(float scale)
    {
        if (scale <= 0.0001f)
            return duckSettings.minVolumeDb;

        return Mathf.Clamp(Mathf.Log10(scale) * 20f, duckSettings.minVolumeDb, duckSettings.maxVolumeDb);
    }

    private float SliderToDecibel(float sliderValue, float zeroDbValue)
    {
        if (sliderValue <= SettingsData.SLIDER_MIN + 0.01f || zeroDbValue <= 0f)
            return duckSettings.minVolumeDb;

        float db = Mathf.Log10(sliderValue / zeroDbValue) * 20f;
        return Mathf.Clamp(db, duckSettings.minVolumeDb, duckSettings.maxVolumeDb);
    }

    // Bootstrap 오브젝트가 MainMenuScene에 들어 있어서, 메인 메뉴로 돌아올 때마다 그 하위의
    // AudioManager까지 통째로 중복 생성된다. 중복 인스턴스는 Awake()에서 Instance 검사에 걸려
    // CreatePool()을 거치지 않고 빠져나가므로 sourceStartTime/sourceBaseVolume 등 내부 배열이
    // 전부 null인 상태다. 그런데도 여기서 sceneLoaded에 등록해 버리면(파괴는 프레임 끝이라
    // OnEnable은 그대로 실행된다) 준비되지 않은 인스턴스의 OnSceneLoaded가 함께 호출된다.
    // 지금은 eventQueue/sourcePool이 필드 초기화라 빈 컬렉션이어서 우연히 넘어가지만,
    // OnSceneLoaded가 배열을 건드리는 순간 메인 메뉴로 돌아올 때마다 NRE가 난다.
    // sceneLoaded 핸들러에서 터진 예외는 뒤에 등록된 BootStrap.OnSceneLoaded까지 막을 수 있어
    // 그대로 "메인 메뉴가 뜨지 않는" 증상이 되므로, 실제 인스턴스만 등록하도록 막는다.
    private void OnEnable()
    {
        if (Instance != this) return;

        UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDisable()
    {
        // 오브젝트가 꺼지면 유니티가 이 컴포넌트의 코루틴을 모두 멈춘다(원래 동기화 코루틴도 이때 사라졌다).
        if (false == gameObject.activeInHierarchy)
        {
            volumeSyncDriver = null;
            pendingVolumeSyncCount = 0;
        }

        if (Instance != this) return;

        UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    private void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
    {
        StopAll3DSounds();
        SetProduction3DVolumeFactor(0f);

        // 씬 전환으로 대상 UI가 Hide()를 거치지 않고 그대로 파괴될 수 있으므로(예: ESC 메뉴를 띄운 채
        // 메인 메뉴로 나가기), 씬이 새로 뜰 때마다 덕킹/음소거를 강제로 원복해 다음 씬에서 계속
        // 먹먹하거나 조용한 상태로 남지 않게 한다.
        if (duckCoroutine != null)
        {
            StopCoroutine(duckCoroutine);
            duckCoroutine = null;
        }

        if (pauseMuteCoroutine != null)
        {
            StopCoroutine(pauseMuteCoroutine);
            pauseMuteCoroutine = null;
        }

        ResetMixerToDefaults();
    }

    /// <summary>
    /// 씬 전환 시 또는 필요 시 현재 재생 중인 모든 3D 사운드를 즉시 정지하고 대기 큐를 비운다.
    /// </summary>
    public void StopAll3DSounds()
    {
        eventQueue.Clear();
        int count = sourcePool.Count;
        for (int i = 0; i < count; i++)
        {
            AudioSource src = sourcePool[i];
            if (src != null && src.spatialBlend > 0f)
            {
                src.Stop();
                loopPlayingLastFrame[i] = false;

                // 여기서 끊은 소리를 가리키던 기존 핸들은 전부 무효화한다. playId를 그대로 두면
                // IsHandleValid()가 계속 true를 반환해서, 루프 사운드를 유지해야 하는 발음체가
                // "핸들이 살아있으니 아직 재생 중"이라고 오판하고 영영 다시 재생하지 않게 된다.
                // (playIdCounter는 단조 증가라 예전 핸들과 값이 겹치지 않는다.)
                playIdCounter++;
                sourcePlayId[i] = playIdCounter;
            }
        }
    }

    /// <summary>
    /// 카메라 연출 등 전역 연출용 3D 볼륨 계수를 즉시 설정한다 (0f~1f).
    /// </summary>
    public void SetProduction3DVolumeFactor(float factor)
    {
        if (productionVolumeCoroutine != null)
        {
            StopCoroutine(productionVolumeCoroutine);
            productionVolumeCoroutine = null;
        }

        production3DVolumeFactor = Mathf.Clamp01(factor);
        ApplyProductionVolumeToActiveSources();
    }

    /// <summary>
    /// 카메라 연출 등 전역 연출용 3D 볼륨 계수를 지정한 시간에 걸쳐 서서히 페이드한다.
    /// </summary>
    public void RampProduction3DVolume(float targetFactor, float duration)
    {
        if (productionVolumeCoroutine != null)
        {
            StopCoroutine(productionVolumeCoroutine);
            productionVolumeCoroutine = null;
        }

        productionVolumeCoroutine = StartCoroutine(RampProductionVolumeRoutine(targetFactor, duration));
    }

    private System.Collections.IEnumerator RampProductionVolumeRoutine(float targetFactor, float duration)
    {
        float startFactor = production3DVolumeFactor;
        float timer = 0f;

        while (timer < duration)
        {
            timer += Time.deltaTime;
            production3DVolumeFactor = Mathf.Lerp(startFactor, targetFactor, duration > 0f ? timer / duration : 1f);
            ApplyProductionVolumeToActiveSources();
            yield return null;
        }

        production3DVolumeFactor = targetFactor;
        ApplyProductionVolumeToActiveSources();
        productionVolumeCoroutine = null;
    }

    private void ApplyProductionVolumeToActiveSources()
    {
        int count = sourcePool.Count;
        for (int i = 0; i < count; i++)
        {
            AudioSource src = sourcePool[i];
            if (src != null && src.spatialBlend > 0f && src.isPlaying)
            {
                ApplySourceVolume(i);
            }
        }
    }

    /// <summary>
    /// ResultUI/TentUI/EscUI/WarningUI/Navigation UI 등 대상 UI가 열릴 때 호출한다. 참조 카운트 방식이라
    /// 여러 대상 UI가 동시에 떠 있어도 마지막 하나가 닫힐 때(ReleaseAudioDuck이 카운트를 0으로 되돌릴 때)만
    /// cutoff가 원복된다.
    /// </summary>
    public void RequestAudioDuck()
    {
        duckRequestCount++;
        RefreshMixerState();
    }

    public void ReleaseAudioDuck()
    {
        duckRequestCount = Mathf.Max(0, duckRequestCount - 1);
        RefreshMixerState();
    }

    /// <summary>
    /// 일시정지(ESC 표시) 중 게임플레이 사운드(SFX/Ambience 그룹)를 통째로 음소거해 BGM과 UI 조작음만
    /// 남긴다. 믹서 그룹 볼륨을 내리는 방식이라 이미 울리고 있던 원샷까지 한 번에 사라지고, 일시정지
    /// 도중 새로 재생되는 소리도 예외 없이 걸린다(AudioSource를 개별로 건드리면 재생 시작 경로가
    /// 빠져나가는 구멍이 생긴다). AudioSource 자체는 계속 돌아가므로 해제 시 루프가 끊기지 않는다.
    /// </summary>
    public void SetGameplayAudioMuted(bool muted)
    {
        gameplayMuted = muted;
        RefreshMixerState();
    }

    /// <summary>
    /// 옵션 창에서 볼륨을 조절하는 동안 덕킹(로우패스 먹먹함)만 일시적으로 해제해, BGM 슬라이더를
    /// 움직일 때 원래 음색으로 들리게 한다. 일시정지 음소거(gameplayMuted)는 여기서 풀지 않는다 -
    /// 이걸 같이 풀면 옵션 창이 떠 있는 내내 SFX/Ambience 그룹 전체가 음소거에서 풀려버려서, 예를
    /// 들어 옵션을 열기 직전까지 돌고 있던 루프 SFX(장비 가동음 등)가 그대로 다시 들리는 문제가
    /// 있었다. 효과음 슬라이더의 미리듣기 틱 사운드는 이 그룹을 타지 않고 UI 그룹으로 우회
    /// 재생하므로(PlayUI bypassDucking, UI_Option.PlaySfxVolumePreview 참고) 음소거와 무관하게 들린다.
    /// </summary>
    public void SetAudioPreviewMode(bool enabled)
    {
        audioPreviewMode = enabled;
        RefreshMixerState();
    }

    // 덕킹·일시정지 음소거·옵션 미리듣기는 서로 겹칠 수 있으므로, 각자 파라미터를 직접 쓰지 않고
    // 여기 한 곳에서 최종 상태를 계산해 반영한다. (예전에 볼륨을 여러 곳에서 각자 덮어써서
    // 서로를 지워버린 전례가 있어 ApplySourceVolume도 같은 방식으로 창구를 모아 두었다)
    // 팝업 덕킹이 실제로 걸려 있는 상태인지. RefreshMixerState와 피로도 Cutoff(SetFatigueRatio)가
    // 같은 판정을 써야 해서 한 곳에 모아둔다 - 옵션 미리듣기 중에는 덕킹이 풀리므로 그때는 피로도
    // Cutoff도 원래대로 돌아와야 한다.
    private bool IsDucked => false == audioPreviewMode && duckRequestCount > 0;

    private void RefreshMixerState()
    {
        if (duckSettings == null) return;

        bool ducked = IsDucked;
        // 일시정지 음소거는 옵션 미리듣기 모드와 무관하게 유지한다(위 SetAudioPreviewMode 주석 참고).
        bool muted = gameplayMuted;

        // 게임플레이 볼륨은 세 상태가 겹칠 수 있어 우선순위가 필요하다.
        // 일시정지 음소거 > 덕킹 감쇠 > 평소. (일시정지는 아예 안 들려야 하므로 덕킹보다 우선한다)
        float gameplayDb;
        if (muted)
            gameplayDb = duckSettings.pausedVolumeDb;
        else if (ducked)
            gameplayDb = ScaleToDecibel(duckSettings.duckedVolumeScale);
        else
            gameplayDb = duckSettings.normalVolumeDb;

        RampCutoff(ducked ? duckSettings.duckedCutoffHz : duckSettings.openCutoffHz);
        RampGameplayVolume(gameplayDb);
    }

    private void RampCutoff(float targetHz)
    {
        // 이미 같은 목표로 가고 있으면 코루틴을 다시 시작하지 않는다.
        if (Mathf.Approximately(cutoffTarget, targetHz)) return;
        if (false == IsMixerParamReady(DuckCutoffParam)) return;

        cutoffTarget = targetHz;

        if (duckCoroutine != null)
            StopCoroutine(duckCoroutine);

        duckCoroutine = StartCoroutine(RampMixerParamRoutine(
            DuckCutoffParam, targetHz, duckSettings.cutoffTransitionDuration, () => duckCoroutine = null));
    }

    /// <summary>
    /// 캐릭터 피로도(스태미나) 비율(0~1)에 따라 BGM과 SFX/Ambience에 각각 독립된 Low Pass Filter를 건다.
    /// tensionStartRatio 아래로 내려가면 tensionMaxRatio까지 Cutoff를 서서히 보간하고, 그 이하는 Max
    /// Cutoff로 고정한다. 던전에서 매 프레임 호출하는 것을 전제로 한다.
    ///
    /// BGM과 Gameplay(SFX+Ambience)는 서로 다른 Exposed Parameter(BgmTensionCutoffFreq /
    /// GameplayTensionCutoffFreq)를 쓴다 - 각각 BGM 그룹, Gameplay 그룹에 직접 걸린 별개의 Lowpass라
    /// 팝업 덕킹(DuckCutoffFreq, Duckable 그룹)과는 직렬로 자연히 합쳐진다(더 낮은 Cutoff가 항상
    /// 이긴다). 실측해보면 BGM은 에너지가 500~1000Hz 아래에 몰려있어 ease-out 커브(bgmTensionCurveExponent)로
    /// 안 들리는 고음역 구간을 빨리 통과시켜야 체감상 고르게 어두워지는 반면, SFX는 곡마다(동전은
    /// 20kHz 근처까지, 발소리는 수백Hz 이하까지) 대역이 제각각이라 하나의 곡선으로 맞출 수 없어서
    /// 왜곡 없는 로그 보간(sfxTensionCurveExponent 기본값 1)을 쓴다.
    /// </summary>
    public void SetFatigueRatio(float ratio)
    {
        if (false == AreTensionParamsReady()) return;

        ratio = Mathf.Clamp01(ratio);

        float t = 0f;
        if (ratio < duckSettings.tensionStartRatio)
        {
            float range = duckSettings.tensionStartRatio - duckSettings.tensionMaxRatio;
            t = range > 0f
                ? Mathf.Clamp01((duckSettings.tensionStartRatio - ratio) / range)
                : 1f;
        }

        // 팝업 UI가 떠 있는 동안에는 피로도 Cutoff를 완전히 열어 UI 덕킹만 남긴다. 두 Lowpass가
        // 직렬이라 그냥 두면 덕킹 위에 피로도가 겹쳐 의도보다 훨씬 먹먹해지기 때문이다. UI가 닫히면
        // 아래 MoveTowards가 되돌아가면서 피로도 상태로 자연히 복원된다(매 프레임 호출 전제).
        float suppressionStep = duckSettings.tensionSuppressionDuration > 0f
            ? Time.unscaledDeltaTime / duckSettings.tensionSuppressionDuration
            : 1f;
        fatigueSuppression = Mathf.MoveTowards(fatigueSuppression, IsDucked ? 1f : 0f, suppressionStep);

        float logOpen = Mathf.Log(Mathf.Max(1f, duckSettings.openCutoffHz));

        float bgmT = 1f - Mathf.Pow(1f - t, Mathf.Max(1f, duckSettings.bgmTensionCurveExponent));
        mixer.SetFloat(BgmTensionCutoffParam, BlendTensionHz(logOpen, duckSettings.bgmTensionMaxCutoffHz, bgmT));

        float sfxT = 1f - Mathf.Pow(1f - t, Mathf.Max(1f, duckSettings.sfxTensionCurveExponent));
        mixer.SetFloat(GameplayTensionCutoffParam, BlendTensionHz(logOpen, duckSettings.sfxTensionMaxCutoffHz, sfxT));
    }

    // 피로도 커브가 가리키는 Cutoff를 로그(옥타브) 스케일에서 구한 뒤, 덕킹 억제분(fatigueSuppression)
    // 만큼 다시 열린 쪽으로 되돌린다. 두 보간 모두 로그 스케일이라 억제 전환도 청감상 고르게 들린다.
    private float BlendTensionHz(float logOpen, float maxCutoffHz, float curveT)
    {
        float logCurve = Mathf.Lerp(logOpen, Mathf.Log(Mathf.Max(1f, maxCutoffHz)), curveT);
        return Mathf.Exp(Mathf.Lerp(logCurve, logOpen, fatigueSuppression));
    }

    // SetFatigueRatio는 캐릭터 Update에서 매 프레임 호출되므로, AreVolumeParamsReady와 같은 이유로
    // 준비 여부를 최초 1회만 확인해 캐싱한다 - 파라미터가 없을 때 GetFloat/SetFloat이 호출마다 경고를
    // 찍어 초당 수백 줄로 콘솔이 도배되기 때문이다. 덕킹 쪽 WarnMixerSetupOnce(1회 한정)를 쓰지 않고
    // 자체 경고를 남기는 이유는, 매 프레임 도는 이쪽이 그 1회를 먼저 소진해 정작 덕킹/볼륨 설정
    // 문제가 영영 보고되지 않는 것을 막기 위해서다.
    private bool AreTensionParamsReady()
    {
        if (tensionParamsChecked) return tensionParamsReady;

        tensionParamsChecked = true;
        tensionParamsReady = mixer != null && duckSettings != null
                             && mixer.GetFloat(BgmTensionCutoffParam, out _)
                             && mixer.GetFloat(GameplayTensionCutoffParam, out _);

        if (false == tensionParamsReady)
            Debug.LogWarning($"[AudioManager] 피로도 긴박감 Cutoff가 적용되지 않는다: AudioMixer에 " +
                             $"'{BgmTensionCutoffParam}' / '{GameplayTensionCutoffParam}' Exposed Parameter가 없거나 " +
                             "Mixer / Duck Settings 필드가 비어 있다.");

        return tensionParamsReady;
    }

    private void RampGameplayVolume(float targetDb)
    {
        if (Mathf.Approximately(gameplayVolumeTarget, targetDb)) return;
        if (false == IsMixerParamReady(GameplayVolumeParam)) return;

        gameplayVolumeTarget = targetDb;

        if (pauseMuteCoroutine != null)
            StopCoroutine(pauseMuteCoroutine);

        pauseMuteCoroutine = StartCoroutine(RampMixerParamRoutine(
            GameplayVolumeParam, targetDb, duckSettings.pauseFadeDuration, () => pauseMuteCoroutine = null));
    }

    // 이 기능은 AudioMixer 쪽 사전 설정(그룹 구성 + Exposed Parameter)에 의존하는데, 설정이 빠져 있으면
    // SetFloat이 아무 일도 하지 않고 조용히 넘어가 원인을 찾기 어렵다. 그래서 최초 1회만 경고를
    // 남긴다(매 UI 개폐마다 찍히면 로그가 도배된다).
    private bool IsMixerParamReady(string param)
    {
        if (mixer == null || duckSettings == null)
        {
            WarnMixerSetupOnce("AudioManager의 Mixer / Duck Settings 필드가 비어 있다.");
            return false;
        }

        if (false == mixer.GetFloat(param, out _))
        {
            WarnMixerSetupOnce($"AudioMixer에 '{param}' Exposed Parameter가 없다.");
            return false;
        }

        return true;
    }

    private void WarnMixerSetupOnce(string reason)
    {
        if (mixerSetupWarned) return;

        mixerSetupWarned = true;
        Debug.LogWarning($"[AudioManager] UI 덕킹/일시정지 음소거가 적용되지 않는다: {reason}");
    }

    // ESC(일시정지)가 대상 UI 중 하나라서 전환 시작과 거의 동시에 Time.timeScale이 0이 될 수 있다.
    // Time.deltaTime을 쓰면 그 순간 램프가 멈춰버리므로 반드시 unscaledDeltaTime으로 진행한다.
    private System.Collections.IEnumerator RampMixerParamRoutine(string param, float target, float duration, System.Action onComplete)
    {
        mixer.GetFloat(param, out float start);
        float timer = 0f;

        while (timer < duration)
        {
            timer += Time.unscaledDeltaTime;
            mixer.SetFloat(param, Mathf.Lerp(start, target, duration > 0f ? timer / duration : 1f));
            yield return null;
        }

        mixer.SetFloat(param, target);
        onComplete?.Invoke();
    }

    // src.volume에 쓰는 창구를 여기 하나로 모은다. 예전에는 재생 시작, 연출 계수 페이드, 파워다운
    // 페이드아웃이 각자 src.volume에 직접 써서 서로를 덮어썼다(특히 연출 계수 페이드가 매 프레임
    // 원래 볼륨으로 되돌려버려 파워다운 페이드아웃이 들리지 않았다).
    // 이제 각자는 sourceTargetVolume만 갱신하고, 실제 반영은 항상 이 함수를 거친다.
    private void ApplySourceVolume(int index)
    {
        if (sourceTargetVolume == null || index < 0 || index >= sourcePool.Count) return;

        AudioSource src = sourcePool[index];
        if (src == null) return;

        // 연출용 전역 계수는 3D 사운드에만 적용한다(UI/2D 사운드는 카메라 연출과 무관해야 한다).
        float factor = src.spatialBlend > 0f ? production3DVolumeFactor : 1f;
        src.volume = sourceTargetVolume[index] * factor;
    }

    private Camera GetListenerCamera(out Vector3 listenerPos)
    {
        if (listenerCacheFrame != Time.frameCount)
        {
            listenerCacheFrame = Time.frameCount;
            cachedListenerCamera = Camera.main;
            cachedListenerPosition = cachedListenerCamera != null ? cachedListenerCamera.transform.position : Vector3.zero;
        }

        listenerPos = cachedListenerPosition;
        return cachedListenerCamera;
    }

    private void CreatePool()
    {
        // 슬롯별 배열은 동적 확장 상한 크기로 한 번에 잡아 두고, 소스만 필요할 때 늘린다.
        maxPoolSize = Mathf.Max(maxPoolSize, poolSize);
        sourcePool.Capacity = maxPoolSize;
        sourceStartTime = new float[maxPoolSize];
        sourceBaseVolume = new float[maxPoolSize];
        sourceTargetVolume = new float[maxPoolSize];
        sourcePlayId = new int[maxPoolSize];
        sourceFadeGen = new int[maxPoolSize];
        sourceFadingOut = new bool[maxPoolSize];
        sourceSoundID = new SoundID[maxPoolSize];
        sourcePolyphonyAttenuation = new float[maxPoolSize];
        sourceIsCueLayer = new bool[maxPoolSize];
        sourceStartFrame = new int[maxPoolSize];
        sourceStartDsp = new double[maxPoolSize];
        sourceCoherentAmplitude = new float[maxPoolSize];
        sourceIsLoop = new bool[maxPoolSize];
        loopPlayingLastFrame = new bool[maxPoolSize];
        loopTimeSamplesLastFrame = new int[maxPoolSize];
        for (int i = 0; i < maxPoolSize; i++)
        {
            sourceStartFrame[i] = -1;
            sourceStartDsp[i] = -1.0;
        }

        for (int i = 0; i < poolSize; i++)
        {
            AddPoolSource();
        }

        // 최초 생성 시점 기준으로 한 번 적용해둔다 (실제 재생 시점에 다시 최신값으로 갱신됨).
        EnsureDistanceRolloffUpToDate();
    }

    // 풀에 소스를 하나 추가하고 그 인덱스를 돌려준다. 시작 시 poolSize만큼, 이후 빈 슬롯이 없을 때 maxPoolSize까지.
    private int AddPoolSource()
    {
        int index = sourcePool.Count;

        var obj = new GameObject("AudioSource_" + index);
        obj.transform.parent = transform;

        AudioSource source = obj.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 1f;
        // 2D 게임이라 도플러는 끈다. 켜 두면 부메랑 회전음·드론 충전음처럼 매 프레임 위치를 옮기는 소리의 피치가
        // 이동 속도에 따라 흔들린다(Unity는 위치 변화량으로 음원 속도를 추정한다).
        source.dopplerLevel = 0f;

        // 늦게 만들어진 소스도 지금 쓰는 거리 감쇠 커브를 바로 받는다(EnsureDistanceRolloffUpToDate는 값이 바뀔 때만 돈다).
        if (cachedRolloffCurve != null)
        {
            ApplyRolloff(source, cachedNearDistance, cachedFarDistance);
        }

        sourcePool.Add(source);
        return index;
    }

    private void ApplyRolloff(AudioSource source, float near, float far)
    {
        source.rolloffMode = AudioRolloffMode.Custom;
        source.minDistance = near;
        source.maxDistance = far;
        source.SetCustomCurve(AudioSourceCurveType.CustomRolloff, cachedRolloffCurve);
    }

    // 빈 슬롯을 찾고, 없으면 상한까지 소스를 하나 더 만들어 돌려준다. 상한에 닿았으면 -1.
    private int AcquireFreeSourceIndex()
    {
        int freeIndex = FindFreeSourceIndex();
        if (freeIndex >= 0) return freeIndex;

        if (sourcePool.Count < maxPoolSize) return AddPoolSource();

        return -1;
    }

    private AnimationCurve cachedRolloffCurve;

    // 해상도/화면비가 바뀌면 Camera.main의 orthographicSize/aspect가 실제로 달라지므로,
    // 사운드 재생 시점마다 현재 값을 다시 계산해서 이전과 다를 때만(=해상도가 바뀐 경우에만)
    // 커브를 새로 만들어 전체 풀에 반영한다. 값이 그대로면 아무 것도 하지 않아 비용이 거의 없다.
    private void EnsureDistanceRolloffUpToDate()
    {
        Camera cam = GetListenerCamera(out _);
        float halfHeight = cam != null ? cam.orthographicSize : FallbackOrthographicSize;
        float halfWidth = cam != null ? halfHeight * cam.aspect : halfHeight * FallbackAspect;

        float near = Mathf.Min(halfWidth, halfHeight);
        float diagonal = Mathf.Sqrt(halfWidth * halfWidth + halfHeight * halfHeight);

        // 1번(0~near) 및 2번(near~cliffStart) 구간의 위치와 길이는 기존 그대로 100% 고정
        float baseFar = diagonal * farDistanceBuffer;
        float cliffStart = near + (baseFar - near) * 0.75f;

        // 마지막 3번 구간(cliffStart~far)의 길이만 늘려 완만하게 만들기 위해 전체 최대 거리(far)를 확장
        float far = diagonal * 1.4f;

        if (Mathf.Approximately(near, cachedNearDistance) && Mathf.Approximately(far, cachedFarDistance))
            return;

        cachedNearDistance = near;
        cachedFarDistance = far;

        cachedRolloffCurve = new AnimationCurve(
            new Keyframe(0f, 1f, 0f, 0f),
            new Keyframe(near, 1f, 0f, 0f),
            new Keyframe(cliffStart, 0.9f, 0f, 0f),
            new Keyframe(far, 0f, 0f, 0f)
        );

        for (int i = 0; i < sourcePool.Count; i++)
        {
            ApplyRolloff(sourcePool[i], near, far);
        }
    }

    public void EnqueueEvent(AudioEvent audioEvent)
    {
        eventQueue.Enqueue(audioEvent);
    }

    // 큐는 LateUpdate에서 비운다. 큐를 Update에서 비우면 실행 순서상 뒤에 호출된 Sound.Play가 다음 프레임에 재생돼
    // 최대 한 프레임 늦었다. 모든 Update와 애니메이션 이벤트는 LateUpdate보다 앞서므로 같은 프레임에 재생된다.
    // DefaultExecutionOrder로 더 뒤로 미루지는 않는다 - 실행 순서는 Awake/OnEnable에도 적용돼 sceneLoaded 구독이
    // Bootstrap보다 늦어지고, 그러면 씬 셋업(SetupScene) 중 넣은 소리와 덕킹 요청을 OnSceneLoaded의 정리가 지워버린다.
    private void LateUpdate()
    {
        while (eventQueue.Count > 0)
        {
            var e = eventQueue.Dequeue();
            PlayInternal(e);
        }

        // 프레임당 요청 수의 최근 1초 최대치. 폭주가 얼마나 심한지 디버그 오버레이에서 보기 위한 값이다.
        // 카운터는 이 프레임의 Update 중 PlayTracked로 들어온 직접 재생까지 포함해야 하므로 여기(프레임 끝)에서
        // 표시용 값으로 옮긴 뒤 리셋한다. 시작에서 리셋하면 Update 중 요청이 통째로 빠진다.
        if (Time.unscaledTime >= statPeakWindowEnd)
        {
            statPeakWindowEnd = Time.unscaledTime + 1f;
            statPeakRequests = 0;
        }
        if (statRequestsThisFrame > statPeakRequests) statPeakRequests = statRequestsThisFrame;
        statRequestsLastFrame = statRequestsThisFrame;
        statRequestsThisFrame = 0;

        RecordPlayingSourcesForAudioReset();
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    private void OnGUI()
    {
        if (!showDebugOverlay || sourcePool.Count == 0 || sourceTargetVolume == null) return;

        int playing = 0, audible = 0, loops = 0;
        for (int i = 0; i < sourcePool.Count; i++)
        {
            AudioSource src = sourcePool[i];
            if (src == null || !src.isPlaying) continue;
            playing++;
            if (sourceTargetVolume[i] > 0.0001f) audible++;
            if (src.loop) loops++;
        }

        string text =
            $"Audio slots {playing}/{sourcePool.Count} (max {maxPoolSize})  (audible {audible}, loops {loops})\n" +
            $"requests/frame {statRequestsLastFrame}  (peak/1s {statPeakRequests})\n" +
            $"dropped {statDroppedTotal}   stolen {statStolenTotal}   failed {statFailedTotal}";
        GUI.Label(new Rect(10f, 10f, 480f, 70f), text);
    }
#endif

    private void Update()
    {
        if (bAudioConfigurationChanged)
        {
            bAudioConfigurationChanged = false;
            RestartSourcesStoppedByAudioReset();
        }

#if UNITY_EDITOR
        if (enableDebugSound && UnityEngine.InputSystem.Keyboard.current != null && UnityEngine.InputSystem.Keyboard.current.backquoteKey.wasPressedThisFrame)
        {
            if (Camera.main != null && UnityEngine.InputSystem.Mouse.current != null)
            {
                Vector3 mousePos = UnityEngine.InputSystem.Mouse.current.position.ReadValue();
                mousePos.z = Mathf.Abs(Camera.main.transform.position.z - ListenerZ);
                Vector3 worldPos = Camera.main.ScreenToWorldPoint(mousePos);
                EnqueueEvent(new AudioEvent(debugSoundId, worldPos));
            }
        }
#endif
    }

    private void PlayInternal(AudioEvent e)
    {
        AudioData data = database != null ? database.Get(e.soundId) : null;
        if (data == null)
        {
            Debug.LogWarning($"Audio ID '{e.soundId}' not found in database.");
            return;
        }

        AudioHandle handle = TryPlayOnAvailableSource(data, e.position, e.volume, e.is3D, e.pitchOverride, e.bypassDucking, out bool bDropped);
        // 의도적으로 버린 재생(볼륨 0 원샷, 같은 소리 폭주)은 고장이 아니므로 경고하지 않는다.
        if (!handle.IsValid && !bDropped)
        {
            statFailedTotal++;
            Debug.LogWarning($"[AudioManager] Sound '{e.soundId}' could not be played (missing clip, or no source available).");
        }
    }

    // 큐를 거치지 않고 즉시 재생하며, 이후 Stop/위치 갱신이 가능하도록 핸들을 반환한다.
    // 루프 사운드처럼 재생 이후에도 개별적으로 제어해야 하는 경우에 사용한다.
    public AudioHandle PlayTracked(SoundID id, Vector3 position, float volume = 1f, bool is3D = true, float pitchOverride = -1f)
    {
        AudioData data = database != null ? database.Get(id) : null;
        if (data == null)
        {
            Debug.LogWarning($"Audio ID '{id}' not found in database.");
            return AudioHandle.Invalid;
        }

        return PlayOnAvailableSource(data, position, volume, is3D, pitchOverride);
    }

    public void StopTracked(AudioHandle handle)
    {
        if (!IsHandleValid(handle)) return;
        sourcePool[handle.sourceIndex].Stop();
        loopPlayingLastFrame[handle.sourceIndex] = false;
    }

    // 다른 트랙 사운드로 전환할 때 현재 피치를 이어받기 위해(예: 파워업 도중 끊겨도 그 자리에서
    // 자연스럽게 이어지도록) 트랙 중인 소스의 현재 피치를 조회한다. 핸들이 유효하지 않으면 1(정상 피치)을 반환한다.
    public float GetTrackedPitch(AudioHandle handle)
    {
        if (!IsHandleValid(handle)) return 1f;
        return sourcePool[handle.sourceIndex].pitch;
    }

    // 별도의 "정지음"이 없는 루프 사운드용: 피치를 극한으로 낮추고 볼륨을 0으로 줄이며
    // 기계가 서서히 전원이 꺼지듯 페이드아웃한 뒤 정지한다.
    public void StopTrackedWithPowerDown(AudioHandle handle, float duration = 0.4f, float minPitch = 0.1f)
    {
        if (!IsHandleValid(handle)) return;
        StartCoroutine(PowerDownRoutine(handle, duration, minPitch));
    }

    private System.Collections.IEnumerator PowerDownRoutine(AudioHandle handle, float duration, float minPitch)
    {
        int index = handle.sourceIndex;
        int fadeGen = ++sourceFadeGen[index];
        sourceFadingOut[index] = true;
        AudioSource src = sourcePool[index];
        float startPitch = src.pitch;
        // src.volume이 아니라 "의도한 볼륨"에서 시작한다. src.volume에는 연출용 전역 계수가 이미
        // 곱해져 있어서, 그걸 기준으로 잡으면 페이드 도중 계수가 올라갈 때 최종 볼륨이 어긋난다.
        float startTargetVolume = sourceTargetVolume[index];

        float timer = 0f;
        while (timer < duration)
        {
            // 대기 중 슬롯이 다른 사운드에 강탈되면(재사용) 더 이상 손대지 않고 중단한다. 다른 페이드/취소가
            // 세대를 올린 경우도 마찬가지다.
            if (!IsHandleValid(handle) || sourceFadeGen[index] != fadeGen) yield break;

            timer += Time.deltaTime;
            float t = timer / duration;
            src.pitch = Mathf.Lerp(startPitch, minPitch, t);
            sourceTargetVolume[index] = Mathf.Lerp(startTargetVolume, 0f, t);
            ApplySourceVolume(index);
            yield return null;
        }

        if (IsHandleValid(handle) && sourceFadeGen[index] == fadeGen)
        {
            src.Stop();
        }
    }

    // 피치는 그대로 두고 볼륨만 0으로 줄인 뒤 정지한다. 불이 사그라드는 루프처럼, 끊기지 않게
    // 꺼져야 하지만 PowerDown의 피치 하강(기계가 꺼지는 느낌)은 어울리지 않는 소리에 쓴다.
    public void StopTrackedWithFadeOut(AudioHandle handle, float duration)
    {
        if (!IsHandleValid(handle)) return;
        StartCoroutine(FadeOutRoutine(handle, duration));
    }

    private System.Collections.IEnumerator FadeOutRoutine(AudioHandle handle, float duration)
    {
        int index = handle.sourceIndex;
        int fadeGen = ++sourceFadeGen[index];
        sourceFadingOut[index] = true;
        // PowerDownRoutine과 같은 이유로 src.volume이 아니라 "의도한 볼륨"에서 시작한다.
        float startTargetVolume = sourceTargetVolume[index];

        float timer = 0f;
        while (timer < duration)
        {
            if (!IsHandleValid(handle) || sourceFadeGen[index] != fadeGen) yield break;

            // unscaledDeltaTime: 일시정지(timeScale 0) 중 UI 소리의 상한 페이드가 멈춰 쌓이지 않도록.
            timer += Time.unscaledDeltaTime;
            sourceTargetVolume[index] = Mathf.Lerp(startTargetVolume, 0f, timer / duration);
            ApplySourceVolume(index);
            yield return null;
        }

        if (IsHandleValid(handle) && sourceFadeGen[index] == fadeGen)
        {
            sourcePool[index].Stop();
        }
    }

    // 진행 중인 페이드아웃/파워다운을 취소한다. 소스는 지금 볼륨 그대로 계속 재생되므로, 호출부가 이어서
    // RampTrackedVolume 등으로 볼륨을 되올린다(예: 화상 루프가 꺼지는 중에 같은 나무가 다시 불붙은 경우).
    public void CancelTrackedFadeOut(AudioHandle handle)
    {
        if (!IsHandleValid(handle)) return;
        sourceFadeGen[handle.sourceIndex]++;
        sourceFadingOut[handle.sourceIndex] = false;
    }

    // 별도의 "예열음"이 없는 루프 사운드용: 낮은 피치로 재생을 시작해 목표 피치까지 서서히
    // 올리며(전원이 들어오듯) 재생한다. targetPitch를 호출부에서 넘겨받아, 도달하는 정상 피치
    // 자체를 다르게 줄 수 있다(예: 장비 속도 비율만큼 높여서 시작).
    public AudioHandle PlayTrackedWithPowerUp(SoundID id, Vector3 position, float volume = 1f, bool is3D = true, float duration = 0.4f, float minPitch = 0.1f, float targetPitch = 1f)
    {
        AudioData data = database != null ? database.Get(id) : null;
        if (data == null)
        {
            Debug.LogWarning($"Audio ID '{id}' not found in database.");
            return AudioHandle.Invalid;
        }

        AudioHandle handle = PlayOnAvailableSource(data, position, volume, is3D, minPitch);
        if (handle.IsValid)
            StartCoroutine(PowerUpRoutine(handle, duration, minPitch, targetPitch));

        return handle;
    }

    private System.Collections.IEnumerator PowerUpRoutine(AudioHandle handle, float duration, float minPitch, float targetPitch)
    {
        AudioSource src = sourcePool[handle.sourceIndex];

        float timer = 0f;
        while (timer < duration)
        {
            if (!IsHandleValid(handle)) yield break;

            timer += Time.deltaTime;
            src.pitch = Mathf.Lerp(minPitch, targetPitch, timer / duration);
            yield return null;
        }

        if (IsHandleValid(handle))
        {
            src.pitch = targetPitch;
        }
    }

    public void UpdateTrackedPosition(AudioHandle handle, Vector3 position)
    {
        if (!IsHandleValid(handle)) return;
        sourcePool[handle.sourceIndex].transform.position = FlattenToListenerZ(position);
    }

    // 이미 재생 중인 트랙 사운드의 피치를, 현재 피치를 시작점으로 삼아 목표 피치까지 서서히 바꾼다.
    // (PowerUpRoutine과 달리 재생 시작 시점이 아니라 임의의 시점에 호출해 이어서 적용할 수 있다.)
    public void RampTrackedPitch(AudioHandle handle, float targetPitch, float duration)
    {
        if (!IsHandleValid(handle)) return;
        StartCoroutine(RampPitchRoutine(handle, targetPitch, duration));
    }

    private System.Collections.IEnumerator RampPitchRoutine(AudioHandle handle, float targetPitch, float duration)
    {
        AudioSource src = sourcePool[handle.sourceIndex];
        float startPitch = src.pitch;

        float timer = 0f;
        while (timer < duration)
        {
            if (!IsHandleValid(handle)) yield break;

            timer += Time.deltaTime;
            src.pitch = Mathf.Lerp(startPitch, targetPitch, duration > 0f ? timer / duration : 1f);
            yield return null;
        }

        if (IsHandleValid(handle))
        {
            src.pitch = targetPitch;
        }
    }

    // 이미 재생 중인 트랙 사운드의 볼륨 배율을, 현재 값을 시작점으로 삼아 목표 배율까지 서서히 바꾼다.
    // (예: 대사가 끝나는 시점에 엔진 소리로 시선을 집중시키기 위해 잠깐 볼륨을 키울 때.)
    public void RampTrackedVolume(AudioHandle handle, float targetVolumeScale, float duration)
    {
        if (!IsHandleValid(handle)) return;
        StartCoroutine(RampVolumeRoutine(handle, targetVolumeScale, duration));
    }

    private System.Collections.IEnumerator RampVolumeRoutine(AudioHandle handle, float targetVolumeScale, float duration)
    {
        int index = handle.sourceIndex;
        int fadeGen = ++sourceFadeGen[index];
        sourceFadingOut[index] = false;
        float startTargetVolume = sourceTargetVolume[index];
        float endTargetVolume = sourceBaseVolume[index] * targetVolumeScale * sourcePolyphonyAttenuation[index];

        float timer = 0f;
        while (timer < duration)
        {
            if (!IsHandleValid(handle) || sourceFadeGen[index] != fadeGen) yield break;

            timer += Time.deltaTime;
            float t = duration > 0f ? timer / duration : 1f;
            sourceTargetVolume[index] = Mathf.Lerp(startTargetVolume, endTargetVolume, t);
            ApplySourceVolume(index);
            yield return null;
        }

        if (IsHandleValid(handle) && sourceFadeGen[index] == fadeGen)
        {
            sourceTargetVolume[index] = endTargetVolume;
            ApplySourceVolume(index);
        }
    }

    // 사운드 ID에 연결된 클립의 길이(초)를 조회한다. 클립 내 특정 지점(예: 20% 지점)에
    // 맞춰 다른 연출을 동기화해야 할 때 사용한다. AudioCueData(복수 클립) 사운드에는 사용하지 않는다.
    public float GetClipLength(SoundID id)
    {
        AudioData data = database != null ? database.Get(id) : null;
        if (data == null || data.clip == null) return 0f;
        return data.clip.length;
    }

    // 핸들이 가리키는 소스가 지금 실제로 재생 중인지 확인한다. 핸들이 유효해도 클립 재생이 이미
    // 끝났거나(원샷) 외부에서 정지된 경우를 걸러내야 하는 쪽 - 특히 루프를 계속 유지해야 하는
    // 발음체 - 에서 이 값을 확인해 필요하면 다시 재생을 트리거한다.
    public bool IsTrackedPlaying(AudioHandle handle)
    {
        if (!IsHandleValid(handle)) return false;
        return sourcePool[handle.sourceIndex].isPlaying;
    }

    // 트랙 중인 사운드의 볼륨 배율을 즉시(보간 없이) 설정한다. 컨베이어 벨트처럼 이미 매 프레임
    // 자체 로직(가감속 등)으로 값을 계산해 미는 경우, 별도 코루틴 없이 그 값을 그대로 반영할 때 쓴다.
    //
    // _volumeScale은 Play(id, pos, volume)의 volume과 같은 의미의 0~1 배율이며, DB의 defaultVolume에
    // 곱해진다. 여기서 곧장 src.volume에 쓰면 (1) DB 볼륨 설정이 무시되고 (2) 카메라 연출용 전역
    // 덕킹(production3DVolumeFactor)까지 무시된다 - 씬 전환 직후 계수가 0인데도 벨트 루프처럼 매
    // 프레임 갱신되는 소리가 그걸 무시하고 원래 볼륨으로 튀어나오는 문제가 실제로 있었다.
    public void SetTrackedVolume(AudioHandle handle, float _volumeScale)
    {
        if (!IsHandleValid(handle)) return;

        int index = handle.sourceIndex;
        // 재생 시작 시 적용된 폴리포니 감쇠를 그대로 유지한다. 이걸 빼면 매 프레임 볼륨을 미는
        // 발음체(벨트 루프 등)에서 감쇠가 첫 갱신 순간 풀려 소리가 원래 크기로 튀어오른다.
        sourceTargetVolume[index] = sourceBaseVolume[index] * _volumeScale * sourcePolyphonyAttenuation[index];
        ApplySourceVolume(index);
    }

    public void SetTrackedPitch(AudioHandle handle, float pitch)
    {
        if (!IsHandleValid(handle)) return;
        sourcePool[handle.sourceIndex].pitch = pitch;
    }

    private bool IsHandleValid(AudioHandle handle)
    {
        if (!handle.IsValid || handle.sourceIndex >= sourcePool.Count) return false;
        // 슬롯이 이미 다른 사운드에 재사용되었다면(강탈) 이 핸들은 더 이상 유효하지 않다.
        return sourcePlayId[handle.sourceIndex] == handle.playId;
    }

    private AudioHandle PlayOnAvailableSource(AudioData data, Vector3 position, float volume, bool is3D, float pitchOverride = -1f, bool bypassDucking = false)
    {
        return TryPlayOnAvailableSource(data, position, volume, is3D, pitchOverride, bypassDucking, out _);
    }

    // _bDropped: 재생 요청을 의도적으로 버렸는지(볼륨 0 원샷, 같은 소리가 거의 동시에 상한을 넘은 경우).
    // 클립 누락처럼 고장으로 경고해야 하는 실패와 구분하기 위한 값이다.
    // _layerClipIndex 이후 인자는 PlayAllCueClips(큐의 모든 클립 동시 재생) 전용이다. 일반 호출은 생략한다.
    // _layerClipIndex: 큐에서 무작위로 고르지 않고 재생할 클립 인덱스(-1이면 평소대로 무작위).
    // _layerVolumeModifier: 큐 음량 랜덤 값 대신 쓸 값(모든 레이어가 같은 값을 쓰도록 한 번만 뽑아 넘긴다).
    // _bLayerExtra: 첫 레이어 뒤에 겹쳐 내는 나머지 레이어인지. 이 레이어들은 한 번의 재생에 딸린 소리라 상한·감쇠
    //   집계에서 빠지고(sourceIsCueLayer), 감쇠 계수는 첫 레이어가 받은 값(_layerAttenuation)을 그대로 쓴다.
    private AudioHandle TryPlayOnAvailableSource(AudioData data, Vector3 position, float volume, bool is3D, float pitchOverride, bool bypassDucking, out bool _bDropped,
        int _layerClipIndex = -1, float _layerVolumeModifier = 1f, bool _bLayerExtra = false, float _layerAttenuation = 1f)
    {
        _bDropped = false;

        if (_layerClipIndex < 0 && data.cueData != null && data.cueData.playAllClips && !data.loop)
        {
            return PlayAllCueClips(data, position, volume, is3D, pitchOverride, bypassDucking, out _bDropped);
        }

        if (!_bLayerExtra) statRequestsThisFrame++;

        AudioClip clip;
        float pitch;
        // baseVolume: 호출부 배율을 빼고 DB/큐만으로 결정되는 볼륨. 이후 SetTrackedVolume이
        // "0~1 배율"을 받아 이 값에 곱할 수 있도록 슬롯에 따로 보관한다.
        float baseVolume;

        if (data.cueData != null && _layerClipIndex >= 0)
        {
            clip = _layerClipIndex < data.cueData.clips.Count ? data.cueData.clips[_layerClipIndex] : null;
            pitch = data.cueData.GetRandomPitch();
            baseVolume = data.defaultVolume * data.cueData.GetClipVolume(_layerClipIndex) * _layerVolumeModifier;
        }
        else if (data.cueData != null)
        {
            clip = PickClipFromCue(data.cueData, out float clipVolume);
            pitch = data.cueData.GetRandomPitch();
            baseVolume = data.defaultVolume * clipVolume * data.cueData.GetRandomVolumeModifier();
        }
        else
        {
            clip = data.clip;
            pitch = 1f;
            baseVolume = data.defaultVolume;
        }

        float finalVolume = baseVolume * volume;

        if (pitchOverride >= 0f) pitch = pitchOverride;

        if (clip == null) return AudioHandle.Invalid;

        // 호출부가 볼륨 0으로 요청한 원샷은 재생하지 않는다. 던전에 있는 동안 마을 제재소 라인이 볼륨 0으로 내는
        // ConvayerPut/CoinOut/ConvayerCutterGetWood 등이 들리지도 않으면서 풀 슬롯과 실보이스만 차지했다.
        // 루프는 호출부가 나중에 SetTrackedVolume으로 볼륨을 올릴 수 있으므로(벨트 가감속) 그대로 재생한다.
        if (!data.loop && finalVolume <= 0.0001f)
        {
            _bDropped = true;
            statDroppedTotal++;
            return AudioHandle.Invalid;
        }

        // 해상도가 바뀌어 화면 범위가 달라졌다면 재생 직전에 감지해서 갱신한다.
        // (아래 폴리포니 계산이 최신 가청 거리(cachedFarDistance)를 기준으로 세도록 먼저 호출한다.)
        EnsureDistanceRolloffUpToDate();

        // 같은 SoundID가 지금 몇 개나 겹쳐 재생 중인지 센다 (인크리멘탈 특성상 여러 발음원이
        // 동시에 같은 사운드를 울릴 때 합산 음량이 과도해지는 문제를 사운드별로 억제하기 위함).
        // activeVoices는 상한 판정용, audibleVoices는 볼륨 감쇠용이다. 루프의 상한은 가청 범위 밖까지 전부 센다 -
        // 원샷과 달리 저절로 끝나지 않아, 플레이어가 지나간 자리의 화상 루프가 범위 밖이라고 집계에서 빠지면 그 수만큼
        // 슬롯이 쌓인다. 감쇠는 실제로 겹쳐 들리는 소리만 기준으로 해야 하므로 어느 쪽이든 가청 범위 안만 센다.
        // 겹쳐 내는 나머지 레이어는 첫 레이어와 한 번의 재생이므로 다시 세지 않는다(첫 레이어가 이미 상한·감쇠를 받았다).
        int activeVoices = 0, audibleVoices = 0, oldestSameSoundIndex = -1;
        if (!_bLayerExtra)
        {
            CountActiveVoices(data.id, data.loop, out activeVoices, out audibleVoices, out oldestSameSoundIndex);
        }

        float polyphonyAttenuation = 1f;
        if (_bLayerExtra)
        {
            polyphonyAttenuation = _layerAttenuation;
            finalVolume *= polyphonyAttenuation;
        }
        else if (data.polyphonyAttenuationStrength > 0f)
        {
            // 비상관 음원 n개가 겹치면 체감 진폭은 대략 sqrt(n)로 늘어난다는 근거로,
            // 그 반대인 1/sqrt(1+n)를 감쇠 계수로 삼는다. strength(0~1)로 사운드별 적용 정도를 조절.
            float countFactor = 1f / Mathf.Sqrt(1f + audibleVoices);
            polyphonyAttenuation = Mathf.Lerp(1f, countFactor, data.polyphonyAttenuationStrength);
            finalVolume *= polyphonyAttenuation;
        }
        // 같은 클립 보정(아래)을 곱하기 전의 감쇠 계수. PlayAllCueClips가 나머지 레이어에 그대로 넘긴다.
        lastPlayPolyphonyAttenuation = polyphonyAttenuation;

        int index;
        if (!_bLayerExtra && data.maxConcurrentVoices > 0 && activeVoices >= data.maxConcurrentVoices && oldestSameSoundIndex >= 0)
        {
            // 루프는 상한에 걸리면 기존 것을 빼앗지 않고 새 요청을 버린다. 화상 루프(상한 4)는 과열 상태에서 초당
            // 여러 그루가 불붙는데, 그때마다 가장 오래된 루프를 Stop하고 처음부터 다시 틀면 불 소리가 초당 몇 번씩
            // 끊겼다 이어져 타닥거리며 씹힌다. 이미 깔린 루프 4개가 계속 울리는 쪽이 자연스럽다.
            // 이어받을 가장 오래된 것조차 방금 시작한 소리라면(같은 소리가 한꺼번에 몰린 폭주) 원샷도 버린다.
            // 끊고 다시 시작해 봐야 들리는 건 같은데 앞 소리만 뚝 끊긴다.
            if (data.loop || Time.unscaledTime - sourceStartTime[oldestSameSoundIndex] < PolyphonyStealMinAge)
            {
                _bDropped = true;
                statDroppedTotal++;
                return AudioHandle.Invalid;
            }

            // 이 사운드만의 한도를 넘었다면, 전체 풀에서 아무 슬롯이나 강탈하는 대신 같은 SoundID 중
            // 가장 먼저 시작된 것을 밀어낸다 - 관계없는 루프 사운드가 엉뚱하게 끊기는 일을 막는다.
            // 빈 슬롯이 있으면 새 소리는 거기서 시작하고 가장 오래된 것은 짧게 페이드아웃한다(끊김·클릭 없음).
            // 페이드 중인 슬롯은 상한 집계에서 빠지므로 다음 요청이 또 밀어낼 수 있다. 빈 슬롯이 없으면 즉시 이어받는다.
            int freeIndex = AcquireFreeSourceIndex();
            if (freeIndex >= 0)
            {
                StartCoroutine(FadeOutRoutine(new AudioHandle(oldestSameSoundIndex, sourcePlayId[oldestSameSoundIndex]), PolyphonyStealFadeDuration));
                index = freeIndex;
            }
            else
            {
                index = oldestSameSoundIndex;
            }
            statStolenTotal++;
        }
        else
        {
            index = GetAvailableSourceIndex(data.id, data.priority, out bool bStolen);
            if (bStolen) statStolenTotal++;
        }
        if (index < 0) return AudioHandle.Invalid;

        // 함께 시작한 같은 클립 보정(sourceCoherentAmplitude 주석 참고). 이어받을 슬롯은 곧 멈추므로 집계에서 뺀다.
        FindStartedTogether(clip, pitch, index, out float coherentAmplitudeSq, out int loopsStartedTogether);
        float coherentAmplitude = 0f;
        if (!data.loop)
        {
            // 이 소리가 실제로 들릴 진폭(볼륨 × 거리 감쇠). 순서가 아니라 크기로 몫을 나눠야 멀리서 작게 난 소리가
            // 먼저 들어왔다고 바로 앞의 큰 소리가 깎이지 않는다.
            coherentAmplitude = finalVolume * EvaluateDistanceGain(position, data.is3D && is3D);

            // 이 소리까지 더한 진폭 합이 sqrt(Σ진폭²)가 되도록, 늘어나는 몫만큼만 낸다(같은 크기 6개면 4.6배 -> 1.9배).
            // 감쇠 계수에도 곱해 둬야 SetTrackedVolume이 볼륨을 다시 계산할 때 보정이 풀리지 않는다.
            if (coherentAmplitudeSq > 0f && coherentAmplitude > 0.0001f)
            {
                float prevSum = Mathf.Sqrt(coherentAmplitudeSq);
                float share = (Mathf.Sqrt(coherentAmplitudeSq + coherentAmplitude * coherentAmplitude) - prevSum) / coherentAmplitude;
                finalVolume *= share;
                polyphonyAttenuation *= share;
            }
        }

        AudioSource src = sourcePool[index];
        sourceFadingOut[index] = false;

        // 3D 위치 설정 (Z는 리스너 기준으로 맞춰 2D 게임에서 카메라 거리로 인한 왜곡을 없앤다)
        src.transform.position = FlattenToListenerZ(position);

        // AudioSource 상태 완전 초기화 (풀링 부작용 방지)
        src.Stop();
        src.loop = data.loop;
        sourceIsLoop[index] = data.loop;
        loopPlayingLastFrame[index] = false;
        src.mute = false;
        src.bypassEffects = false;
        src.bypassListenerEffects = false;
        src.bypassReverbZones = false;
        // 실보이스 경쟁 우선순위는 사운드별로 DB에서 정한다(AudioData.priority 참고).
        src.priority = data.priority;

        bool is3DSound = data.is3D && is3D;
        float initialVolume = finalVolume;

        sourceBaseVolume[index] = baseVolume;
        sourceTargetVolume[index] = finalVolume;
        sourcePolyphonyAttenuation[index] = polyphonyAttenuation;
        sourceCoherentAmplitude[index] = coherentAmplitude;
        sourceStartFrame[index] = Time.frameCount;
        sourceStartDsp[index] = AudioSettings.dspTime;

        // 3D 사운드이고 카메라/커브 정보가 유효하다면, 재생 시작 시점의 거리를 사전 계산하여
        // 오디오 스레드가 첫 프레임(약 20ms)에 3D 거리 감쇠를 반영하지 못해 발생하는 팝 현상(풀 볼륨 출력)을 방지한다.
        if (is3DSound)
        {
            initialVolume = finalVolume * EvaluateDistanceGain(position, true);
        }

        if (is3DSound)
        {
            initialVolume *= production3DVolumeFactor;
        }

        src.clip = clip;
        src.pitch = pitch;
        src.volume = initialVolume;
        // 같은 SoundID라도 이 재생이 UI 피드백으로 쓰인 경우에는 UI 그룹으로 우회시킨다.
        // (결과창의 카운트업처럼, 창 자신이 건 덕킹에 자기 연출음이 먹먹해지면 안 되는 경우)
        src.outputAudioMixerGroup = (bypassDucking && uiMixerGroup != null) ? uiMixerGroup : data.mixerGroup;
        // 사운드 데이터의 is3D를 기준으로 하되, 호출부에서 2D로 강제하는 것은 허용한다(예: PlayUI).
        src.spatialBlend = is3DSound ? 1f : 0f;
        src.spread = spatialSpread;

        // 같은 클립 루프가 함께 시작했다면 재생 위치를 흩는다. 같은 위치에서 시작한 루프는 끝까지 파형이 겹쳐 n배로
        // 울린다(범위 공격으로 여러 그루에 한꺼번에 붙은 화상 루프 등). 이음매 없이 도는 소리라 어디서 시작해도 같다.
        // Stop()으로 위치가 0으로 돌아간 뒤에 정해야 하고, Play()가 이 위치에서 시작한다.
        if (data.loop && loopsStartedTogether > 0 && clip.samples > 1 && clip.frequency > 0)
        {
            float offsetSeconds = loopsStartedTogether * LoopDecorrelateStep + Random.Range(0f, LoopDecorrelateJitter);
            src.timeSamples = Mathf.RoundToInt(offsetSeconds * clip.frequency) % clip.samples;
        }

        src.Play();

        playIdCounter++;
        // unscaledTime: 일시정지 중에도 "방금 시작했는지" 판정(PolyphonyStealMinAge)이 멈추지 않도록.
        sourceStartTime[index] = Time.unscaledTime;
        sourcePlayId[index] = playIdCounter;
        sourceSoundID[index] = data.id;
        sourceIsCueLayer[index] = _bLayerExtra;

        AudioHandle handle = new AudioHandle(index, playIdCounter);

        // 3D 사운드는 1프레임 뒤 오디오 스레드 3D 스파티얼라이저가 동기화되면 의도한 볼륨으로 원복해,
        // 이후 이동이나 카메라 변화에 따른 동적 거리 감쇠가 Unity 엔진 표준 방식으로 계속 적용되게 한다.
        if (is3DSound)
        {
            QueueSyncVolumeNextFrame(handle);
        }

        return handle;
    }

    // 3D 소리가 재생 시작 위치에서 받는 거리 감쇠(0~1). 2D이거나 카메라/커브 정보가 없으면 1.
    private float EvaluateDistanceGain(Vector3 position, bool is3DSound)
    {
        if (!is3DSound || cachedRolloffCurve == null || GetListenerCamera(out Vector3 listenerPos) == null) return 1f;

        return cachedRolloffCurve.Evaluate(Vector3.Distance(FlattenToListenerZ(position), listenerPos));
    }

    /// <summary>
    /// 효과음 클립의 오디오 데이터를 미리 불러온다(스트리밍인 배경음은 제외). 클립은 모두 "미리 불러오기 꺼짐"이라 원래는
    /// 처음 재생하는 순간 메인 스레드에서 동기로 불러와 그 프레임이 20~40ms 멈췄다. 불러온 데이터는 원래도 세션 내내 남으므로
    /// (UnloadAudioData를 부르지 않는다) 재생 결과는 같고 처음 재생할 때의 멈춤만 없어진다.
    /// 한 프레임에 _frameBudgetSeconds 정도만 쓰고 다음 프레임으로 넘긴다. 다 불러오기 전에 재생되는 클립은 원래처럼 그때 불러온다.
    /// </summary>
    public System.Collections.IEnumerator PreloadSfxClipsRoutine(float _frameBudgetSeconds)
    {
        if (null == database || null == database.sounds) yield break;

        HashSet<AudioClip> visited = new HashSet<AudioClip>();
        float frameStart = Time.realtimeSinceStartup;

        for (int i = 0; i < database.sounds.Count; i++)
        {
            AudioData data = database.sounds[i];
            if (null == data) continue;

            if (true == PreloadClip(data.clip, visited) && Time.realtimeSinceStartup - frameStart >= _frameBudgetSeconds)
            {
                yield return null;
                frameStart = Time.realtimeSinceStartup;
            }

            if (null == data.cueData || null == data.cueData.clips) continue;

            for (int c = 0; c < data.cueData.clips.Count; c++)
            {
                if (true == PreloadClip(data.cueData.clips[c], visited) && Time.realtimeSinceStartup - frameStart >= _frameBudgetSeconds)
                {
                    yield return null;
                    frameStart = Time.realtimeSinceStartup;
                }
            }
        }
    }

    // 불러오기를 실제로 했으면 true
    private static bool PreloadClip(AudioClip _clip, HashSet<AudioClip> _visited)
    {
        if (null == _clip || false == _visited.Add(_clip)) return false;
        if (AudioClipLoadType.Streaming == _clip.loadType) return false;
        if (AudioDataLoadState.Unloaded != _clip.loadState) return false;

        _clip.LoadAudioData();
        return true;
    }

    // 3D 소리마다 코루틴을 새로 시작하던 것(SyncVolumeNextFrameRoutine)을 상주 코루틴 하나가 대신 처리한다.
    // - 원래 코루틴은 시작한 다음 프레임의 yield null 단계에서 한 번 깨어난다. 상주 코루틴도 같은 단계에서 매 프레임 깨어나
    //   "등록 프레임 < 지금 프레임"인 항목만 처리하므로 같은 프레임에 처리된다.
    // - 그 단계의 다른 코루틴(페이드/램프/연출 계수)도 모두 ApplySourceVolume과 같은 식(목표 볼륨 x 계수)으로만 쓰고,
    //   이 처리도 같은 식을 다시 쓸 뿐이라 서로의 순서와 무관하게 프레임 끝 볼륨이 같다.
    // - 오브젝트가 꺼져 코루틴이 멈추면 원래처럼 남은 항목도 버린다. 꺼져 있을 때는 원래 경로(StartCoroutine) 그대로 둔다.
    private struct PendingVolumeSync
    {
        public AudioHandle handle;
        public int frame;
    }

    private PendingVolumeSync[] pendingVolumeSyncs = new PendingVolumeSync[64];
    private int pendingVolumeSyncCount;
    private Coroutine volumeSyncDriver;

    private void QueueSyncVolumeNextFrame(AudioHandle handle)
    {
        if (false == isActiveAndEnabled)
        {
            StartCoroutine(SyncVolumeNextFrameRoutine(handle));
            return;
        }

        if (null == volumeSyncDriver) volumeSyncDriver = StartCoroutine(VolumeSyncDriverRoutine());

        if (pendingVolumeSyncCount == pendingVolumeSyncs.Length) System.Array.Resize(ref pendingVolumeSyncs, pendingVolumeSyncs.Length * 2);
        pendingVolumeSyncs[pendingVolumeSyncCount++] = new PendingVolumeSync { handle = handle, frame = Time.frameCount };
    }

    private System.Collections.IEnumerator VolumeSyncDriverRoutine()
    {
        while (true)
        {
            yield return null;

            int frame = Time.frameCount;
            int keep = 0;
            for (int i = 0; i < pendingVolumeSyncCount; i++)
            {
                PendingVolumeSync entry = pendingVolumeSyncs[i];
                if (entry.frame < frame)
                {
                    if (IsHandleValid(entry.handle)) ApplySourceVolume(entry.handle.sourceIndex);
                }
                else
                {
                    pendingVolumeSyncs[keep++] = entry;
                }
            }
            pendingVolumeSyncCount = keep;
        }
    }

    private System.Collections.IEnumerator SyncVolumeNextFrameRoutine(AudioHandle handle)
    {
        yield return null;
        if (IsHandleValid(handle))
        {
            ApplySourceVolume(handle.sourceIndex);
        }
    }

    // 큐의 playAllClips: 클립 전부를 한 번에 겹쳐 재생한다. 첫 클립(비어 있지 않은 첫 칸)이 평소 재생처럼 상한·감쇠를
    // 받고, 첫 클립이 재생된 경우에만 나머지를 같은 위치·피치·음량 랜덤 값으로 덧붙인다. 반환값은 첫 클립의 핸들.
    private AudioHandle PlayAllCueClips(AudioData data, Vector3 position, float volume, bool is3D, float pitchOverride, bool bypassDucking, out bool _bDropped)
    {
        _bDropped = false;
        AudioCueData cue = data.cueData;
        if (cue.clips == null) return AudioHandle.Invalid;

        int firstIndex = -1;
        for (int i = 0; i < cue.clips.Count; i++)
        {
            if (cue.clips[i] != null) { firstIndex = i; break; }
        }
        if (firstIndex < 0) return AudioHandle.Invalid;

        float pitch = pitchOverride >= 0f ? pitchOverride : cue.GetRandomPitch();
        float volumeModifier = cue.GetRandomVolumeModifier();

        AudioHandle first = TryPlayOnAvailableSource(data, position, volume, is3D, pitch, bypassDucking, out _bDropped,
            firstIndex, volumeModifier, false, 1f);
        if (!first.IsValid) return first;

        float attenuation = lastPlayPolyphonyAttenuation;
        for (int i = firstIndex + 1; i < cue.clips.Count; i++)
        {
            if (cue.clips[i] == null) continue;
            TryPlayOnAvailableSource(data, position, volume, is3D, pitch, bypassDucking, out _,
                i, volumeModifier, true, attenuation);
        }

        return first;
    }

    // _clipVolume: 고른 클립의 큐 내 개별 음량 배율(AudioCueData.clipVolumes, 미설정이면 1).
    private AudioClip PickClipFromCue(AudioCueData cue, out float _clipVolume)
    {
        int lastIndex = cueLastIndexCache.TryGetValue(cue, out int idx) ? idx : -1;
        AudioClip clip = cue.GetRandomClip(ref lastIndex, out _clipVolume);
        cueLastIndexCache[cue] = lastIndex;
        return clip;
    }

    // 지정한 SoundID가 지금 몇 개의 슬롯에서 재생 중인지 두 가지 기준으로 세고, 상한 집계 대상 중 가장 먼저
    // 재생을 시작한 슬롯의 인덱스를 함께 돌려준다(폴리포니 한도 초과 시 이어받을 대상).
    // - audibleCount: 가청 범위 안에서 실제로 들리게 재생 중인 수. 폴리포니 볼륨 감쇠에 쓴다.
    // - capCount: 동시 재생 상한(maxConcurrentVoices) 판정용. 원샷은 가청 범위 안만, 루프는 가청 범위 밖까지 세되
    //   페이드아웃으로 꺼지는 중인 것은 어느 쪽이든 뺀다(곧 비는 자리를 상한에 넣으면 그 사이 새 소리가 자리를 못 받는다).
    // 풀 크기(최대 50)만 순회하므로 사운드 재생마다 호출해도 비용이 미미하다.
    private void CountActiveVoices(SoundID id, bool isLoop, out int capCount, out int audibleCount, out int oldestIndex)
    {
        oldestIndex = -1;
        float oldestTime = float.MaxValue;
        capCount = 0;
        audibleCount = 0;

        Camera cam = GetListenerCamera(out Vector3 listenerPos);

        int poolCount = sourcePool.Count;
        for (int i = 0; i < poolCount; i++)
        {
            if (sourceSoundID[i] != id) continue;
            if (sourceIsCueLayer[i]) continue;

            AudioSource src = sourcePool[i];
            if (!src.isPlaying) continue;

            // 호출부가 볼륨 0으로 재생한 소리는 세지 않는다. 던전에 있는 동안에도 마을의 제재소
            // 라인은 배경에서 계속 돌아가며 무음(볼륨 0)으로 사운드를 재생하는데(각 발음체의
            // GetSoundVolume() 참고), 마을 오브젝트는 DontDestroyOnLoad라 던전 카메라와 월드
            // 좌표상 가까울 수 있어 아래 거리 필터로도 걸러지지 않는다. 이걸 세면 던전에서 실제로
            // 들려야 할 소리가 들리지도 않는 마을 소리 때문에 감쇠되거나 슬롯을 빼앗긴다.
            // (production3DVolumeFactor에 의한 일시적 덕킹은 sourceTargetVolume에 반영되지 않으므로
            //  여기서 걸러지지 않는다 - 덕킹이 풀리는 순간 여러 소리가 한꺼번에 터지지 않도록 의도한 것이다.)
            if (sourceTargetVolume[i] <= 0.0001f) continue;

            // 가청 범위 밖(거리 감쇠로 이미 볼륨 0)에서 나는 3D 사운드는 "들리는 수"에 넣지 않는다. 이걸 세면
            // 맵 저편에서 NPC들이 내는, 플레이어에게 들리지도 않는 소리 때문에 정작 화면 안의
            // 소리가 깎이거나 잘려나간다 - 발음원이 맵 전체에 흩어지는 이 게임에서는 치명적이다.
            bool bInRange = !(src.spatialBlend > 0f && cam != null &&
                              Vector3.Distance(src.transform.position, listenerPos) >= cachedFarDistance);
            if (bInRange) audibleCount++;

            bool bCountsForCap = !sourceFadingOut[i] && (isLoop || bInRange);
            if (!bCountsForCap) continue;

            capCount++;
            if (sourceStartTime[i] < oldestTime)
            {
                oldestTime = sourceStartTime[i];
                oldestIndex = i;
            }
        }
    }

    // 지금 함께 시작한(같은 프레임, 또는 같은 오디오 버퍼) 같은 클립 소리를 찾는다(sourceCoherentAmplitude 주석 참고).
    // SoundID와 상관없이 클립으로 찾고, 음높이가 _pitch와 거의 같은 것만 센다(CoherentPitchTolerance).
    // 페이드아웃으로 꺼지는 중인 슬롯과 이번에 이어받을 슬롯(_excludeIndex)은 뺀다.
    // - _amplitudeSq: 그중 원샷들의 보정 전 진폭 제곱합. 루프는 진폭이 0이라 저절로 빠진다.
    // - _loopsStartedTogether: 함께 시작한 같은 클립 루프 수.
    private void FindStartedTogether(AudioClip clip, float _pitch, int _excludeIndex, out float _amplitudeSq, out int _loopsStartedTogether)
    {
        _amplitudeSq = 0f;
        _loopsStartedTogether = 0;
        int frame = Time.frameCount;
        double dspTime = AudioSettings.dspTime;
        float now = Time.unscaledTime;

        int poolCount = sourcePool.Count;
        for (int i = 0; i < poolCount; i++)
        {
            if (i == _excludeIndex || sourceFadingOut[i]) continue;

            bool bStartedTogether = sourceStartFrame[i] == frame ||
                                    (sourceStartDsp[i] == dspTime && now - sourceStartTime[i] <= CoherentStartMaxAge);
            if (!bStartedTogether) continue;

            AudioSource src = sourcePool[i];
            if (src.clip != clip || !src.isPlaying) continue;
            if (Mathf.Abs(src.pitch - _pitch) > CoherentPitchTolerance * Mathf.Max(Mathf.Abs(_pitch), 0.01f)) continue;

            float amplitude = sourceCoherentAmplitude[i];
            _amplitudeSq += amplitude * amplitude;
            if (src.loop) _loopsStartedTogether++;
        }
    }

    // _bStolen: 빈 슬롯이 없어 재생 중인 슬롯을 빼앗았는지(디버그 통계용).
    private int GetAvailableSourceIndex(SoundID requestedId, int requestedPriority, out bool _bStolen)
    {
        _bStolen = false;

        int count = sourcePool.Count;
        if (count == 0) return -1;

        int freeIndex = AcquireFreeSourceIndex();
        if (freeIndex >= 0) return freeIndex;

        // 상한(maxPoolSize)까지 전부 사용 중일 때의 강탈 순서:
        // 1) 요청보다 덜 중요한(priority 숫자가 더 큰) 원샷이 있으면 그중 가장 덜 중요한 것, 같으면 가장 오래된 것.
        //    중요한 소리(별자리 폭발 등)가 발소리를 살려 두고 자기 형제를 끊는 일을 막는다.
        // 2) 없으면 요청과 같은 SoundID의 원샷 중 가장 오래된 것. 타격음은 타격음을, 드론은 드론을 밀어내므로 포화
        //    상태에서도 어떤 소리 종류도 통째로 사라지지 않는다. 예전엔 우선순위만 보고 빼앗아, 풀이 상시 포화되는
        //    후반 플레이에서 도끼 타격음·드론 타격음(128)만 매번 끊기고 희귀 나무 소리(64)만 남는 제보가 들어왔다.
        // 3) 그것도 없으면 원샷 전체에서 가장 덜 중요한 것, 같으면 가장 오래된 것.
        // 루프는 빼앗지 않는다 - 원샷과 달리 저절로 끝나지 않아 한 번 끊기면 호출부가 되살리지 않는 한 영영 사라진다
        // (부메랑 회전음·화상 루프). 볼륨 0인 슬롯을 먼저 노리는 단계는 두지 않는다: 볼륨 0 원샷은 재생 시점에 이미
        // 버려지므로 그 단계가 잡는 건 드론이 멈춘 동안 SetTrackedVolume(0)으로 잠시 꺼 둔 충전음뿐이라 역효과만 났다.
        // 남은 게 전부 루프면 새 원샷 하나를 포기하는(-1) 쪽이 낫다. 풀 전체가 루프로 차는 건 정상 상황이 아니므로
        // 그때는 PlayInternal의 경고 로그로 드러난다.
        int victim = FindStealableOneShotIndex(count, requestedPriority);
        if (victim < 0) victim = FindOldestOneShotOfSound(count, requestedId);
        if (victim < 0) victim = FindStealableOneShotIndex(count, -1);
        _bStolen = victim >= 0;
        return victim;
    }

    private int FindFreeSourceIndex()
    {
        // foreach 대신 for 루프를 사용하여 가비지 발생 차단
        int count = sourcePool.Count;
        for (int i = 0; i < count; i++)
        {
            if (!sourcePool[i].isPlaying)
                return i;
        }
        return -1;
    }

    private int FindOldestOneShotOfSound(int count, SoundID id)
    {
        int bestIndex = -1;
        float bestTime = float.MaxValue;
        for (int i = 0; i < count; i++)
        {
            if (sourceSoundID[i] != id || sourcePool[i].loop) continue;
            if (sourceStartTime[i] < bestTime)
            {
                bestTime = sourceStartTime[i];
                bestIndex = i;
            }
        }
        return bestIndex;
    }

    // priority 숫자가 minPriorityExclusive보다 큰(덜 중요한) 원샷 중에서 가장 덜 중요한 것, 같으면 가장 오래된 것.
    // -1을 넘기면 원샷 전체가 대상이다.
    private int FindStealableOneShotIndex(int count, int minPriorityExclusive)
    {
        int bestIndex = -1;
        int bestPriority = minPriorityExclusive;
        float bestTime = float.MaxValue;
        for (int i = 0; i < count; i++)
        {
            AudioSource src = sourcePool[i];
            if (src.loop) continue;

            // priority는 숫자가 클수록 덜 중요하다(AudioData.priority). 덜 중요한 것 우선, 같으면 오래된 것 우선.
            if (src.priority > bestPriority || (src.priority == bestPriority && bestIndex >= 0 && sourceStartTime[i] < bestTime))
            {
                bestPriority = src.priority;
                bestTime = sourceStartTime[i];
                bestIndex = i;
            }
        }
        return bestIndex;
    }

    private void CreateBGMSources()
    {
        for (int i = 0; i < bgmSources.Length; i++)
        {
            var obj = new GameObject("BGMSource_" + i);
            obj.transform.parent = transform;

            AudioSource src = obj.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = true;
            src.spatialBlend = 0f;
            // 풀의 원샷 소스들과 priority가 같으면 실보이스 한도 경쟁에서 BGM이 밀려 뮤트될 수 있다.
            // 0(최우선)으로 고정해 BGM은 항상 실보이스에서 배제되지 않도록 한다.
            src.priority = 0;
            bgmSources[i] = src;
        }
    }

    private AudioSource ActiveBgmSource => bgmSources[activeBgmIndex];

    public void PlayBGM(SoundID bgmId, float volume = 1f)
    {
        AudioData data = database != null ? database.Get(bgmId) : null;
        if (data == null)
        {
            Debug.LogWarning($"BGM ID '{bgmId}' not found in database.");
            return;
        }

        // 같은 곡이 이미 활성 소스에서 재생 중이면 다른 소스에서 처음부터 다시 틀지 않는다. 크로스페이드로 같은 클립을
        // 겹쳐 틀면 1초 동안 두 재생 위치가 겹쳐 플랜징처럼 들린다. 메인 메뉴 복귀처럼 "보장 차원"에서 같은 BGM을
        // 다시 요청하는 호출(Bootstrap, UIView_MainMenu)이 있어 실제로 겪는 경로다.
        // - 페이드 없음: 볼륨 배율만 새 값으로 맞춘다.
        // - 이 곡으로 크로스페이드 중(활성 소스 = 들어오는 곡): 진행 중인 페이드가 알아서 목표 볼륨에 도달하므로 그대로 둔다.
        // - 페이드아웃 중: 끊고 다시 시작하는 대신 현재 볼륨에서 목표 볼륨으로 되올린다.
        if (data.cueData == null && data.clip != null)
        {
            AudioSource active = ActiveBgmSource;
            if (active.isPlaying && active.clip == data.clip)
            {
                float target = data.defaultVolume * volume;

                if (bgmFadeCoroutine == null)
                {
                    active.volume = target;
                    return;
                }

                if (!bgmFadingOut) return;

                StopCoroutine(bgmFadeCoroutine);
                bgmFadeCoroutine = StartCoroutine(RestoreBGMRoutine(active, target));
                return;
            }
        }

        if (bgmFadeCoroutine != null)
            StopCoroutine(bgmFadeCoroutine);

        bgmFadeCoroutine = StartCoroutine(CrossfadeBGMRoutine(data, volume));
    }

    // 페이드아웃 도중 같은 곡을 다시 요청받았을 때: 활성 소스는 그대로 둔 채 볼륨만 되올리고, 반대 소스는 끈다.
    private System.Collections.IEnumerator RestoreBGMRoutine(AudioSource active, float targetVolume)
    {
        bgmFadingOut = false;

        AudioSource other = bgmSources[1 - activeBgmIndex];
        other.volume = 0f;
        other.Stop();

        float startVolume = active.volume;
        float timer = 0f;
        while (timer < bgmFadeDuration)
        {
            timer += Time.unscaledDeltaTime;
            active.volume = Mathf.Lerp(startVolume, targetVolume, timer / bgmFadeDuration);
            yield return null;
        }

        active.volume = targetVolume;
        bgmFadeCoroutine = null;
    }

    // 나가는 곡과 들어오는 곡을 bgmFadeDuration 동안 동시에 페이드한다(크로스페이드).
    // 페이드는 unscaledDeltaTime으로 진행한다 - 일시정지(timeScale 0) 중에 전환이 걸리면 deltaTime 기준 페이드는 멈춰 버린다.
    private System.Collections.IEnumerator CrossfadeBGMRoutine(AudioData data, float targetVolume)
    {
        bgmFadingOut = false;

        AudioSource outgoing = ActiveBgmSource;
        activeBgmIndex = 1 - activeBgmIndex;
        AudioSource incoming = ActiveBgmSource;

        // 직전 전환이 아직 끝나지 않았다면 incoming은 그 전환에서 잦아들던 곡을 아직 물고 있다. 바로 끊고 재사용한다.
        incoming.Stop();

        float clipVolume = 1f;
        if (data.cueData != null)
        {
            incoming.clip = PickClipFromCue(data.cueData, out clipVolume);
            incoming.pitch = data.cueData.GetRandomPitch();
        }
        else
        {
            incoming.clip = data.clip;
            incoming.pitch = 1f;
        }
        incoming.outputAudioMixerGroup = data.mixerGroup;

        float finalTargetVolume = data.defaultVolume * targetVolume * clipVolume;
        if (data.cueData != null) finalTargetVolume *= data.cueData.GetRandomVolumeModifier();

        incoming.volume = 0f;
        incoming.Play();

        float outgoingStartVolume = outgoing.volume;
        bool bFadeOutgoing = outgoing.isPlaying && outgoingStartVolume > 0f;

        float timer = 0f;
        while (timer < bgmFadeDuration)
        {
            timer += Time.unscaledDeltaTime;
            float t = timer / bgmFadeDuration;
            if (bFadeOutgoing) outgoing.volume = Mathf.Lerp(outgoingStartVolume, 0f, t);
            incoming.volume = Mathf.Lerp(0f, finalTargetVolume, t);
            yield return null;
        }

        outgoing.volume = 0f;
        outgoing.Stop();
        incoming.volume = finalTargetVolume;
        bgmFadeCoroutine = null;
    }

    public void StopBGM()
    {
        if (bgmFadeCoroutine != null)
        {
            StopCoroutine(bgmFadeCoroutine);
            bgmFadeCoroutine = null;
        }
        bgmFadingOut = false;

        for (int i = 0; i < bgmSources.Length; i++)
        {
            if (bgmSources[i].isPlaying)
                bgmSources[i].Stop();
            bgmPlayingLastFrame[i] = false;
        }
    }

    // 지정한 시간에 걸쳐 볼륨을 0까지 낮춘 뒤 정지한다 (예: 던전->타운 복귀 시 카메라가 하늘로
    // 올라가는 연출 시간 안에 반드시 꺼지도록 그 시간과 맞춰 호출). 크로스페이드 도중이면 두 곡 모두 함께 잦아든다.
    public void FadeOutBGM(float duration)
    {
        if (bgmFadeCoroutine != null)
            StopCoroutine(bgmFadeCoroutine);

        bgmFadingOut = true;
        bgmFadeCoroutine = StartCoroutine(FadeOutBGMInternal(duration));
    }

    private System.Collections.IEnumerator FadeOutBGMInternal(float duration)
    {
        float startVolume0 = bgmSources[0].volume;
        float startVolume1 = bgmSources[1].volume;
        bool bAnyPlaying = (bgmSources[0].isPlaying && startVolume0 > 0f) || (bgmSources[1].isPlaying && startVolume1 > 0f);

        if (bAnyPlaying && duration > 0f)
        {
            float timer = 0f;
            while (timer < duration)
            {
                timer += Time.unscaledDeltaTime;
                float t = timer / duration;
                bgmSources[0].volume = Mathf.Lerp(startVolume0, 0f, t);
                bgmSources[1].volume = Mathf.Lerp(startVolume1, 0f, t);
                yield return null;
            }
        }

        for (int i = 0; i < bgmSources.Length; i++)
        {
            bgmSources[i].volume = 0f;
            bgmSources[i].Stop();
        }
        bgmFadingOut = false;
        bgmFadeCoroutine = null;
    }

    public void PauseBGM()
    {
        for (int i = 0; i < bgmSources.Length; i++)
        {
            if (bgmSources[i].isPlaying)
                bgmSources[i].Pause();
        }
    }

    public void ResumeBGM()
    {
        // 정지(Stop)된 소스에 UnPause를 불러도 아무 일도 일어나지 않으므로 둘 다 호출해도 안전하다.
        for (int i = 0; i < bgmSources.Length; i++)
        {
            if (!bgmSources[i].isPlaying)
                bgmSources[i].UnPause();
        }
    }
}
