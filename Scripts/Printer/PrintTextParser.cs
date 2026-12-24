using System;
using System.Collections.Generic;
using System.Text;

namespace KCoreKit
{
    // 화면에 글자 하나(또는 스프라이트 하나)로 나타날 요소.
    public readonly struct PrintElement
    {
        public const char SpriteCharacter = '\uFFFC';

        // PrintText.text 안에서의 시작 위치. TMP_CharacterInfo.index 와 같은 기준이다.
        public readonly int index;
        public readonly char value;

        // 이 요소를 감싸는 가장 안쪽 스타일 이름. 없으면 null.
        public readonly string styleName;

        // <color>, <#RRGGBB>, <gradient> 안에 있어서 스타일 색 대신 태그 색을 써야 하는지 여부.
        public readonly bool hasColorTag;

        public PrintElement(int index, char value, string styleName, bool hasColorTag)
        {
            this.index = index;
            this.value = value;
            this.styleName = styleName;
            this.hasColorTag = hasColorTag;
        }
    }

    public sealed class PrintText
    {
        // PrintStyle 태그만 제거된 문자열. TMP 리치텍스트 태그는 그대로 남아 있다.
        public readonly string text;
        public readonly IReadOnlyList<PrintElement> elements;

        public PrintText(string text, IReadOnlyList<PrintElement> elements)
        {
            this.text = text;
            this.elements = elements;
        }
    }

    // PrintStyle 태그(<event>...</event>)를 해석하고 TMP 리치텍스트 태그는 TMP 에 넘긴다.
    // 문자열을 앞에서부터 한 번만 읽으므로, 짝이 맞지 않는 태그가 있어도 처리 시간이 길어지지 않는다.
    public static class PrintTextParser
    {
        private static readonly HashSet<string> TmpTagNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "a", "action", "align", "allcaps", "alpha", "b", "br", "color", "cr", "cspace", "duospace", "font",
            "font-weight", "gradient", "i", "indent", "line-height", "line-indent", "link", "lowercase", "margin",
            "margin-left", "margin-right", "mark", "material", "mspace", "nbsp", "nobr", "noparse", "page", "pos",
            "rotate", "s", "scale", "shy", "size", "smallcaps", "space", "sprite", "style", "sub", "sup", "table",
            "td", "th", "tr", "u", "uppercase", "voffset", "width", "zwj", "zwsp"
        };

        public static PrintText Parse(string source, Func<string, bool> isStyleName)
        {
            source ??= string.Empty;

            var builder = new StringBuilder(source.Length);
            var elements = new List<PrintElement>(source.Length);
            var styleStack = new List<string>();
            var colorDepth = 0;
            var isNoParse = false;

            var i = 0;
            while (i < source.Length)
            {
                if (source[i] == '<' && TryReadTag(source, i, out var end))
                {
                    var content = source.Substring(i + 1, end - i - 1);
                    var isClosing = content[0] == '/';
                    var name = isClosing ? content.Substring(1) : content;

                    if (!isNoParse && isStyleName(name))
                    {
                        if (!isClosing)
                        {
                            styleStack.Add(name);
                        }
                        else
                        {
                            var openIndex = styleStack.LastIndexOf(name);
                            if (openIndex >= 0)
                            {
                                styleStack.RemoveAt(openIndex);
                            }
                        }

                        i = end + 1;
                        continue;
                    }

                    var tagName = GetTmpTagName(name);
                    if (tagName != null && (!isNoParse || (isClosing && tagName == "noparse")))
                    {
                        switch (tagName)
                        {
                            case "noparse":
                                isNoParse = !isClosing;
                                break;
                            case "color":
                            case "gradient":
                                colorDepth = isClosing ? Math.Max(0, colorDepth - 1) : colorDepth + 1;
                                break;
                            case "sprite" when !isClosing:
                                elements.Add(new PrintElement(builder.Length, PrintElement.SpriteCharacter,
                                    CurrentStyle(styleStack), colorDepth > 0));
                                break;
                        }

                        builder.Append(source, i, end - i + 1);
                        i = end + 1;
                        continue;
                    }
                }

                // 서로게이트 쌍(이모지 등)은 화면에서 한 글자이므로 요소도 하나만 만든다.
                elements.Add(new PrintElement(builder.Length, source[i], CurrentStyle(styleStack), colorDepth > 0));
                var length = i + 1 < source.Length && char.IsSurrogatePair(source[i], source[i + 1]) ? 2 : 1;
                builder.Append(source, i, length);
                i += length;
            }

            return new PrintText(builder.ToString(), elements);
        }

        private static string CurrentStyle(List<string> styleStack)
        {
            return styleStack.Count > 0 ? styleStack[styleStack.Count - 1] : null;
        }

        // start 의 '<' 와 짝이 되는 '>' 를 찾는다. 중간에 다른 '<' 가 나오면 태그가 아니라 일반 글자다.
        private static bool TryReadTag(string source, int start, out int end)
        {
            end = -1;
            var next = source.IndexOfAny(TagBoundaries, start + 1);
            if (next < 0 || source[next] != '>' || next == start + 1)
            {
                return false;
            }

            end = next;
            return true;
        }

        private static readonly char[] TagBoundaries = { '<', '>' };

        // TMP 태그면 소문자 이름을, 아니면 null 을 돌려준다. <#RRGGBB> 는 color 로 취급한다.
        private static string GetTmpTagName(string content)
        {
            if (content.StartsWith("#", StringComparison.Ordinal))
            {
                return "color";
            }

            var length = 0;
            while (length < content.Length && (char.IsLetterOrDigit(content[length]) || content[length] == '-'))
            {
                length++;
            }

            var name = content.Substring(0, length);
            return TmpTagNames.Contains(name) ? name.ToLowerInvariant() : null;
        }
    }
}
