using System;
using DG.Tweening;
using TMPro;
using UnityEngine;

namespace KCoreKit
{
    [RequireComponent(typeof(TextMeshProUGUI))]
    public class Printer : MonoBehaviour
    {
        private Letter[] _letters;

        // TMP_CharacterInfo.index(원문 위치) → _letters 인덱스. 태그 위치에는 바로 앞 글자의 인덱스가 들어 있다.
        private int[] _letterIndexBySource;
        private Sequence _appearSequence;
        private TMP_Text _textComponent;
        private bool _isPlaying;
        private float _speed = 1f;

        // 모든 Printer 의 글자 등장 속도에 곱해지는 전역 배율 (1 = 기본, 2 = 두 배 빠르게).
        // 텍스트 속도 같은 사용자 설정을 호스트 프로젝트가 SetGlobalSpeedMultiplier 로 밀어 넣는다.
        public static float GlobalSpeedMultiplier { get; private set; } = 1f;
        public static event Action OnGlobalSpeedChanged;

        public static void SetGlobalSpeedMultiplier(float value)
        {
            if (value <= 0f)
            {
                Debug.LogWarning($"{nameof(Printer)}.{nameof(SetGlobalSpeedMultiplier)} value must be greater than 0 (was {value}). Using 1.");
                value = 1f;
            }

            GlobalSpeedMultiplier = value;
            OnGlobalSpeedChanged?.Invoke();
        }

        // LateUpdate 에서 매 프레임 수십 번 접근하므로 GetComponent 결과를 캐싱한다.
        // Awake 가 아니라 지연 초기화인 이유는 에디터에서 Setup 을 직접 호출하는
        // PrinterTester 같은 사용처가 있기 때문이다.
        private TMP_Text textComponent
        {
            get
            {
                if (_textComponent == null)
                {
                    _textComponent = GetComponent<TMP_Text>();
                }

                return _textComponent;
            }
        }

     
        public void Setup(string text, TMP_FontAsset font = null)
        {
            // 이전 Setup 이 만들어둔 것들을 먼저 정리한다.
            // appear 시퀀스는 SetAutoKill(false) 라 Kill 하지 않으면 DOTween 활성 목록에
            // 계속 남고, letter 의 반복 트윈은 SetLoops(-1) 이라 스스로 끝나지 않는다.
            // _letters 를 새로 만들기 전에 호출해야 예전 letter 의 반복 트윈까지 해제된다.
            Stop();

            if (font)
            {
                textComponent.font = font;
            }
            
            var printText = PrintTextParser.Parse(text, name => PrinterManager.FindDialogStyle(name) != null);
            _letters = GenerateLetters(printText);
            _letterIndexBySource = GenerateLetterIndices(printText);
            textComponent.text = printText.text;

            _appearSequence = GenerateAppearSequence(_letters);
        }


        // speed 는 이번 출력의 속도 배율이다 (1 = PrintStyle 에 정의된 기본 속도). 실제 속도는 speed × GlobalSpeedMultiplier.
        // 글자 등장 연출(appear)에만 적용되고, 등장 이후의 반복 연출(repeat)은 영향을 받지 않는다.
        public Tween Print(float delay = 0, TweenCallback callback = null, float speed = 1f)
        {
            if (_appearSequence == null)
            {
                Debug.LogWarning($"{nameof(Printer)}.{nameof(Print)} called before {nameof(Setup)}.", this);
                return DOTween.Sequence().Play();
            }

            if (speed <= 0f)
            {
                Debug.LogWarning($"{nameof(Printer)}.{nameof(Print)} speed must be greater than 0 (was {speed}). Using 1.", this);
                speed = 1f;
            }

            _speed = speed;
            ApplyTimeScale();

            if (_isPlaying)
            {
                // 이미 재생 중이면 진행 중인 시퀀스를 그대로 돌려준다.
                // 호출부의 WaitForCompletion() 이 깨지지 않도록 null 을 반환하지 않는다.
                return _appearSequence;
            }

            _isPlaying = true;
            _appearSequence.OnComplete(() =>
            {
                _isPlaying = false;
                callback?.Invoke();
            });

            // DOTween 은 delay 도 timeScale 이 적용된 시간으로 소모하므로,
            // 실제 대기 시간이 속도와 무관하게 delay 초가 되도록 미리 곱해 둔다.
            return _appearSequence.SetDelay(delay * _appearSequence.timeScale).Play();
        }

        private void OnEnable()
        {
            OnGlobalSpeedChanged += ApplyTimeScale;
            ApplyTimeScale();
        }

        private void OnDisable()
        {
            OnGlobalSpeedChanged -= ApplyTimeScale;
        }

        private void OnDestroy()
        {
            Stop();
        }

        // 출력 도중 전역 배율(설정)이 바뀌어도 진행 중인 등장 연출에 바로 반영되도록 timeScale 로 처리한다.
        private void ApplyTimeScale()
        {
            // Stop() 으로 Kill 된 시퀀스는 건드리지 않는다.
            if (_appearSequence == null || !_appearSequence.IsActive())
            {
                return;
            }

            _appearSequence.timeScale = _speed * GlobalSpeedMultiplier;
        }

        public void Stop()
        {
            if (_appearSequence != null)
            {
                _appearSequence.Kill();
                _appearSequence = null;
            }

            if (_letters != null)
            {
                foreach (var letter in _letters)
                {
                    letter.KillRepeatTween();
                }
            }

            _isPlaying = false;
            //_textComponent.text = "";
        }


        public Sequence GenerateAppearSequence(Letter[] letters)
        {
            var sequence = DOTween.Sequence().Pause().SetAutoKill(false);
            
            foreach (var letter in letters)
            {
                sequence.Append(letter.AppearSequence().AppendCallback(() => { letter.RepeatSequence(); }));
            }

            return sequence;
        }

        private Letter[] GenerateLetters(PrintText printText)
        {
            var letters = new Letter[printText.elements.Count];
            for (var i = 0; i < letters.Length; i++)
            {
                var element = printText.elements[i];
                var style = element.styleName != null
                    ? PrinterManager.FindDialogStyle(element.styleName)
                    : PrinterManager.defaultStyle;
                letters[i] = new Letter(element.value, style, textComponent.color, element.hasColorTag);
            }

            return letters;
        }

        private static int[] GenerateLetterIndices(PrintText printText)
        {
            var indices = new int[printText.text.Length];
            var letterIndex = 0;
            for (var i = 0; i < indices.Length; i++)
            {
                while (letterIndex + 1 < printText.elements.Count && printText.elements[letterIndex + 1].index <= i)
                {
                    letterIndex++;
                }

                indices[i] = letterIndex;
            }

            return indices;
        }

        private void LateUpdate()
        {
            if (_letters == null || _letters.Length == 0)
            {
                return;
            }

            // 매 프레임 원본 메시를 다시 만든 뒤 글자별 연출을 얹는다.
            textComponent.ForceMeshUpdate();

            var textInfo = textComponent.textInfo;
            Color32 baseColor = textComponent.color;

            for (var i = 0; i < textInfo.characterCount; i++)
            {
                var characterInfo = textInfo.characterInfo[i];
                if (!characterInfo.isVisible)
                {
                    continue;
                }

                var sourceIndex = Mathf.Clamp(characterInfo.index, 0, _letterIndexBySource.Length - 1);
                var letter = _letters[_letterIndexBySource[sourceIndex]];

                // 스프라이트처럼 다른 머티리얼을 쓰는 글자는 별도 메시에 들어 있다.
                var meshInfo = textInfo.meshInfo[characterInfo.materialReferenceIndex];
                ApplyTransform(meshInfo.vertices, characterInfo.vertexIndex, letter, i);
                ApplyColor(meshInfo.colors32, characterInfo, letter, baseColor);
            }

            textComponent.UpdateVertexData(TMP_VertexDataUpdateFlags.Vertices | TMP_VertexDataUpdateFlags.Colors32);
        }

        private static void ApplyTransform(Vector3[] vertices, int vertexIndex, Letter letter, int characterIndex)
        {
            var halfHeight = Vector3.Distance(vertices[vertexIndex], vertices[vertexIndex + 1]) / 2;
            var halfWidth = Vector3.Distance(vertices[vertexIndex + 1], vertices[vertexIndex + 2]) / 2;

            var center = new Vector3((letter.scale.x - 1) * characterIndex, (letter.scale.y - 1) * characterIndex, 0);
            for (var i = 0; i < 4; i++)
            {
                center += vertices[vertexIndex + i];
            }

            center = center / 4 + letter.position;

            var rotation = Quaternion.Euler(letter.rotation);
            var x = halfWidth * letter.scale.x;
            var y = halfHeight * letter.scale.y;
            vertices[vertexIndex] = center + rotation * new Vector3(-x, -y, 0);
            vertices[vertexIndex + 1] = center + rotation * new Vector3(-x, y, 0);
            vertices[vertexIndex + 2] = center + rotation * new Vector3(x, y, 0);
            vertices[vertexIndex + 3] = center + rotation * new Vector3(x, -y, 0);
        }

        // 일반 글자는 스타일 색을 쓰고, 색 태그 안의 글자와 스프라이트는 TMP 가 정한 색에 연출의 투명도만 곱한다.
        private static void ApplyColor(Color32[] colors, TMP_CharacterInfo characterInfo, Letter letter, Color32 baseColor)
        {
            var keepsOwnColor = letter.hasColorTag || characterInfo.elementType == TMP_TextElementType.Sprite;

            // <alpha>, <color=#RRGGBBAA> 로 지정한 투명도. 지정하지 않았으면 컴포넌트 색의 알파와 같다.
            var tagAlpha = characterInfo.color.a == baseColor.a ? 1f : characterInfo.color.a / 255f;
            var alpha = (byte)Mathf.RoundToInt(Mathf.Clamp01(letter.color.a * tagAlpha) * 255f);

            for (var i = 0; i < 4; i++)
            {
                var color = keepsOwnColor ? colors[characterInfo.vertexIndex + i] : (Color32)letter.color;
                color.a = alpha;
                colors[characterInfo.vertexIndex + i] = color;
            }
        }

        public bool IsPlaying()
        {
            return _isPlaying;
        }
    }
}