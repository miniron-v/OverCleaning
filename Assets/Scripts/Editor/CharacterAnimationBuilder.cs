using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace OverCleaning.EditorTools
{
    /// <summary>
    /// 캐릭터의 본 애니메이션 클립과 컨트롤러를 만든다. 동작은 CharacterMotions에 있고, 뼈대 이름이 달라 캐릭터마다 클립을 따로 굽는다.
    /// 다시 만들면 클립을 애니메이션 창에서 고친 것은 사라진다.
    /// </summary>
    internal static class CharacterAnimationBuilder
    {
        private const string ModelFolder = "Assets/Models/Characters";
        private const string AnimationFolder = ModelFolder + "/Animations";
        private const int SamplesPerSecond = 60;

        /// <summary>키를 줄여도 되는 오차. 회전은 약 0.8도다.</summary>
        private const float RotationTolerance = 0.007f;
        /// <summary>뼈대가 100배로 커져 있어 골반의 위치는 1/100 단위다.</summary>
        private const float HipsTolerance = 0.00002f;
        private const float HeightTolerance = 0.002f;
        private const float ScaleTolerance = 0.2f;

        private static readonly (string Name, string Armature, string[] Tail, string[] Tongue)[] Characters =
        {
            ("Cat", "cat", new[] { "spine.007", "spine.008", "spine.009", "spine.010" }, new string[0]),
            ("Dog", "dog", new[] { "spine.007", "spine.008", "spine.009" }, new[] { "spine.010", "spine.011", "spine.012" }),
            ("Hamster", "hamster", new[] { "spine.007", "spine.008" }, new string[0]),
            ("Lizard", "lizard", new[] { "spine.007", "spine.008", "spine.009", "spine.010" },
                new[] { "spine.011", "spine.012", "spine.013", "spine.014" }),
            ("Sheep", "sheep", new[] { "spine.007", "spine.008" }, new string[0]),
        };

        [MenuItem("OverCleaning/Build Character Animations")]
        public static void Build()
        {
            if (!AssetDatabase.IsValidFolder(AnimationFolder))
                AssetDatabase.CreateFolder(ModelFolder, "Animations");

            foreach ((string name, string armature, string[] tail, string[] tongue) in Characters)
            {
                string folder = $"{AnimationFolder}/{name}";
                if (!AssetDatabase.IsValidFolder(folder))
                    AssetDatabase.CreateFolder(AnimationFolder, name);

                GameObject model = UnityEngine.Object.Instantiate(
                    AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelFolder}/WASDQE_char_{armature}_rig.fbx"));
                model.hideFlags = HideFlags.HideAndDontSave;
                var clips = new Dictionary<string, AnimationClip>();
                try
                {
                    var pose = new CharacterPose(model, armature, tail, tongue);
                    foreach (CharacterMotion motion in CharacterMotions.All)
                        clips[motion.Name] = BakeClip(model.transform, pose, motion, $"{folder}/{motion.Name}.anim");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(model);
                }
                BuildController(AssetDatabase.LoadAssetAtPath<AnimatorController>($"{ModelFolder}/{name}.controller"), clips);
            }
            AssetDatabase.SaveAssets();
        }

        private static AnimationClip BakeClip(Transform root, CharacterPose pose, CharacterMotion motion, string path)
        {
            int count = Mathf.RoundToInt(motion.Duration * SamplesPerSecond) + 1;
            var channels = new List<Channel>();
            foreach (KeyValuePair<string, Transform> pair in pose.Bones)
            {
                if (motion.Bones == null || Array.IndexOf(motion.Bones, pair.Key) >= 0)
                    channels.Add(new Channel(pair.Value, "m_LocalRotation", "xyzw", RotationTolerance,
                        transform => ToVector(transform.localRotation)));
            }
            if (motion.Bones == null)
                channels.Add(new Channel(pose.Bones[CharacterPose.Hips], "m_LocalPosition", "xyz", HipsTolerance,
                    transform => transform.localPosition));
            if (motion.MovesBody)
            {
                channels.Add(new Channel(pose.Armature, "m_LocalPosition", "xyz", HeightTolerance,
                    transform => transform.localPosition));
                channels.Add(new Channel(pose.Armature, "m_LocalScale", "xyz", ScaleTolerance,
                    transform => transform.localScale));
            }

            for (int index = 0; index < count; index++)
            {
                pose.Reset();
                motion.Animate(pose, motion.Duration * index / (count - 1));
                foreach (Channel channel in channels)
                    channel.Samples.Add(channel.Read(channel.Target));
            }

            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (clip == null)
            {
                clip = new AnimationClip();
                AssetDatabase.CreateAsset(clip, path);
            }
            clip.ClearCurves();
            clip.frameRate = SamplesPerSecond;

            var bindings = new List<EditorCurveBinding>();
            var curves = new List<AnimationCurve>();
            foreach (Channel channel in channels)
            {
                string bonePath = AnimationUtility.CalculateTransformPath(channel.Target, root);
                AnimationCurve[] reduced = Reduce(channel, motion.Duration, motion.IsLooping);
                for (int axis = 0; axis < reduced.Length; axis++)
                {
                    bindings.Add(EditorCurveBinding.FloatCurve(bonePath, typeof(Transform),
                        $"{channel.Property}.{channel.Axes[axis]}"));
                    curves.Add(reduced[axis]);
                }
            }
            if (motion.Drowsiness != null)
            {
                var drowsiness = new AnimationCurve();
                for (int index = 0; index < count; index += 6)
                {
                    float time = motion.Duration * index / (count - 1);
                    drowsiness.AddKey(new Keyframe(time, motion.Drowsiness(time)));
                }
                for (int index = 0; index < drowsiness.length; index++)
                {
                    AnimationUtility.SetKeyLeftTangentMode(drowsiness, index, AnimationUtility.TangentMode.Linear);
                    AnimationUtility.SetKeyRightTangentMode(drowsiness, index, AnimationUtility.TangentMode.Linear);
                }
                bindings.Add(EditorCurveBinding.FloatCurve("", typeof(Animator), "Drowsiness"));
                curves.Add(drowsiness);
            }
            AnimationUtility.SetEditorCurves(clip, bindings.ToArray(), curves.ToArray());

            AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = motion.IsLooping;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            EditorUtility.SetDirty(clip);
            return clip;
        }

        private sealed class Channel
        {
            internal readonly Transform Target;
            internal readonly string Property;
            internal readonly string Axes;
            internal readonly float Tolerance;
            internal readonly Func<Transform, Vector4> Read;
            internal readonly List<Vector4> Samples = new List<Vector4>();

            internal Channel(Transform target, string property, string axes, float tolerance, Func<Transform, Vector4> read)
            {
                Target = target;
                Property = property;
                Axes = axes;
                Tolerance = tolerance;
                Read = read;
            }
        }

        /// <summary>
        /// 촘촘히 잰 값에서 꼭 필요한 키만 남긴다. 처음과 끝에서 시작해 가장 어긋나는 곳에 키를 더한다.
        /// 애니메이션 창에서 손볼 수 있을 만큼만 키가 남는다.
        /// </summary>
        private static AnimationCurve[] Reduce(Channel channel, float duration, bool isLooping)
        {
            List<Vector4> samples = channel.Samples;
            int last = samples.Count - 1;
            float step = duration / last;
            // 같은 회전도 부호가 뒤집힌 값으로 나올 수 있다. 이어지게 맞춘다.
            if (channel.Axes.Length == 4)
            {
                for (int index = 1; index <= last; index++)
                {
                    if (Vector4.Dot(samples[index - 1], samples[index]) < 0f)
                        samples[index] = -samples[index];
                }
            }

            Vector4 Slope(int index)
            {
                if (index > 0 && index < last)
                    return (samples[index + 1] - samples[index - 1]) / (2f * step);
                if (isLooping)
                    return (samples[1] - samples[0] + samples[last] - samples[last - 1]) / (2f * step);
                return index == 0 ? (samples[1] - samples[0]) / step : (samples[last] - samples[last - 1]) / step;
            }

            var keys = new SortedSet<int> { 0, last };
            var pending = new Stack<(int From, int To)>();
            pending.Push((0, last));
            while (pending.Count > 0)
            {
                (int from, int to) = pending.Pop();
                float length = (to - from) * step;
                float worst = channel.Tolerance;
                int worstIndex = -1;
                for (int index = from + 1; index < to; index++)
                {
                    float t = (float)(index - from) / (to - from);
                    float t2 = t * t;
                    float t3 = t2 * t;
                    Vector4 value = (2f * t3 - 3f * t2 + 1f) * samples[from] + (t3 - 2f * t2 + t) * length * Slope(from) +
                                    (3f * t2 - 2f * t3) * samples[to] + (t3 - t2) * length * Slope(to);
                    float error = Vector4.Distance(value, samples[index]);
                    if (error <= worst)
                        continue;
                    worst = error;
                    worstIndex = index;
                }
                if (worstIndex < 0)
                    continue;
                keys.Add(worstIndex);
                pending.Push((from, worstIndex));
                pending.Push((worstIndex, to));
            }

            var curves = new AnimationCurve[channel.Axes.Length];
            for (int axis = 0; axis < curves.Length; axis++)
            {
                var frames = new List<Keyframe>();
                foreach (int index in keys)
                {
                    float slope = Slope(index)[axis];
                    frames.Add(new Keyframe(index * step, samples[index][axis], slope, slope));
                }
                curves[axis] = new AnimationCurve(frames.ToArray());
            }
            return curves;
        }

        private static Vector4 ToVector(Quaternion rotation) =>
            new Vector4(rotation.x, rotation.y, rotation.z, rotation.w);

        /// <summary>
        /// 다리까지 쓰는 동작은 첫 층에, 물건을 든 팔과 던지기·한숨 돌리기처럼 걸으면서도 하는 상체 동작은 위층에 둔다.
        /// 위층의 빈 상태는 아무것도 덮지 않는다.
        /// </summary>
        private static void BuildController(AnimatorController controller, Dictionary<string, AnimationClip> clips)
        {
            while (controller.layers.Length > 0)
                controller.RemoveLayer(0);
            while (controller.parameters.Length > 0)
                controller.RemoveParameter(0);

            foreach (string flag in new[] { "IsWalking", "IsSitting", "IsDozing", "IsCarrying" })
                controller.AddParameter(flag, AnimatorControllerParameterType.Bool);
            controller.AddParameter("Startle", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Drowsiness", AnimatorControllerParameterType.Float);
            controller.AddParameter(new AnimatorControllerParameter
                { name = "RunSpeed", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });

            AnimatorStateMachine body = AddLayer(controller, "Base Layer");
            AnimatorState idle = AddState(body, clips, "Idle", 0, 0);
            AnimatorState run = AddState(body, clips, "Run", 1, 0);
            AnimatorState stop = AddState(body, clips, "Stop", 1, 1);
            AnimatorState sit = AddState(body, clips, "Sit", 0, 2);
            AnimatorState doze = AddState(body, clips, "Doze", 1, 2);
            AnimatorState sleep = AddState(body, clips, "Sleep", 2, 2);
            AnimatorState startle = AddState(body, clips, "Startle", 1, 3);
            body.defaultState = idle;
            run.speedParameter = "RunSpeed";
            run.speedParameterActive = true;

            foreach (AnimatorState state in new[] { idle, run, stop })
                AddTransition(state, sit, 0.12f, "IsSitting", true);
            AddTransition(idle, run, 0.08f, "IsWalking", true);
            AddTransition(run, stop, 0.05f, "IsWalking", false);
            AddTransition(stop, run, 0.06f, "IsWalking", true);
            AddExit(stop, idle, 0.1f);
            AddTransition(sit, idle, 0.12f, "IsSitting", false);
            AddTransition(sit, doze, 0.25f, "IsDozing", true);
            AddTransition(doze, sit, 0.2f, "IsDozing", false);
            AddExit(doze, sleep, 0f);
            AddTransition(sleep, sit, 0.2f, "IsDozing", false);
            AnimatorStateTransition startled = body.AddAnyStateTransition(startle);
            startled.AddCondition(AnimatorConditionMode.If, 0f, "Startle");
            startled.hasExitTime = false;
            startled.duration = 0.03f;
            startled.canTransitionToSelf = false;
            AddExit(startle, sit, 0.1f);

            // 부딪치고 미끄러지는 것은 PlayerBodyMotion이 상태를 바로 튼다.
            string[] knocks = { "CrashBack", "CrashForward", "Slip" };
            for (int index = 0; index < knocks.Length; index++)
                AddExit(AddState(body, clips, knocks[index], 3, index), idle, 0.1f);

            AnimatorStateMachine carry = AddLayer(controller, "Carry");
            AnimatorState emptyHands = carry.AddState("Empty");
            AnimatorState carrying = AddState(carry, clips, "Carry", 1, 0);
            AddTransition(emptyHands, carrying, 0.12f, "IsCarrying", true);
            AddTransition(carrying, emptyHands, 0.12f, "IsCarrying", false);

            AnimatorStateMachine action = AddLayer(controller, "Action");
            AnimatorState empty = action.AddState("Empty");
            AddExit(AddState(action, clips, "Throw", 1, 0), empty, 0.1f);
            AddExit(AddState(action, clips, "Cheer", 1, 1), empty, 0.1f);
            EditorUtility.SetDirty(controller);
        }

        private static AnimatorStateMachine AddLayer(AnimatorController controller, string name)
        {
            controller.AddLayer(name);
            AnimatorControllerLayer[] layers = controller.layers;
            layers[layers.Length - 1].defaultWeight = 1f;
            controller.layers = layers;
            return layers[layers.Length - 1].stateMachine;
        }

        private static AnimatorState AddState(AnimatorStateMachine machine, Dictionary<string, AnimationClip> clips,
            string name, int column, int row)
        {
            AnimatorState state = machine.AddState(name, new Vector3(250f + column * 230f, row * 80f, 0f));
            state.motion = clips[name];
            return state;
        }

        private static void AddTransition(AnimatorState from, AnimatorState to, float duration, string flag, bool value)
        {
            AnimatorStateTransition transition = from.AddTransition(to);
            transition.AddCondition(value ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot, 0f, flag);
            transition.hasExitTime = false;
            transition.hasFixedDuration = true;
            transition.duration = duration;
        }

        /// <summary>클립이 끝나는 때에 맞춰 넘어간다.</summary>
        private static void AddExit(AnimatorState from, AnimatorState to, float duration)
        {
            AnimatorStateTransition transition = from.AddTransition(to);
            transition.hasExitTime = true;
            transition.exitTime = 1f - duration / from.motion.averageDuration;
            transition.hasFixedDuration = true;
            transition.duration = duration;
        }
    }
}
