using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace OverCleaning
{
    /// <summary>
    /// 글자를 획순대로 나눈 펜 경로로 바꾼다. 좌표는 외부 글꼴이나 데이터 없이 직접 정했다.
    /// 화면에 보이는 모양은 글꼴이 정하고, 이 경로는 쓰는 순서를 알려 준다.
    /// 획은 " | "로, 점은 공백으로 나눈다. 점은 부드러운 곡선으로 잇고, !가 붙은 점에서는 꺾는다.
    /// 글자 높이는 0(위)~100(밑줄)이고 아래로 갈수록 커진다.
    /// </summary>
    public static class HandwritingStrokes
    {
        private const float LetterGap = 20f;
        private const float SpaceWidth = 40f;
        private const int StepsPerCurve = 8;
        private const string UnknownCharacter = "0,60 12,44 24,60 36,76 48,60";

        private const string Initials = "ㄱㄲㄴㄷㄸㄹㅁㅂㅃㅅㅆㅇㅈㅉㅊㅋㅌㅍㅎ";
        private const string Vowels = "ㅏㅐㅑㅒㅓㅔㅕㅖㅗㅘㅙㅚㅛㅜㅝㅞㅟㅠㅡㅢㅣ";
        private const string Finals = " ㄱㄲㄳㄴㄵㄶㄷㄹㄺㄻㄼㄽㄾㄿㅀㅁㅂㅄㅅㅆㅇㅈㅊㅋㅌㅍㅎ";
        private const string HorizontalVowels = "ㅗㅛㅜㅠㅡ";

        private static readonly Rect WholeCharacter = new Rect(0f, 0f, 100f, 100f);

        /// <summary>두 자모를 나란히 쓰는 겹자모.</summary>
        private static readonly Dictionary<char, string> Pairs = new Dictionary<char, string>
        {
            ['ㄲ'] = "ㄱㄱ", ['ㄸ'] = "ㄷㄷ", ['ㅃ'] = "ㅂㅂ", ['ㅆ'] = "ㅅㅅ", ['ㅉ'] = "ㅈㅈ",
            ['ㄳ'] = "ㄱㅅ", ['ㄵ'] = "ㄴㅈ", ['ㄶ'] = "ㄴㅎ", ['ㄺ'] = "ㄹㄱ", ['ㄻ'] = "ㄹㅁ", ['ㄼ'] = "ㄹㅂ",
            ['ㄽ'] = "ㄹㅅ", ['ㄾ'] = "ㄹㅌ", ['ㄿ'] = "ㄹㅍ", ['ㅀ'] = "ㄹㅎ", ['ㅄ'] = "ㅂㅅ",
            ['ㅘ'] = "ㅗㅏ", ['ㅙ'] = "ㅗㅐ", ['ㅚ'] = "ㅗㅣ", ['ㅝ'] = "ㅜㅓ", ['ㅞ'] = "ㅜㅔ", ['ㅟ'] = "ㅜㅣ", ['ㅢ'] = "ㅡㅣ",
        };

        private static readonly Dictionary<char, string> Strokes = new Dictionary<char, string>
        {
            // 자모는 놓일 칸을 100x100으로 보고 적는다.
            ['ㄱ'] = "0,8 92,4! 84,50 60,100",
            ['ㄴ'] = "8,0 8,92! 100,88",
            ['ㄷ'] = "6,6 92,4 | 8,6 8,94! 100,90",
            ['ㄹ'] = "4,4 90,2! 88,48 | 88,48 8,50 | 8,50 6,98! 100,94",
            ['ㅁ'] = "8,4 10,96 | 8,6 92,4! 90,96 | 10,94 90,94",
            ['ㅂ'] = "8,0 10,98 | 90,0 90,98 | 10,46 90,46 | 10,96 90,96",
            ['ㅅ'] = "52,0 40,52 0,100 | 46,40 68,74 100,98",
            ['ㅇ'] = "50,2 16,14 2,50 16,86 50,98 84,86 98,50 84,14 48,2",
            ['ㅈ'] = "4,6 92,4! 58,50 0,100 | 54,52 74,80 100,98",
            ['ㅊ'] = "38,0 62,6 | 4,26 94,24! 60,60 0,100 | 54,62 74,84 100,98",
            ['ㅋ'] = "0,8 92,4! 84,50 60,100 | 4,52 82,46",
            ['ㅌ'] = "6,4 92,2 | 8,48 86,46 | 8,4 8,96! 100,92",
            ['ㅍ'] = "2,6 98,4 | 32,6 36,92 | 68,6 64,92 | 0,96 100,92",
            ['ㅎ'] = "36,0 64,4 | 4,24 96,22 | 50,40 22,48 12,70 22,92 50,100 78,92 88,70 78,48 48,40",
            ['ㅏ'] = "20,0 20,100 | 20,48 100,46",
            ['ㅑ'] = "20,0 20,100 | 20,34 100,32 | 20,62 100,60",
            ['ㅓ'] = "0,48 76,46 | 76,0 76,100",
            ['ㅕ'] = "0,34 76,32 | 0,62 76,60 | 76,0 76,100",
            ['ㅣ'] = "50,0 50,100",
            ['ㅐ'] = "12,6 12,94 | 12,48 88,46 | 88,0 88,100",
            ['ㅒ'] = "12,6 12,94 | 12,36 88,34 | 12,62 88,60 | 88,0 88,100",
            ['ㅔ'] = "0,48 46,46 | 46,6 46,94 | 94,0 94,100",
            ['ㅖ'] = "0,36 46,34 | 0,62 46,60 | 46,6 46,94 | 94,0 94,100",
            ['ㅗ'] = "50,0 50,88 | 0,92 100,86",
            ['ㅛ'] = "32,0 34,88 | 68,0 66,88 | 0,92 100,86",
            ['ㅜ'] = "0,14 100,8 | 52,10 50,100",
            ['ㅠ'] = "0,14 100,8 | 34,12 28,100 | 68,10 70,100",
            ['ㅡ'] = "0,54 100,46",

            ['0'] = "28,0 6,18 0,50 8,84 28,100 48,84 56,50 48,16 26,0",
            ['1'] = "0,22 18,0! 18,100",
            ['2'] = "2,24 14,2 38,2 50,24 36,56 0,100! 54,98",
            ['3'] = "4,12 26,0 48,14 44,38 20,47! 48,56 52,84 26,100 0,86",
            ['4'] = "38,0 0,66! 58,64 | 42,36 42,100",
            ['5'] = "8,0 4,46! 28,38 52,54 50,86 24,100 0,88 | 8,0 50,0",
            ['6'] = "44,2 16,28 2,66 14,96 36,98 50,78 40,56 18,56 4,74",
            ['7'] = "0,0 54,0! 32,46 20,100",
            ['8'] = "48,16 26,0 4,14 12,38 40,56 52,80 28,100 4,82 14,56 42,36 48,14",
            ['9'] = "48,20 26,0 4,14 4,40 24,52 44,38 48,14! 44,100",

            ['A'] = "0,100 32,0! 64,100 | 14,50 50,48",
            ['B'] = "0,0 0,100 | 0,0 38,4 48,24 36,42 0,48! 44,54 56,76 42,96 0,100",
            ['C'] = "60,16 36,0 8,22 2,54 14,88 40,100 62,86",
            ['D'] = "0,0 0,100 | 0,0 40,8 62,48 42,90 0,100",
            ['E'] = "0,0 0,100 | 0,0 50,0 | 0,48 42,47 | 0,100 52,99",
            ['F'] = "0,0 0,100 | 0,0 50,0 | 0,48 42,47",
            ['G'] = "60,16 36,0 8,22 2,54 14,88 40,100 60,86 64,56! 40,56",
            ['H'] = "0,0 0,100 | 58,0 58,100 | 0,50 58,48",
            ['I'] = "14,0 14,100 | 0,0 28,0 | 0,100 28,100",
            ['J'] = "40,0 40,74 28,98 8,96 0,78",
            ['K'] = "0,0 0,100 | 52,0 0,56! 56,100",
            ['L'] = "0,0 0,100! 48,98",
            ['M'] = "0,0 0,100 | 0,0 36,70! 72,0! 74,100",
            ['N'] = "0,0 0,100 | 0,0 58,100! 58,0",
            ['O'] = "36,0 8,18 0,50 10,84 36,100 62,84 72,50 62,16 34,0",
            ['P'] = "0,0 0,100 | 0,0 42,4 54,27 42,50 0,54",
            ['Q'] = "36,0 8,18 0,50 10,84 36,100 62,84 72,50 62,16 34,0 | 44,70 76,108",
            ['R'] = "0,0 0,100 | 0,0 40,4 52,26 38,48 0,52! 56,100",
            ['S'] = "54,14 30,0 6,12 8,36 32,48 54,62 54,86 28,100 0,86",
            ['T'] = "0,0 60,0 | 30,0 30,100",
            ['U'] = "0,0 0,66 10,92 29,100 48,92 58,66 58,0",
            ['V'] = "0,0 32,100! 64,0",
            ['W'] = "0,0 20,100! 42,24! 64,100! 84,0",
            ['X'] = "0,0 58,100 | 58,0 0,100",
            ['Y'] = "0,0 30,48 | 60,0 30,48! 30,100",
            ['Z'] = "0,0 56,0! 0,100! 58,99",

            ['a'] = "44,50 22,41 2,60 4,88 22,100 40,86 46,46! 46,84 56,100",
            ['b'] = "0,0 0,100! 0,62 22,42 44,56 44,86 22,100 0,90",
            ['c'] = "42,52 22,41 2,58 2,84 20,100 44,90",
            ['d'] = "44,54 22,41 2,60 4,88 22,100 44,84 | 46,0 46,100",
            ['e'] = "2,72 44,68! 38,46 22,41 2,58 2,86 22,100 44,90",
            ['f'] = "40,8 26,0 16,16 16,100 | 0,44 34,43",
            ['g'] = "44,50 22,41 2,60 4,86 22,96 40,84 46,44! 46,116 30,134 4,126",
            ['h'] = "0,0 0,100! 0,66 20,42 40,54 42,100",
            ['i'] = "4,42 4,100 | 4,20 4,23",
            ['j'] = "20,42 20,116 10,134 0,124 | 20,20 20,23",
            ['k'] = "0,0 0,100 | 38,44 0,74! 42,100",
            ['l'] = "0,0 0,86 12,100",
            ['m'] = "0,42 0,100! 0,62 16,42 30,54 32,100! 32,62 48,42 62,54 64,100",
            ['n'] = "0,42 0,100! 0,64 20,42 40,54 42,100",
            ['o'] = "22,41 4,52 0,72 8,94 24,100 42,90 46,70 40,50 20,41",
            ['p'] = "0,42 0,134! 0,60 22,42 44,56 44,86 22,100 0,90",
            ['q'] = "44,50 22,41 2,60 4,88 22,98 40,86 46,44! 46,134! 56,124",
            ['r'] = "0,42 0,100! 0,66 14,46 32,44",
            ['s'] = "36,50 20,41 4,50 8,64 28,74 38,86 22,100 0,92",
            ['t'] = "16,12 16,86 26,100 38,94 | 0,44 34,43",
            ['u'] = "0,42 0,80 12,99 30,94 42,76 42,42! 42,100",
            ['v'] = "0,42 20,100! 40,42",
            ['w'] = "0,42 14,100! 30,54! 46,100! 60,42",
            ['x'] = "0,42 40,100 | 40,42 0,100",
            ['y'] = "0,42 23,94 | 44,42 8,134",
            ['z'] = "0,42 38,42! 0,100! 42,99",

            ['-'] = "0,60 36,58",
            ['_'] = "0,104 52,104",
            ['.'] = "2,96 2,99",
        };

        /// <summary>글을 쓰는 순서대로 획을 돌려준다. 한 획은 이어진 점의 목록이다.</summary>
        public static List<List<Vector2>> Create(string text)
        {
            List<List<Vector2>> result = new List<List<Vector2>>();
            float left = 0f;
            foreach (char character in text)
            {
                if (char.IsWhiteSpace(character))
                {
                    left += SpaceWidth;
                    continue;
                }

                int firstStroke = result.Count;
                AddCharacter(result, character);

                float right = 0f;
                for (int index = firstStroke; index < result.Count; index++)
                {
                    List<Vector2> stroke = result[index];
                    for (int point = 0; point < stroke.Count; point++)
                    {
                        right = Mathf.Max(right, stroke[point].x);
                        stroke[point] += new Vector2(left, 0f);
                    }
                }

                left += right + LetterGap;
            }

            return result;
        }

        private static void AddCharacter(List<List<Vector2>> result, char character)
        {
            if (character >= '가' && character <= '힣')
            {
                int code = character - '가';
                int finalIndex = code % Finals.Length;
                int vowelIndex = code / Finals.Length % Vowels.Length;
                int initialIndex = code / (Finals.Length * Vowels.Length);
                AddSyllable(result, Initials[initialIndex], Vowels[vowelIndex], Finals[finalIndex]);
            }
            else if (Vowels.IndexOf(character) >= 0 && Pairs.TryGetValue(character, out string vowels))
            {
                AddStrokes(result, Strokes[vowels[0]], new Rect(0f, 40f, 60f, 46f));
                AddStrokes(result, Strokes[vowels[1]], new Rect(66f, 0f, 28f, 100f));
            }
            else if (Finals.IndexOf(character) >= 0 || Initials.IndexOf(character) >= 0)
            {
                AddConsonant(result, character, new Rect(0f, 12f, 76f, 80f));
            }
            else
            {
                AddStrokes(result, Strokes.TryGetValue(character, out string strokes) ? strokes : UnknownCharacter,
                    WholeCharacter);
            }
        }

        /// <summary>모음이 놓이는 자리와 받침이 있는지에 따라 초성, 중성, 종성의 칸을 나눈다.</summary>
        private static void AddSyllable(List<List<Vector2>> result, char initial, char vowel, char final)
        {
            bool hasFinal = final != ' ';
            if (Pairs.TryGetValue(vowel, out string vowels))
            {
                AddConsonant(result, initial, hasFinal ? new Rect(6f, 0f, 44f, 32f) : new Rect(4f, 4f, 48f, 44f));
                AddStrokes(result, Strokes[vowels[0]],
                    hasFinal ? new Rect(0f, 38f, 60f, 22f) : new Rect(0f, 54f, 60f, 34f));
                AddStrokes(result, Strokes[vowels[1]], new Rect(66f, 0f, 28f, hasFinal ? 64f : 100f));
            }
            else if (HorizontalVowels.IndexOf(vowel) >= 0)
            {
                AddConsonant(result, initial, hasFinal ? new Rect(18f, 0f, 56f, 34f) : new Rect(16f, 2f, 60f, 48f));
                AddStrokes(result, Strokes[vowel],
                    hasFinal ? new Rect(0f, 40f, 92f, 22f) : new Rect(0f, 56f, 92f, 40f));
            }
            else
            {
                AddConsonant(result, initial, hasFinal ? new Rect(0f, 4f, 50f, 46f) : new Rect(0f, 14f, 50f, 68f));
                AddStrokes(result, Strokes[vowel], new Rect(60f, 0f, 32f, hasFinal ? 58f : 100f));
            }

            if (hasFinal)
                AddConsonant(result, final, new Rect(18f, 70f, 64f, 32f));
        }

        private static void AddConsonant(List<List<Vector2>> result, char consonant, Rect area)
        {
            if (!Pairs.TryGetValue(consonant, out string pair))
            {
                AddStrokes(result, Strokes[consonant], area);
                return;
            }

            float width = area.width * 0.46f;
            AddStrokes(result, Strokes[pair[0]], new Rect(area.x, area.y, width, area.height));
            AddStrokes(result, Strokes[pair[1]], new Rect(area.xMax - width, area.y, width, area.height));
        }

        private static void AddStrokes(List<List<Vector2>> result, string strokes, Rect area)
        {
            foreach (string stroke in strokes.Split(" | "))
            {
                List<Vector2> path = new List<Vector2>();
                List<Vector2> curve = new List<Vector2>();
                foreach (string token in stroke.Split(' '))
                {
                    string[] numbers = token.TrimEnd('!').Split(',');
                    Vector2 point = area.position + new Vector2(
                        float.Parse(numbers[0], CultureInfo.InvariantCulture) * area.width / 100f,
                        float.Parse(numbers[1], CultureInfo.InvariantCulture) * area.height / 100f);
                    curve.Add(point);
                    if (!token.EndsWith('!'))
                        continue;

                    AddCurve(path, curve);
                    curve.Clear();
                    curve.Add(point);
                }

                AddCurve(path, curve);
                result.Add(path);
            }
        }

        /// <summary>모든 점을 지나는 캣멀롬 곡선.</summary>
        private static void AddCurve(List<Vector2> path, List<Vector2> points)
        {
            if (path.Count == 0)
                path.Add(points[0]);
            for (int index = 0; index < points.Count - 1; index++)
            {
                Vector2 start = points[index];
                Vector2 end = points[index + 1];
                Vector2 before = points[Mathf.Max(index - 1, 0)];
                Vector2 after = points[Mathf.Min(index + 2, points.Count - 1)];
                for (int step = 1; step <= StepsPerCurve; step++)
                {
                    float time = (float)step / StepsPerCurve;
                    path.Add(0.5f * (2f * start + (end - before) * time
                        + (2f * before - 5f * start + 4f * end - after) * (time * time)
                        + (3f * start - before - 3f * end + after) * (time * time * time)));
                }
            }
        }
    }
}
