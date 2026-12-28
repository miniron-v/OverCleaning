using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore;
using UnityEngine.TextCore.LowLevel;

namespace OverCleaning
{
    /// <summary>
    /// 글꼴 모양을 그대로 쓰되, 획순 경로를 글자에 맞춰 휘어서 픽셀마다 펜이 지나가는 때를 정한다.
    /// </summary>
    public sealed class SignatureInk
    {
        public struct Pixel
        {
            public int X;
            public int Y;
            public byte Alpha;
            /// <summary>이 픽셀에 잉크가 묻을 때까지 펜이 움직인 길이.</summary>
            public float Time;
        }

        /// <summary>획순 경로를 고른 간격으로 나눈 점들.</summary>
        private sealed class Guide
        {
            public Vector2[] Positions;
            public int[] Strokes;
            public float[] Times;
        }

        public const int PointSize = 128;
        private const int AtlasPadding = 4;
        private const float PointSpacing = 3f;
        private const int FitSteps = 16;
        private const int FitPixelStep = 4;
        private const float MissingGlyphScale = 0.95f;
        private const float MissingGlyphPenRadius = 5f;

        private static TMP_FontAsset _fontAsset;

        /// <summary>펜이 지나가는 순서로 정렬되어 있다. 좌표는 밑줄의 왼쪽 끝이 원점이다.</summary>
        public List<Pixel> Pixels { get; } = new List<Pixel>();
        public float Length { get; private set; }

        public SignatureInk(string text, Font font, float penLiftLength)
        {
            // 에셋으로 만들어 두면 쓸 때마다 글자가 쌓여 파일이 바뀌므로, 실행 중에만 만든다.
            // 비트맵 방식은 전용 셰이더가 빌드에 들어가지 않아 실패하므로, 다른 글자도 쓰는 SDF 방식으로 만든다.
            if (_fontAsset == null || _fontAsset.sourceFontFile != font)
                _fontAsset = TMP_FontAsset.CreateFontAsset(font, PointSize, AtlasPadding, GlyphRenderMode.SDFAA, 2048, 2048);

            float left = 0f;
            foreach (char character in text)
                left += AddCharacter(character, left, penLiftLength);
            Pixels.Sort((first, second) => first.Time.CompareTo(second.Time));
        }

        /// <summary>글자를 더하고 다음 글자까지의 너비를 돌려준다.</summary>
        private float AddCharacter(char character, float left, float penLiftLength)
        {
            Glyph glyph = _fontAsset.HasCharacter(character, false, true)
                ? _fontAsset.characterLookupTable[character].glyph
                : null;
            float width = glyph != null ? glyph.metrics.horizontalAdvance : PointSize * 0.3f;
            if (char.IsWhiteSpace(character))
                return width;

            // 글꼴에 없거나 빈칸으로만 들어 있는 글자는 획순 경로를 펜으로 그은 모양으로 대신한다.
            List<Pixel> ink = glyph != null ? ReadGlyph(glyph) : new List<Pixel>();
            bool hasGlyph = ink.Count > 0;
            Guide guide = CreateGuide(character, penLiftLength);
            if (hasGlyph)
                FitGuide(guide, ink);
            else
                ink = CreateArea(guide, out width);

            foreach (Pixel source in ink)
            {
                Pixel pixel = source;
                int nearest = FindNearest(guide.Positions, new Vector2(pixel.X, pixel.Y), out float distance);
                if (!hasGlyph)
                    pixel.Alpha = (byte)(255f * Mathf.Clamp01(MissingGlyphPenRadius + 0.5f - distance));
                if (pixel.Alpha == 0)
                    continue;
                pixel.Time = guide.Times[nearest];
                pixel.X += Mathf.RoundToInt(left);
                Pixels.Add(pixel);
            }

            return width;
        }

        private static List<Pixel> ReadGlyph(Glyph glyph)
        {
            List<Pixel> ink = new List<Pixel>();
            if (glyph.glyphRect.width == 0 || glyph.glyphRect.height == 0)
                return ink;

            Texture2D atlas = _fontAsset.atlasTextures[glyph.atlasIndex];
            Unity.Collections.NativeArray<byte> alphas = atlas.GetPixelData<byte>(0);
            GlyphRect rect = glyph.glyphRect;
            int left = Mathf.RoundToInt(glyph.metrics.horizontalBearingX);
            int bottom = Mathf.RoundToInt(glyph.metrics.horizontalBearingY) - rect.height;
            // 흐린 가장자리가 잘리지 않게 한 칸 바깥까지 읽는다.
            for (int y = -1; y <= rect.height; y++)
            {
                for (int x = -1; x <= rect.width; x++)
                {
                    // SDF에는 윤곽선까지의 거리가 들어 있고 0.5가 윤곽선이다. 픽셀 단위 거리로 바꿔 진하기를 구한다.
                    float field = alphas[(rect.y + y) * atlas.width + rect.x + x] / 255f;
                    float distance = (field - 0.5f) * 2f * (AtlasPadding + 1);
                    byte alpha = (byte)(255f * Mathf.Clamp01(distance + 0.5f));
                    if (alpha > 0)
                        ink.Add(new Pixel { X = left + x, Y = bottom + y, Alpha = alpha });
                }
            }

            return ink;
        }

        /// <summary>획을 고른 간격의 점으로 나누고, 점마다 펜이 지나가는 때를 적는다.</summary>
        private Guide CreateGuide(char character, float penLiftLength)
        {
            List<Vector2> positions = new List<Vector2>();
            List<int> strokeIndices = new List<int>();
            List<float> times = new List<float>();
            List<List<Vector2>> strokes = HandwritingStrokes.Create(character.ToString());
            for (int strokeIndex = 0; strokeIndex < strokes.Count; strokeIndex++)
            {
                List<Vector2> stroke = strokes[strokeIndex];
                float strokeLength = 0f;
                for (int index = 1; index < stroke.Count; index++)
                    strokeLength += Vector2.Distance(stroke[index - 1], stroke[index]);

                float travelled = 0f;
                float next = 0f;
                for (int index = 1; index < stroke.Count; index++)
                {
                    float segment = Vector2.Distance(stroke[index - 1], stroke[index]);
                    for (; next <= travelled + segment; next += PointSpacing)
                    {
                        Vector2 position = Vector2.Lerp(stroke[index - 1], stroke[index], (next - travelled) / segment);
                        // 획의 시작과 끝에서 펜이 느려진다. SmoothStep의 역함수.
                        float progress = 0.5f - Mathf.Sin(Mathf.Asin(1f - 2f * next / strokeLength) / 3f);
                        positions.Add(new Vector2(position.x, 100f - position.y) * MissingGlyphScale);
                        strokeIndices.Add(strokeIndex);
                        times.Add(Length + strokeLength * progress);
                    }

                    travelled += segment;
                }

                Length += strokeLength + penLiftLength;
            }

            return new Guide
            {
                Positions = positions.ToArray(),
                Strokes = strokeIndices.ToArray(),
                Times = times.ToArray(),
            };
        }

        /// <summary>
        /// 경로를 글자 크기에 맞춘 뒤, 점을 가까운 잉크 쪽으로 조금씩 당긴다.
        /// 처음에는 획을 통째로 옮기고, 갈수록 이웃한 점끼리만 함께 움직여 글자의 굴곡을 따라간다.
        /// </summary>
        private static void FitGuide(Guide guide, List<Pixel> ink)
        {
            Rect inkBounds = GetBounds(ink.ConvertAll(pixel => new Vector2(pixel.X, pixel.Y)));
            Vector2[] positions = guide.Positions;
            Rect guideBounds = GetBounds(positions);
            for (int index = 0; index < positions.Length; index++)
                positions[index] = Rect.NormalizedToPoint(inkBounds, Rect.PointToNormalized(guideBounds, positions[index]));

            Vector2[] pulls = new Vector2[positions.Length];
            int[] counts = new int[positions.Length];
            for (int step = 0; step < FitSteps; step++)
            {
                System.Array.Clear(pulls, 0, pulls.Length);
                System.Array.Clear(counts, 0, counts.Length);
                for (int index = 0; index < ink.Count; index++)
                {
                    Pixel pixel = ink[index];
                    if (pixel.Alpha < 128 || pixel.X % FitPixelStep != 0 || pixel.Y % FitPixelStep != 0)
                        continue;
                    Vector2 position = new Vector2(pixel.X, pixel.Y);
                    int nearest = FindNearest(positions, position, out _);
                    pulls[nearest] += position - positions[nearest];
                    counts[nearest]++;
                }

                float reach = Mathf.Lerp(16f, 2f, (float)step / (FitSteps - 1));
                Pull(guide, pulls, counts, reach);
            }
        }

        private static void Pull(Guide guide, Vector2[] pulls, int[] counts, float reach)
        {
            int window = Mathf.CeilToInt(reach * 2f);
            Vector2[] positions = guide.Positions;
            Vector2[] moves = new Vector2[positions.Length];
            for (int index = 0; index < positions.Length; index++)
            {
                float totalWeight = 0f;
                for (int other = Mathf.Max(index - window, 0); other <= index + window && other < positions.Length; other++)
                {
                    if (guide.Strokes[other] != guide.Strokes[index])
                        continue;
                    float offset = (other - index) / reach;
                    float weight = Mathf.Exp(-0.5f * offset * offset);
                    moves[index] += pulls[other] * weight;
                    totalWeight += counts[other] * weight;
                }

                if (totalWeight > 0f)
                    moves[index] /= totalWeight;
            }

            for (int index = 0; index < positions.Length; index++)
                positions[index] += moves[index];
        }

        private static int FindNearest(Vector2[] points, Vector2 position, out float distance)
        {
            int nearest = 0;
            float nearestSquare = float.MaxValue;
            for (int index = 0; index < points.Length; index++)
            {
                float x = points[index].x - position.x;
                float y = points[index].y - position.y;
                float square = x * x + y * y;
                if (square >= nearestSquare)
                    continue;
                nearestSquare = square;
                nearest = index;
            }

            distance = Mathf.Sqrt(nearestSquare);
            return nearest;
        }

        private static Rect GetBounds(IReadOnlyList<Vector2> points)
        {
            Vector2 minimum = points[0];
            Vector2 maximum = points[0];
            foreach (Vector2 point in points)
            {
                minimum = Vector2.Min(minimum, point);
                maximum = Vector2.Max(maximum, point);
            }

            return Rect.MinMaxRect(minimum.x, minimum.y, maximum.x, maximum.y);
        }

        private static List<Pixel> CreateArea(Guide guide, out float width)
        {
            Rect bounds = GetBounds(guide.Positions);
            int margin = Mathf.CeilToInt(MissingGlyphPenRadius) + 1;
            List<Pixel> area = new List<Pixel>();
            for (int y = Mathf.FloorToInt(bounds.yMin) - margin; y <= bounds.yMax + margin; y++)
                for (int x = Mathf.FloorToInt(bounds.xMin) - margin; x <= bounds.xMax + margin; x++)
                    area.Add(new Pixel { X = x, Y = y });
            width = bounds.xMax + margin * 3f;
            return area;
        }
    }
}
