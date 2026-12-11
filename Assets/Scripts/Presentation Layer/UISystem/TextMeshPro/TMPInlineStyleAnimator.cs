using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace PresentationLayer.UISystem
{
    [ExecuteAlways]
    [RequireComponent(typeof(TMP_Text))]
    public sealed class TMPInlineStyleAnimator : MonoBehaviour, ITextPreprocessor
    {
        private const int MaxColorCount = 5;
        internal const float DefaultColorCycleDuration = 0.75f;

        private struct ColorStyle
        {
            public bool enabled;
            public Color32[] colors;
        }

        private struct CharacterStyle
        {
            public ColorStyle colorStyle;
            public bool shake;
            public bool characterShake;
            public bool wave;
        }

        [SerializeField] private TMP_Text tmpText;
        [SerializeField] private bool animateInEditMode = true;

        [Header("Color")]
        [SerializeField] private float colorCycleDuration = DefaultColorCycleDuration;

        [Header("Pixel Snap")]
        [Tooltip("Shake/Char_shake/Wave 오프셋을 360p 기준 1픽셀(캔버스 1유닛) 단위로 반올림한다. 고해상도에서도 저해상도의 픽셀 단위 움직임으로 보인다.")]
        [SerializeField] private bool snapToReferencePixel = true;

        [Header("Shake")]
        [SerializeField] private float shakeAmplitude = 1.2f;
        [SerializeField] private float shakeFrequency = 34.0f;

        [Header("Wave")]
        [SerializeField] private float waveAmplitude = 2.0f;
        [SerializeField] private float waveFrequency = 5.0f;
        [SerializeField] private float waveCharacterOffset = 0.45f;

        [Header("Reveal Bounce")]
        [SerializeField] private float revealTotalDuration = 0.3f;
        [SerializeField] private float revealCharacterDuration = 0.1f;
        [SerializeField] private Vector2 revealStartScale = new Vector2(1.08f, 0.68f);
        [SerializeField] private AnimationCurve revealScaleCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
        [SerializeField] private AnimationCurve revealAlphaCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

        private readonly List<CharacterStyle> characterStyles = new List<CharacterStyle>(128);
        private readonly Stack<ColorStyle> colorStack = new Stack<ColorStyle>(4);
        private readonly StringBuilder cleanTextBuilder = new StringBuilder(128);

        private ITextPreprocessor previousTextPreprocessor;
        private bool hasAnyStyle;
        private bool hasAnimatedStyle;
        private bool isRevealPlaying;
        private float revealStartTime;
        private int revealCharacterCount;
        private int nextRevealCallbackCharacterIndex;
        private Action revealCharacterAppearedCallback;
        // 등장 연출을 시작할 때의 언어. 연출 도중 언어가 바뀌었는지 판별하는 데 쓴다.
        private Language revealLanguage;

        // 마지막으로 만든 메시의 입력 기록(같은 메시를 다시 만드는 ForceMeshUpdate를 건너뛰는 데 쓴다)
        private bool hasGeneratedAnimatedMesh;
        private TMP_TextInfo generatedTextInfo;
        private int generatedCharacterCount;
        private float generatedPixelStep;
        private Vector3 generatedLossyScale;
        private Vector3[] generatedOffsets = new Vector3[0];
        private Color32[] generatedColors = new Color32[0];
        // TMP가 레이아웃 더티(m_isLayoutDirty)를 세우면 메시를 다시 만들어야 하므로 그 사실을 콜백으로 받아 둔다.
        private bool layoutDirtySinceGeneratedMesh;
        private UnityEngine.Events.UnityAction dirtyLayoutCallback;
        // 마지막으로 만든 기본 메시(오프셋·색을 입히기 전) 정점·색
        private Vector3[] baseMeshVertices = new Vector3[0];
        private Color32[] baseMeshColors = new Color32[0];
        private bool isReapplyingFromBaseMesh;

        private enum AnimatedMeshReuse
        {
            Regenerate,
            Same,
            Reapply,
        }

        public string PreprocessText(string _text)
        {
            string source = previousTextPreprocessor != null ? previousTextPreprocessor.PreprocessText(_text) : _text;
            ParseSourceText(source ?? string.Empty);
            return cleanTextBuilder.ToString();
        }

        public void PlayRevealBounce(Action _characterAppearedCallback = null)
        {
            if (Application.isPlaying == false)
                return;

            BindReferencesIfNeeded();

            if (tmpText == null)
                return;

            isRevealPlaying = true;
            revealStartTime = Time.time;
            nextRevealCallbackCharacterIndex = 0;
            revealCharacterAppearedCallback = _characterAppearedCallback;
            revealLanguage = FontLocalizer.CurrentLanguage;

            tmpText.ForceMeshUpdate(false, true);
            revealCharacterCount = Mathf.Max(0, tmpText.textInfo.characterCount);

            if (revealCharacterCount == 0)
            {
                isRevealPlaying = false;
                revealCharacterAppearedCallback = null;
                return;
            }

            tmpText.SetVerticesDirty();
        }

        public void StopRevealBounce(bool showImmediately = true)
        {
            isRevealPlaying = false;
            revealCharacterAppearedCallback = null;

            if (tmpText == null)
                return;

            if (showImmediately)
                tmpText.SetVerticesDirty();
        }

        private void Awake()
        {
            BindReferencesIfNeeded();
        }

        private void OnEnable()
        {
            BindReferencesIfNeeded();

            if (tmpText == null)
                return;

            previousTextPreprocessor = ReferenceEquals(tmpText.textPreprocessor, this) ? null : tmpText.textPreprocessor;
            tmpText.textPreprocessor = this;
            tmpText.OnPreRenderText += HandlePreRenderText;
            if (dirtyLayoutCallback == null)
                dirtyLayoutCallback = HandleDirtyLayout;
            hasGeneratedAnimatedMesh = false;
            tmpText.RegisterDirtyLayoutCallback(dirtyLayoutCallback);
            tmpText.SetVerticesDirty();
        }

        private void OnDisable()
        {
            if (tmpText != null)
            {
                tmpText.OnPreRenderText -= HandlePreRenderText;
                if (dirtyLayoutCallback != null)
                    tmpText.UnregisterDirtyLayoutCallback(dirtyLayoutCallback);

                if (ReferenceEquals(tmpText.textPreprocessor, this))
                    tmpText.textPreprocessor = previousTextPreprocessor;

                tmpText.SetVerticesDirty();
            }

            previousTextPreprocessor = null;
            hasGeneratedAnimatedMesh = false;
        }

        private void HandleDirtyLayout()
        {
            layoutDirtySinceGeneratedMesh = true;
        }

        private void OnValidate()
        {
            BindReferencesIfNeeded();

            if (isActiveAndEnabled && tmpText != null)
                tmpText.SetVerticesDirty();
        }

        private void Update()
        {
            EndRevealIfLanguageChanged();

            if ((hasAnimatedStyle == false && isRevealPlaying == false) || tmpText == null)
                return;

            if (Application.isPlaying == false && animateInEditMode == false)
                return;

            if (isRevealPlaying)
            {
                DispatchRevealCharacterCallbacks();

                if (IsRevealComplete())
                {
                    isRevealPlaying = false;
                    revealCharacterAppearedCallback = null;
                }
            }

            // 글자 입력·배율·픽셀 단위가 마지막으로 메시를 만들 때와 그대로면 ForceMeshUpdate가 만들 기본 메시(오프셋·색을 입히기 전)도 같다.
            // 그때는 글자 해석·배치를 다시 하지 않는다. 글자마다 적용할 오프셋·색까지 비트 단위로 같으면 메시가 그대로라 아무것도 안 하고,
            // 다르면 기록해 둔 기본 메시에 같은 함수(HandlePreRenderText)로 오프셋·색을 다시 입혀 정점·색만 올린다.
            AnimatedMeshReuse reuse = GetAnimatedMeshReuse();
            if (AnimatedMeshReuse.Same == reuse)
                return;

            if (AnimatedMeshReuse.Reapply == reuse)
            {
                ReapplyAnimationToBaseMesh();
                return;
            }

            tmpText.ForceMeshUpdate(false, false);

#if UNITY_EDITOR
            if (Application.isPlaying == false)
                SceneView.RepaintAll();
#endif
        }

        private void ParseSourceText(string _source)
        {
            characterStyles.Clear();
            colorStack.Clear();
            cleanTextBuilder.Clear();
            hasAnyStyle = false;
            hasAnimatedStyle = false;

            ColorStyle currentColorStyle = default;
            int shakeDepth = 0;
            int characterShakeDepth = 0;
            int waveDepth = 0;

            int index = 0;
            while (index < _source.Length)
            {
                if (_source[index] == '<')
                {
                    int tagEndIndex = _source.IndexOf('>', index);
                    if (tagEndIndex >= 0)
                    {
                        string tag = _source.Substring(index + 1, tagEndIndex - index - 1);
                        if (HandleTag(tag, ref currentColorStyle, ref shakeDepth, ref characterShakeDepth, ref waveDepth))
                        {
                            index = tagEndIndex + 1;
                            continue;
                        }
                        else
                        {
                            // Standard TextMeshPro rich text tags (<b>, </i>, <size=...>, etc.)
                            // Pass through to cleanTextBuilder for TMP to format, but do not add dummy entries to characterStyles.
                            cleanTextBuilder.Append(_source, index, tagEndIndex - index + 1);

                            // 단, <sprite ...>는 눈에 보이는 글자 하나를 만든다. TMP의 글자 인덱스와 characterStyles 인덱스가
                            // 1:1로 맞아야 하므로 항목을 하나 더한다(색 스타일은 입히지 않아 스프라이트 본래 색이 유지된다).
                            if (IsSpriteTag(tag))
                            {
                                characterStyles.Add(new CharacterStyle
                                {
                                    colorStyle = default,
                                    shake = shakeDepth > 0,
                                    characterShake = characterShakeDepth > 0,
                                    wave = waveDepth > 0
                                });
                            }

                            index = tagEndIndex + 1;
                            continue;
                        }
                    }
                }

                cleanTextBuilder.Append(_source[index]);
                characterStyles.Add(new CharacterStyle
                {
                    colorStyle = currentColorStyle,
                    shake = shakeDepth > 0,
                    characterShake = characterShakeDepth > 0,
                    wave = waveDepth > 0
                });
                index++;
            }
        }

        // <sprite name="..."> / <sprite="Asset" name="..."> / <sprite=3> 형태. 닫는 태그는 없다.
        private static bool IsSpriteTag(string _tag)
        {
            if (string.IsNullOrEmpty(_tag))
                return false;

            string trimmed = _tag.TrimStart();
            return trimmed.StartsWith("sprite", StringComparison.OrdinalIgnoreCase)
                && (trimmed.Length == 6 || trimmed[6] == ' ' || trimmed[6] == '=');
        }

        private bool HandleTag(string _tag, ref ColorStyle _currentColorStyle, ref int _shakeDepth, ref int _characterShakeDepth, ref int _waveDepth)
        {
            if (string.IsNullOrEmpty(_tag))
                return false;

            string trimmedTag = _tag.Trim();
            string upperTag = trimmedTag.ToUpperInvariant();

            if (upperTag.StartsWith("COLOR="))
            {
                colorStack.Push(_currentColorStyle);
                _currentColorStyle = BuildColorStyle(trimmedTag.Substring(6));
                hasAnyStyle |= _currentColorStyle.enabled;
                hasAnimatedStyle |= _currentColorStyle.enabled && _currentColorStyle.colors != null && _currentColorStyle.colors.Length > 1;
                return true;
            }

            if (upperTag == "/COLOR")
            {
                _currentColorStyle = colorStack.Count > 0 ? colorStack.Pop() : default;
                return true;
            }

            if (upperTag == "SHAKE")
            {
                _shakeDepth++;
                hasAnyStyle = true;
                hasAnimatedStyle = true;
                return true;
            }

            if (upperTag == "/SHAKE")
            {
                _shakeDepth = Mathf.Max(0, _shakeDepth - 1);
                return true;
            }

            if (upperTag == "CHAR_SHAKE")
            {
                _characterShakeDepth++;
                hasAnyStyle = true;
                hasAnimatedStyle = true;
                return true;
            }

            if (upperTag == "/CHAR_SHAKE")
            {
                _characterShakeDepth = Mathf.Max(0, _characterShakeDepth - 1);
                return true;
            }

            if (upperTag == "WAVE")
            {
                _waveDepth++;
                hasAnyStyle = true;
                hasAnimatedStyle = true;
                return true;
            }

            if (upperTag == "/WAVE")
            {
                _waveDepth = Mathf.Max(0, _waveDepth - 1);
                return true;
            }

            return false;
        }

        private ColorStyle BuildColorStyle(string _value)
        {
            string[] colorTexts = _value.Split(',');
            List<Color32> colors = new List<Color32>(MaxColorCount);

            for (int i = 0; i < colorTexts.Length && colors.Count < MaxColorCount; i++)
            {
                if (TryParseColor(colorTexts[i], out Color32 color))
                    colors.Add(color);
            }

            if (colors.Count == 0)
                return default;

            return new ColorStyle
            {
                enabled = true,
                colors = colors.ToArray()
            };
        }

        private bool TryParseColor(string _text, out Color32 _color)
        {
            _color = Color.white;

            if (string.IsNullOrEmpty(_text))
                return false;

            string colorText = _text.Trim();
            if (colorText.StartsWith("#"))
                colorText = colorText.Substring(1);

            if (colorText.Length == 6)
                colorText += "FF";

            if (colorText.Length != 8)
                return false;

            if (uint.TryParse(colorText, System.Globalization.NumberStyles.HexNumber, null, out uint rgba) == false)
                return false;

            _color = new Color32(
                (byte)((rgba >> 24) & 0xFF),
                (byte)((rgba >> 16) & 0xFF),
                (byte)((rgba >> 8) & 0xFF),
                (byte)(rgba & 0xFF));
            return true;
        }

        /// <summary>
        /// 등장 연출 도중 언어가 바뀌었으면 연출을 끝내고 새 문구를 그대로 보여준다.
        ///
        /// 연출은 시작 시점의 글자 수로 글자별 시작 시간을 잡아두기 때문에, 언어 변경으로 문구가
        /// 바뀐 채 이어가면 새 문구의 글자들이 엉뚱한 타이밍에 나타나거나 연출이 일찍 끝나 뒷글자가
        /// 한꺼번에 튀어나온다. 특히 일시정지(timeScale = 0) 중에는 Time.time이 멈춰 있어, 반쯤
        /// 찌그러지거나 투명한 글자가 재개할 때까지 그대로 남는다.
        ///
        /// "문구가 바뀌면"이 아니라 "언어가 바뀌면"으로 판별하는 이유: 결과창 처치 수처럼 등장 연출과
        /// 숫자 카운트업이 동시에 돌며 문구를 계속 바꾸는 UI가 있어, 문구 변경으로 판별하면 평소에도
        /// 연출이 시작하자마자 끊긴다.
        ///
        /// 메시 생성 도중(HandlePreRenderText)에도 불리므로 플래그만 내린다. 이어서 그리는 메시가 곧
        /// 원래 모습이 되고, 그 경로를 타지 않는 경우(Update)에는 다시 그리도록 표시한다.
        /// </summary>
        private void EndRevealIfLanguageChanged(bool _isRebuildingMesh = false)
        {
            if (false == isRevealPlaying || FontLocalizer.CurrentLanguage == revealLanguage)
                return;

            isRevealPlaying = false;
            revealCharacterAppearedCallback = null;

            if (false == _isRebuildingMesh && tmpText != null)
                tmpText.SetVerticesDirty();
        }

        private void HandlePreRenderText(TMP_TextInfo _textInfo)
        {
            EndRevealIfLanguageChanged(true);
            hasGeneratedAnimatedMesh = false;

            if (hasAnyStyle == false && isRevealPlaying == false || _textInfo == null)
                return;

            float time = Application.isPlaying ? Time.time : Time.realtimeSinceStartup;
            float pixelStep = true == snapToReferencePixel ? GetReferencePixelStep() : 0f;
            BeginGeneratedMeshRecord(_textInfo, pixelStep);

            for (int i = 0; i < _textInfo.characterCount; i++)
            {
                bool hasStyle = i < characterStyles.Count;

                // TMP_CharacterInfo / TMP_MeshInfo는 큰 구조체라 값으로 복사하지 않고 참조로 읽는다.
                ref TMP_CharacterInfo characterInfo = ref _textInfo.characterInfo[i];
                if (false == characterInfo.isVisible)
                    continue;

                int materialIndex = characterInfo.materialReferenceIndex;
                int vertexIndex = characterInfo.vertexIndex;
                if (0 > materialIndex || materialIndex >= _textInfo.meshInfo.Length)
                    continue;

                ref TMP_MeshInfo meshInfo = ref _textInfo.meshInfo[materialIndex];
                if (null == meshInfo.vertices || null == meshInfo.colors32 || vertexIndex + 3 >= meshInfo.vertices.Length)
                    continue;

                CharacterStyle style = hasStyle ? characterStyles[i] : default;
                Vector3 offset = hasStyle ? GetCharacterOffset(i, time, style) : Vector3.zero;
                if (0f < pixelStep)
                    offset = SnapOffsetToStep(offset, pixelStep);
                Color32 color = hasStyle ? GetCharacterColor(time, style) : Color.white;
                generatedOffsets[i] = offset;
                generatedColors[i] = color;

                for (int j = 0; j < 4; j++)
                {
                    meshInfo.vertices[vertexIndex + j] += offset;

                    if (hasStyle && style.colorStyle.enabled)
                        meshInfo.colors32[vertexIndex + j] = color;
                }

                if (true == isRevealPlaying)
                    ApplyRevealBounce(in characterInfo, in meshInfo, vertexIndex, i, time);
            }
        }

        // 마지막으로 만든 메시의 입력(글자 정보·배율·픽셀 단위·글자별 오프셋과 색)을 기록한다.
        // 등장 연출이 도는 동안 만든 메시는 시간에 따라 알파·크기가 바뀌므로 생략 대상에서 뺀다.
        private void BeginGeneratedMeshRecord(TMP_TextInfo _textInfo, float _pixelStep)
        {
            int characterCount = _textInfo.characterCount;
            if (generatedOffsets.Length < characterCount)
            {
                int capacity = Mathf.Max(characterCount, generatedOffsets.Length * 2);
                generatedOffsets = new Vector3[capacity];
                generatedColors = new Color32[capacity];
            }

            generatedTextInfo = _textInfo;
            generatedCharacterCount = characterCount;
            generatedPixelStep = _pixelStep;
            generatedLossyScale = tmpText.transform.lossyScale;
            layoutDirtySinceGeneratedMesh = false;
            // 보조 메시(대체 폰트 등)가 있으면 TMP가 메시를 만들 때마다 보조 메시 색·레이캐스트·마스크를 맞추고,
            // 정점 정렬 순서가 기본이 아니면 오프셋을 입힌 뒤 정점을 다시 정렬하므로 둘 다 재사용 대상에서 뺀다.
            // 메시 수정 컴포넌트(UIEffect 등)가 붙어 있어도 뺀다(HasMeshModifier 참고).
            hasGeneratedAnimatedMesh = Application.isPlaying &&
                                       false == isRevealPlaying &&
                                       false == HasMeshModifier() &&
                                       _textInfo.materialCount <= 1 &&
                                       tmpText.geometrySortingOrder == VertexSortingOrder.Normal &&
                                       _textInfo.meshInfo != null &&
                                       0 < _textInfo.meshInfo.Length &&
                                       null != _textInfo.meshInfo[0].vertices &&
                                       null != _textInfo.meshInfo[0].colors32;

            // 다시 입히는 중이 아니면 막 만든 기본 메시(오프셋·색을 입히기 전)를 기록한다.
            if (hasGeneratedAnimatedMesh && false == isReapplyingFromBaseMesh)
            {
                ref TMP_MeshInfo meshInfo = ref _textInfo.meshInfo[0];
                int vertexLength = meshInfo.vertices.Length;
                int colorLength = meshInfo.colors32.Length;
                if (baseMeshVertices.Length != vertexLength)
                    baseMeshVertices = new Vector3[vertexLength];
                if (baseMeshColors.Length != colorLength)
                    baseMeshColors = new Color32[colorLength];

                Array.Copy(meshInfo.vertices, baseMeshVertices, vertexLength);
                Array.Copy(meshInfo.colors32, baseMeshColors, colorLength);
            }
        }

        private void ReapplyAnimationToBaseMesh()
        {
            TMP_TextInfo textInfo = tmpText.textInfo;
            ref TMP_MeshInfo meshInfo = ref textInfo.meshInfo[0];
            Array.Copy(baseMeshVertices, meshInfo.vertices, baseMeshVertices.Length);
            Array.Copy(baseMeshColors, meshInfo.colors32, baseMeshColors.Length);

            isReapplyingFromBaseMesh = true;
            HandlePreRenderText(textInfo);
            isReapplyingFromBaseMesh = false;

            // 글자 메시 생성 끝에서 올리는 것과 같은 정점·색 배열을 올린다(UV는 그대로라 메시에 남아 있는 값과 같다).
            tmpText.UpdateVertexData(TMP_VertexDataUpdateFlags.Vertices | TMP_VertexDataUpdateFlags.Colors32);
        }

        // 지금 ForceMeshUpdate를 하면 나올 메시를 기록으로 만들 수 있는지 본다.
        // 글자·폰트·크기 등 메시 입력이 바뀌면 TMP가 havePropertiesChanged(또는 레이아웃 더티)를 세우므로 그때는 항상 다시 만든다.
        // 그 밖에는 HandlePreRenderText와 같은 함수·같은 입력으로 글자별 오프셋·색을 구해 기록과 비트 단위로 비교한다.
        private AnimatedMeshReuse GetAnimatedMeshReuse()
        {
            if (false == hasGeneratedAnimatedMesh || false == Application.isPlaying || isRevealPlaying)
                return AnimatedMeshReuse.Regenerate;

            if (tmpText.havePropertiesChanged || layoutDirtySinceGeneratedMesh)
                return AnimatedMeshReuse.Regenerate;

            if (tmpText.geometrySortingOrder != VertexSortingOrder.Normal)
                return AnimatedMeshReuse.Regenerate;

            if (HasMeshModifier())
                return AnimatedMeshReuse.Regenerate;

            TMP_TextInfo textInfo = tmpText.textInfo;
            if (false == ReferenceEquals(textInfo, generatedTextInfo) ||
                textInfo.characterCount != generatedCharacterCount ||
                textInfo.materialCount > 1 ||
                textInfo.meshInfo == null || 0 == textInfo.meshInfo.Length)
                return AnimatedMeshReuse.Regenerate;

            ref TMP_MeshInfo baseMeshInfo = ref textInfo.meshInfo[0];
            if (null == baseMeshInfo.vertices || null == baseMeshInfo.colors32 ||
                baseMeshInfo.vertices.Length != baseMeshVertices.Length ||
                baseMeshInfo.colors32.Length != baseMeshColors.Length)
                return AnimatedMeshReuse.Regenerate;

            Vector3 lossyScale = tmpText.transform.lossyScale;
            if (false == IsSameBits(lossyScale.x, generatedLossyScale.x) ||
                false == IsSameBits(lossyScale.y, generatedLossyScale.y) ||
                false == IsSameBits(lossyScale.z, generatedLossyScale.z))
                return AnimatedMeshReuse.Regenerate;

            float pixelStep = true == snapToReferencePixel ? GetReferencePixelStep() : 0f;
            if (false == IsSameBits(pixelStep, generatedPixelStep))
                return AnimatedMeshReuse.Regenerate;

            float time = Time.time;
            int styleCount = Mathf.Min(textInfo.characterCount, characterStyles.Count);
            for (int i = 0; i < styleCount; i++)
            {
                ref TMP_CharacterInfo characterInfo = ref textInfo.characterInfo[i];
                if (false == characterInfo.isVisible)
                    continue;

                int materialIndex = characterInfo.materialReferenceIndex;
                int vertexIndex = characterInfo.vertexIndex;
                if (0 > materialIndex || materialIndex >= textInfo.meshInfo.Length)
                    continue;

                ref TMP_MeshInfo meshInfo = ref textInfo.meshInfo[materialIndex];
                if (null == meshInfo.vertices || null == meshInfo.colors32 || vertexIndex + 3 >= meshInfo.vertices.Length)
                    continue;

                CharacterStyle style = characterStyles[i];
                Vector3 offset = GetCharacterOffset(i, time, style);
                if (0f < pixelStep)
                    offset = SnapOffsetToStep(offset, pixelStep);

                Vector3 generatedOffset = generatedOffsets[i];
                if (false == IsSameBits(offset.x, generatedOffset.x) ||
                    false == IsSameBits(offset.y, generatedOffset.y) ||
                    false == IsSameBits(offset.z, generatedOffset.z))
                    return AnimatedMeshReuse.Reapply;

                if (style.colorStyle.enabled)
                {
                    Color32 color = GetCharacterColor(time, style);
                    Color32 generatedColor = generatedColors[i];
                    if (color.r != generatedColor.r || color.g != generatedColor.g ||
                        color.b != generatedColor.b || color.a != generatedColor.a)
                        return AnimatedMeshReuse.Reapply;
                }
            }

            return AnimatedMeshReuse.Same;
        }

        // 메시 수정 컴포넌트(UIEffect 등)는 TMP가 메시를 새로 만들 때 나오는 TEXT_CHANGED_EVENT를 받아 자기가 고친 메시를
        // canvasRenderer에 따로 올린다. 기록한 기본 메시에 다시 입혀 올리는 경로(UpdateVertexData)는 이 이벤트가 없어 TMP 원본
        // 메시로 덮어써지고, UIEffect 셰이더로 그 원본을 그리면 글자가 아예 안 보인다(오프닝 대사가 등장 직후 사라짐).
        // 그래서 하나라도 붙어 있으면 켜짐 여부와 상관없이 재사용하지 않고 매번 다시 만든다(UIEffect 쪽도 켜짐 여부를 보지 않고 끼어든다).
        private bool HasMeshModifier()
        {
            return tmpText.TryGetComponent<UnityEngine.UI.IMeshModifier>(out _);
        }

        private static bool IsSameBits(float _a, float _b)
        {
            return BitConverter.SingleToInt32Bits(_a) == BitConverter.SingleToInt32Bits(_b);
        }

        private void ApplyRevealBounce(in TMP_CharacterInfo characterInfo, in TMP_MeshInfo meshInfo, int vertexIndex, int characterIndex, float time)
        {
            float characterStartTime = revealStartTime + GetRevealInterval() * characterIndex;
            float elapsed = time - characterStartTime;

            if (elapsed < 0f)
            {
                SetCharacterAlpha(in meshInfo, vertexIndex, 0f);
                return;
            }

            float progress = revealCharacterDuration <= 0f ? 1f : Mathf.Clamp01(elapsed / revealCharacterDuration);
            float scaleProgress = Mathf.Clamp01(revealScaleCurve.Evaluate(progress));
            float alphaProgress = Mathf.Clamp01(revealAlphaCurve.Evaluate(progress));
            Vector2 scale = Vector2.Lerp(revealStartScale, Vector2.one, scaleProgress);

            Vector3 center = (characterInfo.bottomLeft + characterInfo.topRight) * 0.5f;
            for (int i = 0; i < 4; i++)
            {
                int currentVertexIndex = vertexIndex + i;
                Vector3 vertex = meshInfo.vertices[currentVertexIndex];
                vertex -= center;
                vertex.x *= scale.x;
                vertex.y *= scale.y;
                meshInfo.vertices[currentVertexIndex] = vertex + center;
            }

            SetCharacterAlpha(in meshInfo, vertexIndex, alphaProgress);
        }

        private void SetCharacterAlpha(in TMP_MeshInfo meshInfo, int vertexIndex, float alpha)
        {
            byte alphaByte = (byte)Mathf.RoundToInt(Mathf.Clamp01(alpha) * 255f);

            for (int i = 0; i < 4; i++)
            {
                Color32 color = meshInfo.colors32[vertexIndex + i];
                color.a = alphaByte;
                meshInfo.colors32[vertexIndex + i] = color;
            }
        }

        private bool IsRevealComplete()
        {
            if (revealCharacterCount <= 0)
                return true;

            float lastCharacterStartTime = revealStartTime + GetRevealInterval() * (revealCharacterCount - 1);
            return Time.time >= lastCharacterStartTime + revealCharacterDuration;
        }

        private void DispatchRevealCharacterCallbacks()
        {
            if (revealCharacterAppearedCallback == null || tmpText == null)
                return;

            float revealInterval = GetRevealInterval();
            while (nextRevealCallbackCharacterIndex < revealCharacterCount)
            {
                int characterIndex = nextRevealCallbackCharacterIndex;
                float characterStartTime = revealStartTime + (revealInterval * characterIndex);
                if (Time.time < characterStartTime)
                    break;

                nextRevealCallbackCharacterIndex++;

                if (characterIndex >= tmpText.textInfo.characterCount ||
                    tmpText.textInfo.characterInfo[characterIndex].isVisible == false)
                {
                    continue;
                }

                revealCharacterAppearedCallback.Invoke();
            }
        }

        private float GetRevealInterval()
        {
            if (revealCharacterCount <= 0 || revealTotalDuration <= 0f)
                return 0f;

            return revealTotalDuration / revealCharacterCount;
        }

        private Vector3 GetCharacterOffset(int _characterIndex, float _time, CharacterStyle _style)
        {
            Vector3 offset = Vector3.zero;

            if (_style.wave)
                offset.y += Mathf.Sin((_time * waveFrequency) + (_characterIndex * waveCharacterOffset)) * waveAmplitude;

            if (_style.shake)
            {
                const float seed = 13.73f;
                offset.x += Mathf.Sin((_time * shakeFrequency) + seed) * shakeAmplitude;
                offset.y += Mathf.Cos((_time * shakeFrequency * 1.17f) + seed) * shakeAmplitude;
            }

            if (_style.characterShake)
            {
                float seed = (_characterIndex + 1) * 37.719f;
                float xPhase = Mathf.Repeat(seed * 0.754f, 97.0f);
                float yPhase = Mathf.Repeat(seed * 1.327f, 113.0f);
                float xFrequency = shakeFrequency * Mathf.Lerp(0.78f, 1.35f, GetStable01(seed));
                float yFrequency = shakeFrequency * Mathf.Lerp(0.84f, 1.42f, GetStable01(seed + 17.0f));
                float amplitude = shakeAmplitude * Mathf.Lerp(0.65f, 1.25f, GetStable01(seed + 31.0f));

                offset.x += Mathf.Sin((_time * xFrequency) + xPhase) * amplitude;
                offset.y += Mathf.Cos((_time * yFrequency) + yPhase) * amplitude;
            }

            return offset;
        }

        /// <summary>
        /// 360p 기준 1픽셀이 이 텍스트의 로컬 좌표(정점 단위)로 얼마인지 돌려준다.
        ///
        /// 스크린 캔버스는 PixelPerfectCanvasScaleApplier가 정수 배율로 고정하고, 월드 캔버스는 스케일이 1/32(PPU 32)라서
        /// 어느 쪽이든 캔버스 1유닛이 360p 기준 1픽셀이다. 텍스트와 루트 캔버스 사이의 중간 스케일(텍스트를 키운 경우 등)은
        /// lossyScale 비율로 환산한다. 캔버스를 못 찾으면 로컬 1유닛을 1픽셀로 본다.
        /// </summary>
        private float GetReferencePixelStep()
        {
            Canvas canvas = tmpText.canvas;
            if (null == canvas)
                return 1.0f;

            float canvasScale = canvas.rootCanvas.transform.lossyScale.x;
            float textScale = tmpText.transform.lossyScale.x;
            if (0.0f >= canvasScale || 0.0f >= textScale)
                return 1.0f;

            return canvasScale / textScale;
        }

        private static Vector3 SnapOffsetToStep(Vector3 _offset, float _step)
        {
            _offset.x = Mathf.Round(_offset.x / _step) * _step;
            _offset.y = Mathf.Round(_offset.y / _step) * _step;
            return _offset;
        }

        private float GetStable01(float _seed)
        {
            return Mathf.Repeat(Mathf.Sin(_seed * 12.9898f) * 43758.5453f, 1.0f);
        }

        private Color32 GetCharacterColor(float _time, CharacterStyle _style)
        {
            if (!_style.colorStyle.enabled)
                return Color.white;

            return EvaluateColorCycle(_style.colorStyle.colors, _time, colorCycleDuration);
        }

        internal static Color32 EvaluateColorCycle(Color32[] colors, float time, float duration)
        {
            if (colors == null || colors.Length == 0)
                return Color.white;

            if (colors.Length == 1 || duration <= 0f)
                return colors[0];

            float progress = Mathf.Repeat(time / duration, 1f);
            float scaledProgress = progress * colors.Length;
            int startIndex = Mathf.FloorToInt(scaledProgress) % colors.Length;
            int endIndex = (startIndex + 1) % colors.Length;
            float lerp = scaledProgress - Mathf.Floor(scaledProgress);

            return Color32.Lerp(colors[startIndex], colors[endIndex], lerp);
        }

        private void BindReferencesIfNeeded()
        {
            if (tmpText == null)
                tmpText = GetComponent<TMP_Text>();
        }
    }
}
