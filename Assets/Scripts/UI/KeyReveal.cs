using UnityEngine;

namespace OverCleaning.InGame
{
    /// <summary>
    /// 시작 전 바뀐 이동 키를 알려 주는 연출. 화면 가운데에 W A S D 키캡을 ㅗ자로 놓고,
    /// 슬롯머신처럼 글자를 빠르게 돌리다 하나씩 멈춰 바뀐 키를 보여 준다.
    /// 자리는 방향이고(위, 왼, 아래, 오른) 키캡 위 글자가 그 방향으로 가는 키다.
    /// </summary>
    public static class KeyReveal
    {
        /// <summary>위, 왼, 아래, 오른 순. 처음에 보이는 기본 배치이자 돌아가는 글자들이다.</summary>
        public static readonly string[] DefaultKeys = { "W", "A", "S", "D" };

        /// <summary>돌리기 전에 기본 배치를 보여 주는 시간(초).</summary>
        private const float DefaultShowSeconds = 0.5f;

        /// <summary>키가 하나씩 멈추는 간격(초).</summary>
        private const float StopInterval = 0.25f;

        /// <summary>마지막 키가 멈춘 뒤 바뀐 배치를 보여 주는 시간(초).</summary>
        private const float HoldSeconds = 1f;

        /// <summary>최고 속도에서 1초에 지나가는 글자 수. 알아보지 못할 만큼 빠르다.</summary>
        private const float SpinLettersPerSecond = 24f;

        /// <summary>멈춰 있다가 최고 속도에 이르는 시간(초).</summary>
        private const float SpinUpSeconds = 0.2f;

        /// <summary>멈출 때 글자가 위에서 떨어져 자리 잡는 시간(초).</summary>
        private const float LandSeconds = 0.18f;

        /// <summary>멈추는 순간 키캡이 바닥까지 눌리는 시간(초). 짧을수록 '딸깍' 하고 박힌다.</summary>
        private const float PressDownSeconds = 0.04f;

        /// <summary>눌린 키캡이 튕겨 올라와 제자리를 조금 지나쳤다 자리 잡는 시간(초).</summary>
        private const float PressUpSeconds = 0.28f;

        private const float PressDepth = 12f;

        /// <summary>키 하나가 멈출 때마다 키캡 묶음 전체가 흔들리는 시간(초)과 폭.</summary>
        private const float ShakeSeconds = 0.14f;
        private const float ShakeAmount = 4f;

        /// <summary>멈춘 키캡 전체가 금색으로 번쩍였다 사라지는 시간(초).</summary>
        private const float FlashSeconds = 0.3f;
        private const float FlashAlpha = 0.65f;

        private const float KeySize = 150f;
        private const float KeyGap = 7f;

        /// <summary>키캡 그림에서 글자를 얹는 윗면. 그림 크기에 대한 비율이다.</summary>
        private static readonly Rect FaceArea = new Rect(33f / 256f, 23f / 256f, 190f / 256f, 174f / 256f);

        private static GUIStyle _letterStyle;

        internal static float StopTime(int index, float duration) =>
            duration - HoldSeconds - StopInterval * (DefaultKeys.Length - 1 - index);

        /// <param name="keycap">글자 없는 키캡 그림.</param>
        /// <param name="elapsed">연출이 시작된 뒤 흐른 시간(초).</param>
        /// <param name="duration">연출 전체 시간(초). 마지막 1초는 바뀐 배치를 보여 준다.</param>
        /// <param name="finalKeys">위, 왼, 아래, 오른 순의 바뀐 키 이름. 없으면 기본 배치를 그대로 보여 준다.</param>
        public static void Draw(Texture2D keycap, float elapsed, float duration, string[] finalKeys)
        {
            if (_letterStyle == null)
                _letterStyle = new GUIStyle
                {
                    fontSize = Mathf.RoundToInt(KeySize * 0.46f),
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter,
                    normal = { textColor = new Color32(0x2B, 0x25, 0x20, 255) },
                };

            finalKeys ??= DefaultKeys;
            float firstStop = StopTime(0, duration);
            Vector2 shake = Shake(elapsed, firstStop);
            float left = (HudStyle.VirtualScreen.x - (KeySize * 3f + KeyGap * 2f)) * 0.5f + shake.x;
            float top = (HudStyle.VirtualScreen.y - (KeySize * 2f + KeyGap)) * 0.5f + shake.y;

            for (int index = 0; index < DefaultKeys.Length; index++)
            {
                // ㅗ자: 위 키는 윗줄 가운데, 나머지는 아랫줄 왼쪽부터.
                int column = index == 0 ? 1 : index - 1;
                int row = index == 0 ? 0 : 1;
                float stopTime = StopTime(index, duration);
                float sinceStop = elapsed - stopTime;

                var keyRect = new Rect(left + column * (KeySize + KeyGap),
                    top + row * (KeySize + KeyGap) + PressOffset(sinceStop), KeySize, KeySize);
                if (keycap != null)
                    GUI.DrawTexture(keyRect, keycap, ScaleMode.StretchToFill, true);
                if (sinceStop >= 0f && sinceStop < FlashSeconds)
                    DrawFlash(keyRect, 1f - sinceStop / FlashSeconds);

                var face = new Rect(keyRect.x + FaceArea.x * KeySize, keyRect.y + FaceArea.y * KeySize,
                    FaceArea.width * KeySize, FaceArea.height * KeySize);
                GUI.BeginGroup(face);
                if (elapsed < DefaultShowSeconds)
                    DrawLetter(DefaultKeys[index], face.size, 0f, 1f);
                else if (sinceStop < 0f)
                    DrawSpinning(index, elapsed - DefaultShowSeconds, face.size);
                else
                    DrawLetter(finalKeys[index], face.size, LandOffset(sinceStop) * face.height, 1f);
                GUI.EndGroup();
            }
        }

        /// <summary>
        /// 위에서 아래로 흘러가는 릴. 지금 글자와 다음 글자를 한 칸 간격으로 함께 그려 이어지게 한다.
        /// 각 키는 자기 기본 글자에서 출발한다.
        /// </summary>
        private static void DrawSpinning(int index, float spinTime, Vector2 faceSize)
        {
            // 처음 SpinUpSeconds 동안 고르게 빨라진다(지나간 글자 수 = 속도의 적분).
            float passed = spinTime < SpinUpSeconds
                ? SpinLettersPerSecond * spinTime * spinTime / (2f * SpinUpSeconds)
                : SpinLettersPerSecond * (spinTime - SpinUpSeconds * 0.5f);
            int step = Mathf.FloorToInt(passed);
            float fraction = passed - step;
            int count = DefaultKeys.Length;
            string current = DefaultKeys[(index + step) % count];
            string next = DefaultKeys[(index + step + 1) % count];
            DrawLetter(current, faceSize, fraction * faceSize.y, 0.75f);
            DrawLetter(next, faceSize, (fraction - 1f) * faceSize.y, 0.75f);
        }

        /// <summary>
        /// 멈춘 키캡이 내려가는 거리. 순식간에 바닥까지 눌렸다가 용수철처럼 튀어 올라
        /// 제자리를 조금 넘친 뒤 가라앉는다. 멈추기 전과 다 가라앉은 뒤에는 0이다.
        /// </summary>
        private static float PressOffset(float sinceStop)
        {
            if (sinceStop < 0f || sinceStop >= PressDownSeconds + PressUpSeconds)
                return 0f;
            if (sinceStop < PressDownSeconds)
                return PressDepth * sinceStop / PressDownSeconds;

            // 1.5바퀴 코사인에 줄어드는 폭을 곱해, 중간쯤 위로 넘쳤다가 0에서 끝난다.
            float progress = (sinceStop - PressDownSeconds) / PressUpSeconds;
            return PressDepth * Mathf.Cos(progress * Mathf.PI * 1.5f) * (1f - progress);
        }

        /// <summary>가장 최근에 멈춘 키 때문에 키캡 묶음 전체가 흔들리는 양. 키가 멈출 때마다 다시 흔들린다.</summary>
        private static Vector2 Shake(float elapsed, float firstStop)
        {
            for (int index = DefaultKeys.Length - 1; index >= 0; index--)
            {
                float sinceStop = elapsed - (firstStop + StopInterval * index);
                if (sinceStop < 0f)
                    continue;
                if (sinceStop >= ShakeSeconds)
                    return Vector2.zero;
                float strength = ShakeAmount * (1f - sinceStop / ShakeSeconds);
                return new Vector2(Mathf.Sin(sinceStop * 90f), Mathf.Cos(sinceStop * 70f) * 0.5f) * strength;
            }

            return Vector2.zero;
        }

        /// <summary>
        /// 키캡 전체(윤곽선까지)를 금색으로 덮는다. 키캡 그림의 바깥 윤곽과 같은 둥근 사각형이다.
        /// 글자보다 먼저 그려 글자는 가리지 않는다.
        /// </summary>
        private static void DrawFlash(Rect keyRect, float strength)
        {
            Color color = HudStyle.Accent;
            color.a = FlashAlpha * strength;
            float inset = 6f / 256f * KeySize;
            float radius = 38f / 256f * KeySize;
            var outline = new Rect(keyRect.x + inset, keyRect.y + inset, keyRect.width - inset * 2f,
                keyRect.height - inset * 2f);
            GUI.DrawTexture(outline, Texture2D.whiteTexture, ScaleMode.StretchToFill, true,
                0f, color, Vector4.zero, radius);
        }

        /// <summary>멈춘 글자가 위에서 떨어져 살짝 지나쳤다 돌아오는 위치. 윗면 높이에 대한 비율이다.</summary>
        private static float LandOffset(float sinceStop)
        {
            float progress = Mathf.Clamp01(sinceStop / LandSeconds);
            // ease-out-back: 0에서 1로 가며 끝에서 조금 넘친다.
            const float overshoot = 2.2f;
            float shifted = progress - 1f;
            float eased = 1f + (overshoot + 1f) * shifted * shifted * shifted + overshoot * shifted * shifted;
            return (eased - 1f) * 0.6f;
        }

        private static void DrawLetter(string letter, Vector2 faceSize, float offsetY, float alpha)
        {
            Color previous = GUI.color;
            GUI.color = new Color(previous.r, previous.g, previous.b, previous.a * alpha);
            GUI.Label(new Rect(0f, offsetY, faceSize.x, faceSize.y), letter, _letterStyle);
            GUI.color = previous;
        }
    }
}
