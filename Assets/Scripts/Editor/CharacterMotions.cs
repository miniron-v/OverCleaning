using System;
using UnityEngine;
using static OverCleaning.EditorTools.CharacterPose;

namespace OverCleaning.EditorTools
{
    /// <summary>클립 하나로 구울 동작.</summary>
    internal sealed class CharacterMotion
    {
        internal string Name;
        internal float Duration;
        internal bool IsLooping;
        /// <summary>시각(초)의 자세를 잡는다.</summary>
        internal Action<CharacterPose, float> Animate;
        /// <summary>구울 본. 비우면 온몸이다.</summary>
        internal string[] Bones;
        internal bool MovesBody = true;
        /// <summary>화면이 따라 어두워질 졸음. 0은 깨어 있음, 1은 다 잠듦.</summary>
        internal Func<float, float> Drowsiness;
    }

    /// <summary>캐릭터의 동작들. 시간은 초, 각도는 도, 길이는 m다.</summary>
    internal static class CharacterMotions
    {
        private const float IdleLength = 2.4f;
        private const float RunLength = 0.44f;
        private const float SleepLength = 4.2f;

        /// <summary>앉은 골반의 높이. 선 자세에서 내려온 거리다.</summary>
        private const float SitDrop = 0.2f;

        private static readonly string[] ArmBones =
        {
            "shoulder.L", "upper_arm.L", "forearm.L", "shoulder.R", "upper_arm.R", "forearm.R",
        };

        private static readonly string[] UpperBodyBones =
        {
            "shoulder.L", "upper_arm.L", "forearm.L", "shoulder.R", "upper_arm.R", "forearm.R",
            LowerChest, UpperChest, Neck, Head,
        };

        internal static readonly CharacterMotion[] All =
        {
            new CharacterMotion { Name = "Idle", Duration = IdleLength, IsLooping = true, Animate = Idle },
            new CharacterMotion { Name = "Run", Duration = RunLength, IsLooping = true, Animate = Run },
            new CharacterMotion { Name = "Stop", Duration = 0.42f, Animate = Stop },
            new CharacterMotion { Name = "Sit", Duration = IdleLength, IsLooping = true, Animate = Sit },
            new CharacterMotion { Name = "Doze", Duration = 6f, Animate = Doze, Drowsiness = GetDrowsiness },
            new CharacterMotion { Name = "Sleep", Duration = SleepLength, IsLooping = true, Animate = Sleep, Drowsiness = _ => 1f },
            new CharacterMotion { Name = "Startle", Duration = 0.7f, Animate = Startle, Drowsiness = _ => 0f },
            new CharacterMotion { Name = "CrashBack", Duration = 1.25f, Animate = CrashBack },
            new CharacterMotion { Name = "CrashForward", Duration = 1.25f, Animate = CrashForward },
            new CharacterMotion { Name = "Slip", Duration = 1.45f, Animate = Slip },
            new CharacterMotion { Name = "Carry", Duration = 1f, IsLooping = true, Animate = Carry, Bones = ArmBones, MovesBody = false },
            new CharacterMotion { Name = "Throw", Duration = 0.4f, Animate = Throw, Bones = UpperBodyBones, MovesBody = false },
            new CharacterMotion { Name = "Cheer", Duration = 0.9f, Animate = Cheer, Bones = UpperBodyBones, MovesBody = false },
        };

        private static float Wave(float phase) => Mathf.Sin(phase);

        /// <summary>
        /// (시각, 값)을 차례로 지나는 부드러운 곡선. 꼭대기와 바닥에서는 멈칫하고, 키 사이에서 넘치지 않는다.
        /// </summary>
        private static float Keys(float time, params float[] keys)
        {
            int count = keys.Length / 2;
            if (time <= keys[0])
                return keys[1];
            for (int index = 0; index < count - 1; index++)
            {
                float from = keys[index * 2];
                float to = keys[index * 2 + 2];
                if (time > to)
                    continue;
                float length = to - from;
                return Hermite((time - from) / length, keys[index * 2 + 1], Slope(keys, index) * length,
                    keys[index * 2 + 3], Slope(keys, index + 1) * length);
            }
            return keys[keys.Length - 1];
        }

        private static float Hermite(float t, float from, float fromSlope, float to, float toSlope)
        {
            float t2 = t * t;
            float t3 = t2 * t;
            return (2f * t3 - 3f * t2 + 1f) * from + (t3 - 2f * t2 + t) * fromSlope +
                   (3f * t2 - 2f * t3) * to + (t3 - t2) * toSlope;
        }

        private static float Slope(float[] keys, int index)
        {
            if (index == 0 || index == keys.Length / 2 - 1)
                return 0f;
            float before = (keys[index * 2 + 1] - keys[index * 2 - 1]) / (keys[index * 2] - keys[index * 2 - 2]);
            float after = (keys[index * 2 + 3] - keys[index * 2 + 1]) / (keys[index * 2 + 2] - keys[index * 2]);
            // 방향이 바뀌는 키는 꼭대기이므로 기울기가 없다. 아니면 조화 평균을 써 넘치지 않게 한다.
            return before * after <= 0f ? 0f : 2f * before * after / (before + after);
        }

        /// <summary>어깨를 떨군 구부정한 자세로 숨을 쉬며 무게를 좌우로 옮긴다. 머리와 꼬리는 몸보다 늦게 따라온다.</summary>
        private static void Idle(CharacterPose pose, float time)
        {
            float phase = time / IdleLength * 2f * Mathf.PI;
            float breath = Wave(phase * 2f);
            pose.MoveHips(new Vector3(0.018f * Wave(phase), -0.022f + 0.008f * breath, 0f), 0f, 0f, 2f * Wave(phase));
            pose.Chest(9f - 3f * breath, 0f, -3f * Wave(phase));
            pose.TurnHead(-5f + 2.5f * Wave(phase * 2f - 0.9f), 0f, 4f * Wave(phase - 0.6f));
            pose.Shrug(-5f + 3f * breath);
            pose.Arm(Left, 65f + 3f * Wave(phase * 2f - 0.6f), 10f + 4f * Wave(phase - 0.5f), 22f);
            pose.Arm(Right, 65f + 3f * Wave(phase * 2f - 0.6f), 10f - 4f * Wave(phase - 0.5f), 22f);
            pose.PlantFoot(Left);
            pose.PlantFoot(Right);
            pose.Tail(phase * 2f, 14f);
            pose.Tongue(phase * 2f, 0f, 0f, 3f);
            pose.Body(0f, 1f + 0.012f * breath);
        }

        /// <summary>
        /// 두 걸음. 0에서 왼발이, 반 바퀴에서 오른발이 앞에 닿는다(PlayerBodyMotion이 이때 연기를 낸다).
        /// 지친 몸이라 조금만 뜬다. 구부정한 채 디딜 때 빨리 내려앉고 느리게 올라오며, 팔은 처져 있다.
        /// 뛰는 내내 되풀이되므로 위아래 움직임이 크면 어지럽다. 머리가 오르내리는 폭을 0.14m 안으로 두되, 다 없애면 미끄러지는 것처럼 보인다.
        /// </summary>
        private static void Run(CharacterPose pose, float time)
        {
            float phase = time / RunLength * 2f * Mathf.PI;
            float stride = Mathf.Cos(phase);
            float bounce = RunBounce(phase);
            pose.MoveHips(new Vector3(-0.015f * Wave(phase), -0.045f + 0.012f * bounce, 0f), 9f, 14f * stride, -5f * Wave(phase));
            pose.Chest(15f - 3f * bounce, -27f * stride, 7f * Wave(phase));
            pose.TurnHead(-15f - 3f * RunBounce(phase - 0.4f), 13f * stride, -5f * Wave(phase - 0.5f));
            pose.Shrug(-5f + 2f * bounce);
            RunArm(pose, Left, -stride);
            RunArm(pose, Right, stride);
            RunFoot(pose, Left, phase);
            RunFoot(pose, Right, phase + Mathf.PI);
            pose.Tail(phase - 0.6f, 14f, -2f, 5f);
            pose.Tongue(phase, 8f, -10f, 8f);
            pose.Body(0.04f * Mathf.Max(0f, bounce), 1f + 0.03f * bounce);
        }

        /// <summary>걸음마다 한 번 오르내린다. 1은 가장 높을 때, -1은 디딘 뒤 가장 눌렸을 때다.</summary>
        private static float RunBounce(float phase) =>
            Keys(Mathf.Repeat(phase / Mathf.PI + 0.1f, 1f), 0f, 1f, 0.35f, -1f, 1f, 1f);

        private static void RunArm(CharacterPose pose, int side, float swing) =>
            pose.Arm(side, 60f - 6f * Mathf.Abs(swing), 10f + 50f * swing, 46f + 18f * swing);

        /// <summary>반 바퀴는 땅을 뒤로 밀고, 반 바퀴는 뒤로 차올렸다가 앞으로 뻗는다.</summary>
        private static void RunFoot(CharacterPose pose, int side, float phase)
        {
            float cycle = Mathf.Repeat(phase / (2f * Mathf.PI), 1f);
            float forward = Keys(cycle, 0f, 0.15f, 0.25f, 0f, 0.5f, -0.19f, 0.68f, -0.13f, 0.9f, 0.17f, 1f, 0.15f);
            float height = Keys(cycle, 0f, 0f, 0.4f, 0f, 0.5f, 0.03f, 0.68f, 0.14f, 0.88f, 0.06f, 1f, 0f);
            float pitch = Keys(cycle, 0f, -18f, 0.12f, 0f, 0.35f, 8f, 0.52f, 50f, 0.68f, 54f, 0.9f, -20f, 1f, -18f);
            pose.PlantFoot(side, forward, height, pitch);
        }

        /// <summary>발뒤꿈치로 버티며 멈추고, 머리와 팔이 앞으로 한 번 쏠렸다가 축 처진 대기 자세로 온다.</summary>
        private static void Stop(CharacterPose pose, float time)
        {
            float skid = Keys(time, 0f, 0.4f, 0.09f, 1f, 0.2f, 0.75f, 0.32f, 0f);
            pose.MoveHips(new Vector3(0f, -0.022f - 0.035f * skid, -0.055f * skid),
                Keys(time, 0f, 4f, 0.09f, -11f, 0.25f, 4f, 0.42f, 0f));
            pose.Chest(Keys(time, 0f, 12f, 0.11f, 4f, 0.27f, 16f, 0.42f, 9f));
            pose.TurnHead(Keys(time, 0f, -13f, 0.12f, 6f, 0.27f, -8f, 0.42f, -5f));
            pose.Shrug(-5f);
            float arms = Keys(time, 0.02f, 0f, 0.15f, 1f, 0.42f, 0f);
            pose.Arm(Left, 65f - 20f * skid, 10f + 42f * arms, 22f);
            pose.Arm(Right, 65f - 20f * skid, 10f + 36f * arms, 22f);
            pose.PlantFoot(Left, 0.13f * skid, 0.015f * skid, -26f * skid);
            pose.PlantFoot(Right, 0.08f * skid, 0.01f * skid, -20f * skid);
            pose.Tail(0f, 0f, Keys(time, 0f, 0f, 0.16f, 18f, 0.42f, 0f));
            pose.Tongue(0f, 0f, Keys(time, 0f, -10f, 0.14f, -26f, 0.42f, 0f), 0f);
            pose.Body(0f, Keys(time, 0f, 1f, 0.1f, 0.9f, 0.27f, 1.03f, 0.42f, 1f));
        }

        /// <summary>엉덩이를 대고 다리를 앞으로 뻗은 자세. 앉아서 하는 동작이 모두 여기서 출발한다.</summary>
        private static void SitDown(CharacterPose pose, float lean, float roll, float legKick)
        {
            pose.MoveHips(new Vector3(0f, -SitDrop, 0f), -6f + lean, 0f, roll);
            pose.Leg(Left, 74f + lean + legKick, 14f, 12f, -10f);
            pose.Leg(Right, 74f + lean - legKick, 14f, 12f, -10f);
        }

        /// <summary>발을 번갈아 까딱이며 앉아 쉰다.</summary>
        private static void Sit(CharacterPose pose, float time)
        {
            float phase = time / IdleLength * 2f * Mathf.PI;
            float breath = Wave(phase * 2f);
            SitDown(pose, 0f, 0f, 6f * Wave(phase * 2f));
            pose.Chest(4f - 2f * breath, 0f, 2f * Wave(phase));
            pose.TurnHead(2f * Wave(phase * 2f - 0.9f), 0f, 5f * Wave(phase - 0.5f));
            pose.Shrug(2f * breath);
            pose.Arms(62f + 2f * breath, 34f, 26f);
            pose.Tail(phase * 2f, 12f);
            pose.Body(0f, 1f);
        }

        /// <summary>조금 졸다가 0.4에서 화들짝 깨고, 다시 졸아 다 잠든다. 화면이 이 값만큼 어두워진다.</summary>
        private static float GetDrowsiness(float time)
        {
            if (time <= 2.5f)
                return 0.4f * Mathf.Pow(time / 2.5f, 3f);
            if (time <= 2.7f)
                return Mathf.Lerp(0.4f, 0.1f, (time - 2.5f) / 0.2f);
            return 0.1f + 0.9f * Mathf.Pow(Mathf.Max(0f, time - 3.5f) / 2.5f, 3f);
        }

        /// <summary>
        /// 꾸벅꾸벅 존다. 고개가 툭 떨어졌다가 반쯤 들리기를 되풀이하고, 2.5초에 화들짝 들고 두리번거린 뒤 다시 무너진다.
        /// </summary>
        private static void Doze(CharacterPose pose, float time)
        {
            float nod = Keys(time, 0f, 0f, 0.7f, 8f, 1f, 17f, 1.3f, 9f, 1.85f, 28f, 2.1f, 20f, 2.48f, 42f, 2.62f, -16f, 2.85f, 2f,
                3.4f, 3f, 3.9f, 17f, 4.15f, 9f, 4.75f, 33f, 5f, 26f, 5.5f, 45f, 5.7f, 42f, 6f, SleepNod);
            float slump = Keys(time, 0f, 0f, 2.45f, 13f, 2.64f, -9f, 2.9f, 0f, 3.5f, 1f, 6f, SleepSlump);
            float roll = Keys(time, 0f, 0f, 1.1f, -3f, 2.45f, 8f, 2.64f, -3f, 2.9f, 0f, 3.5f, 0f, 4.6f, -5f, 6f, SleepRoll);
            float look = Keys(time, 2.6f, 0f, 2.8f, 16f, 3.05f, -14f, 3.3f, 0f);
            float jolt = Keys(time, 2.48f, 0f, 2.62f, 1f, 2.95f, 0f);
            float droop = Keys(time, 0f, 0f, 2.45f, 0.5f, 2.62f, 0f, 3.5f, 0f, 6f, 1f);
            SitDown(pose, slump * 0.3f, roll * 0.3f, 10f * jolt * Mathf.Sin(time * 30f));
            pose.Chest(4f + slump, look * 0.4f, roll * 0.6f);
            pose.TurnHead(nod, look, roll * 1.2f);
            pose.Shrug(14f * jolt - 6f * droop);
            pose.Arm(Left, 62f + 8f * droop - 24f * jolt, 34f - 16f * droop + 22f * jolt, 26f - 14f * droop + 30f * jolt);
            pose.Arm(Right, 62f + 8f * droop - 24f * jolt, 34f - 16f * droop + 22f * jolt, 26f - 14f * droop + 30f * jolt);
            pose.Tail(0f, 0f, -5f * droop + 24f * jolt);
            pose.Body(0.03f * jolt, 1f - 0.05f * droop + 0.07f * jolt);
        }

        private const float SleepNod = 46f;
        private const float SleepSlump = 22f;
        private const float SleepRoll = -8f;

        /// <summary>고개를 떨군 채 깊게 숨 쉬며 천천히 좌우로 기운다. Doze의 끝 자세에서 이어진다.</summary>
        private static void Sleep(CharacterPose pose, float time)
        {
            float phase = time / SleepLength * 2f * Mathf.PI;
            float breath = 0.5f - 0.5f * Mathf.Cos(phase * 2f);
            float roll = SleepRoll * Mathf.Cos(phase);
            float slump = SleepSlump - 5f * breath;
            SitDown(pose, slump * 0.3f, roll * 0.3f, 0f);
            pose.Chest(4f + slump, 0f, roll * 0.6f);
            pose.TurnHead(SleepNod - 6f * breath, 0f, roll * 1.2f);
            pose.Shrug(-6f + 8f * breath);
            pose.Arms(70f - 3f * breath, 18f, 12f);
            pose.Tail(0f, 0f, -5f + 4f * breath);
            pose.Body(0f, 0.95f + 0.05f * breath);
        }

        /// <summary>움찔 웅크렸다가 만세를 하며 튀어 오르고, 털썩 앉아 고개를 턴다.</summary>
        private static void Startle(CharacterPose pose, float time)
        {
            float fling = Keys(time, 0f, 0f, 0.05f, -0.15f, 0.14f, 1f, 0.28f, 0.8f, 0.42f, 0f);
            float shake = Mathf.Sin(time * 42f) * Keys(time, 0.1f, 0f, 0.2f, 1f, 0.45f, 0.6f, 0.65f, 0f);
            SitDown(pose, -10f * fling, 0f, 26f * shake * fling);
            pose.Chest(4f - 14f * fling);
            pose.TurnHead(Keys(time, 0f, 18f, 0.12f, -20f, 0.3f, -8f, 0.42f, 14f, 0.7f, 0f), 12f * shake);
            pose.Shrug(18f * fling);
            pose.Arm(Left, 62f - 105f * fling, 34f - 20f * fling, 26f + 14f * shake);
            pose.Arm(Right, 62f - 105f * fling, 34f - 20f * fling, 26f - 14f * shake);
            pose.Tail(0f, 0f, 30f * fling);
            pose.Tongue(0f, 0f, -30f * fling, 0f);
            pose.Body(Keys(time, 0.04f, 0f, 0.17f, 0.34f, 0.31f, 0f, 0.39f, 0.05f, 0.46f, 0f),
                Keys(time, 0f, 0.9f, 0.05f, 0.8f, 0.14f, 1.2f, 0.27f, 1.08f, 0.34f, 0.8f, 0.46f, 1.05f, 0.6f, 1f));
        }

        /// <summary>
        /// 앞에서 부딪쳤다. 0.1초 납작하게 눌리고(PlayerBodyMotion.HitPause), 뒤로 날아 0.5초에 엉덩방아를 찧고, 어질어질하다 일어난다.
        /// </summary>
        private static void CrashBack(CharacterPose pose, float time)
        {
            float sitting = Keys(time, 0.2f, 0f, 0.5f, 1f, 0.95f, 1f, 1.14f, 0f);
            float dizzy = Keys(time, 0.55f, 0f, 0.7f, 1f, 0.95f, 0.8f, 1.2f, 0f);
            float circle = time * 13f;
            pose.MoveHips(new Vector3(0f, -0.022f - 0.035f * Keys(time, 0f, 0f, 0.06f, 1f, 0.16f, 0f) - 0.2f * sitting, 0f),
                Keys(time, 0f, 0f, 0.06f, 12f, 0.12f, 6f, 0.28f, -48f, 0.5f, -16f, 0.56f, -20f, 0.75f, -6f, 0.98f, 14f, 1.2f, 0f),
                0f, 5f * dizzy * Mathf.Sin(circle));
            pose.Chest(Keys(time, 0f, 2f, 0.06f, 20f, 0.28f, 8f, 0.5f, 6f, 0.56f, 20f, 0.8f, 4f, 0.98f, 16f, 1.2f, 2f),
                0f, 9f * dizzy * Mathf.Sin(circle));
            // 머리는 몸보다 늦는다. 눌릴 때 앞으로, 날아갈 때도 앞에 남고, 찧고 나서야 떨어진다.
            pose.TurnHead(Keys(time, 0f, -2f, 0.07f, -26f, 0.22f, 34f, 0.46f, 6f, 0.58f, 32f, 0.72f, -4f, 1f, -14f, 1.2f, -2f) +
                          11f * dizzy * Mathf.Cos(circle), 0f, 17f * dizzy * Mathf.Sin(circle));
            pose.Shrug(Keys(time, 0f, 0f, 0.06f, 14f, 0.3f, 8f, 0.6f, 0f));
            float lower = Keys(time, 0f, 58f, 0.06f, 30f, 0.26f, 2f, 0.44f, -12f, 0.56f, 62f, 0.95f, 58f, 1.2f, 58f);
            float forward = Keys(time, 0f, 6f, 0.06f, 44f, 0.26f, 62f, 0.44f, 40f, 0.56f, -24f, 0.95f, -18f, 1.08f, 34f, 1.2f, 6f);
            pose.Arm(Left, lower, forward, 22f);
            pose.Arm(Right, lower + 6f * dizzy, forward - 6f * dizzy, 22f);
            float legs = Keys(time, 0.08f, 0f, 0.28f, 66f, 0.44f, 92f, 0.54f, 104f, 0.68f, 80f, 0.93f, 78f, 1.12f, 0f);
            float knees = Keys(time, 0.08f, 0f, 0.28f, 34f, 0.5f, 6f, 0.58f, 22f, 0.72f, 8f, 0.93f, 34f, 1.02f, 56f, 1.14f, 0f);
            pose.Leg(Left, legs + 6f * Keys(time, 0.15f, 0f, 0.3f, 1f, 0.5f, 0f), knees, 14f * sitting, -14f * sitting);
            pose.Leg(Right, legs - 14f * Keys(time, 0.15f, 0f, 0.3f, 1f, 0.5f, 0f), knees, 14f * sitting, -14f * sitting);
            pose.Tail(circle, 10f * dizzy, Keys(time, 0f, 0f, 0.2f, 14f, 0.44f, 30f, 0.6f, 18f, 0.95f, 8f, 1.2f, 0f));
            pose.Tongue(circle, 10f * dizzy, Keys(time, 0f, 0f, 0.24f, -40f, 0.56f, 16f, 0.75f, 0f), 0f);
            pose.Body(Keys(time, 0.1f, 0f, 0.29f, 0.5f, 0.5f, 0f, 0.58f, 0.06f, 0.66f, 0f, 1f, 0f, 1.09f, 0.07f, 1.18f, 0f),
                Keys(time, 0f, 1f, 0.04f, 0.68f, 0.1f, 0.72f, 0.18f, 1.18f, 0.44f, 1.06f, 0.53f, 0.76f, 0.63f, 1.06f, 0.74f, 1f,
                    0.99f, 0.88f, 1.09f, 1.08f, 1.2f, 1f));
        }

        /// <summary>뒤에서 부딪쳤다. 앞으로 날아 배로 떨어지고, 다리가 뒤늦게 떨어진 뒤 짚고 일어난다.</summary>
        private static void CrashForward(CharacterPose pose, float time)
        {
            float lying = Keys(time, 0.12f, 0f, 0.44f, 1f, 0.86f, 1f, 1.1f, 0f);
            pose.MoveHips(new Vector3(0f, -0.022f - 0.035f * Keys(time, 0f, 0f, 0.06f, 1f, 0.16f, 0f) - 0.1f * lying, 0f),
                Keys(time, 0f, 0f, 0.06f, -14f, 0.12f, -4f, 0.3f, 58f, 0.46f, 82f, 0.56f, 76f, 0.66f, 80f, 0.84f, 78f, 1f, 24f, 1.2f, 0f));
            pose.Chest(Keys(time, 0f, 2f, 0.06f, -22f, 0.3f, -10f, 0.46f, 4f, 0.8f, 0f, 0.92f, -16f, 1.02f, 14f, 1.2f, 2f));
            float shake = Mathf.Sin(time * 32f) * Keys(time, 0.95f, 0f, 1.03f, 1f, 1.22f, 0f);
            pose.TurnHead(Keys(time, 0f, -2f, 0.07f, 26f, 0.22f, -42f, 0.42f, -66f, 0.5f, -52f, 0.6f, -64f, 0.84f, -60f, 1f, -10f, 1.2f, -2f),
                14f * shake);
            float lower = Keys(time, 0f, 58f, 0.06f, 32f, 0.3f, 14f, 0.46f, 4f, 0.7f, 10f, 0.86f, 44f, 1.2f, 58f);
            float forward = Keys(time, 0f, 6f, 0.06f, -46f, 0.24f, 60f, 0.46f, 74f, 0.7f, 66f, 0.86f, 70f, 1f, 30f, 1.2f, 6f);
            pose.Arm(Left, lower, forward, 18f);
            pose.Arm(Right, lower, forward, 18f);
            float legs = Keys(time, 0.08f, 0f, 0.26f, -22f, 0.46f, -4f, 0.8f, 4f, 0.96f, 44f, 1.14f, 0f);
            float knees = Keys(time, 0.08f, 0f, 0.26f, 34f, 0.44f, 18f, 0.55f, 74f, 0.7f, 6f, 0.82f, 6f, 0.97f, 54f, 1.14f, 0f);
            pose.Leg(Left, legs, knees, 6f * lying, 40f * lying);
            pose.Leg(Right, legs, knees * 0.8f, 6f * lying, 40f * lying);
            pose.Tail(time * 9f, 6f * lying, Keys(time, 0f, 0f, 0.24f, 18f, 0.5f, -24f, 0.66f, 6f, 1.2f, 0f));
            pose.Tongue(0f, 0f, Keys(time, 0f, 0f, 0.3f, 24f, 0.5f, -36f, 0.7f, -8f, 1.2f, 0f), 0f);
            pose.Body(Keys(time, 0.1f, 0f, 0.27f, 0.42f, 0.45f, 0f, 0.53f, 0.05f, 0.61f, 0f, 0.98f, 0f, 1.08f, 0.07f, 1.18f, 0f),
                Keys(time, 0f, 1f, 0.04f, 0.68f, 0.1f, 0.72f, 0.18f, 1.14f, 0.4f, 1f, 0.49f, 0.8f, 0.6f, 1.04f, 0.7f, 1f, 0.98f, 0.88f,
                    1.08f, 1.08f, 1.2f, 1f));
        }

        /// <summary>두 발이 앞으로 솟구치고 등으로 떨어져, 팔다리를 버둥거리며 미끄러지다 일어난다.</summary>
        private static void Slip(CharacterPose pose, float time)
        {
            float down = Keys(time, 0.08f, 0f, 0.4f, 1f, 1.12f, 1f, 1.34f, 0f);
            float flail = Keys(time, 0.05f, 0f, 0.2f, 1f, 0.9f, 0.55f, 1.12f, 0f);
            float paddle = Mathf.Sin(time * 24f) * flail;
            pose.MoveHips(new Vector3(0f, -0.022f - 0.19f * down, 0f),
                Keys(time, 0f, 4f, 0.2f, -58f, 0.4f, -52f, 0.5f, -40f, 0.9f, -34f, 1.18f, 14f, 1.4f, 0f), 0f, 7f * paddle);
            pose.Chest(Keys(time, 0f, 4f, 0.18f, -12f, 0.4f, 8f, 0.52f, 20f, 0.95f, 14f, 1.18f, 16f, 1.4f, 2f), 10f * paddle);
            pose.TurnHead(Keys(time, 0f, -4f, 0.18f, 30f, 0.4f, 4f, 0.5f, 34f, 0.7f, 20f, 1f, 8f, 1.18f, -14f, 1.4f, -2f), 0f, 9f * paddle);
            pose.Arm(Left, 58f - 62f * flail, 6f + 30f * flail + 46f * paddle, 22f);
            pose.Arm(Right, 58f - 62f * flail, 6f + 30f * flail - 46f * paddle, 22f);
            float legs = Keys(time, 0f, 0f, 0.16f, 58f, 0.4f, 74f, 0.5f, 62f, 0.95f, 66f, 1.12f, 74f, 1.32f, 0f);
            float knees = Keys(time, 0f, 10f, 0.16f, 6f, 0.5f, 20f, 0.95f, 14f, 1.18f, 56f, 1.34f, 0f);
            pose.Leg(Left, legs + 24f * paddle, knees, 10f * down, -14f * down);
            pose.Leg(Right, legs - 24f * paddle, knees, 10f * down, -14f * down);
            pose.Tail(time * 14f, 12f * flail, Keys(time, 0f, 0f, 0.2f, 26f, 0.5f, 34f, 0.95f, 28f, 1.4f, 0f));
            pose.Tongue(time * 14f, 10f * flail, -20f * flail, 0f);
            pose.Body(Keys(time, 0.02f, 0f, 0.19f, 0.36f, 0.4f, 0f, 0.48f, 0.05f, 0.56f, 0f, 1.2f, 0f, 1.29f, 0.06f, 1.38f, 0f),
                Keys(time, 0f, 1f, 0.12f, 1.14f, 0.34f, 1f, 0.43f, 0.78f, 0.54f, 1.05f, 0.66f, 1f, 1.18f, 0.88f, 1.29f, 1.07f, 1.42f, 1f));
        }

        /// <summary>두 손을 앞으로 내밀어 물건을 잡는다. 다리는 아래층의 동작을 그대로 쓴다.</summary>
        private static void Carry(CharacterPose pose, float time)
        {
            pose.Shrug(3f * Wave(time * 2f * Mathf.PI));
            pose.Arms(62f, 62f, 34f);
        }

        /// <summary>두 손을 머리 뒤로 젖혔다가 앞으로 내던진다.</summary>
        private static void Throw(CharacterPose pose, float time)
        {
            float forward = Keys(time, 0f, 62f, 0.08f, 175f, 0.18f, 60f, 0.26f, 24f, 0.4f, 40f);
            pose.Chest(Keys(time, 0f, 4f, 0.08f, -20f, 0.19f, 30f, 0.28f, 22f, 0.4f, 4f));
            pose.TurnHead(Keys(time, 0f, -4f, 0.1f, 8f, 0.21f, -22f, 0.4f, -4f));
            pose.Shrug(Keys(time, 0f, 0f, 0.08f, 12f, 0.24f, 0f));
            pose.Arms(62f, forward, Keys(time, 0f, 34f, 0.08f, 50f, 0.18f, 6f, 0.4f, 30f));
        }

        /// <summary>숨을 들이쉬며 어깨를 올리고 오른팔로 볼의 땀을 훔친 뒤, 한숨과 함께 축 늘어진다. 뛰는 다리 위에 겹치므로 상체만 쓴다.</summary>
        private static void Cheer(CharacterPose pose, float time)
        {
            float inhale = Keys(time, 0f, 0f, 0.22f, 1f, 0.5f, 0.8f, 0.68f, 0f);
            float sigh = Keys(time, 0.5f, 0f, 0.7f, 1f, 0.9f, 0.6f);
            float wipe = Keys(time, 0f, 0f, 0.2f, 1f, 0.52f, 1f, 0.7f, 0f);
            float sweep = Keys(time, 0.2f, 1f, 0.5f, -1f);
            pose.Chest(14f - 10f * inhale + 4f * sigh);
            pose.TurnHead(-15f - 2f * inhale + 9f * sigh, 7f * sweep * wipe);
            pose.Shrug(-4f + 14f * inhale - 6f * sigh);
            pose.Arm(Left, 64f + 4f * sigh, 8f, 30f);
            pose.Arm(Right, 64f - 66f * wipe, 8f + 112f * wipe, 30f + (62f - 22f * sweep) * wipe);
        }
    }
}
