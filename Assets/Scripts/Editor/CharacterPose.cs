using System.Collections.Generic;
using UnityEngine;

namespace OverCleaning.EditorTools
{
    /// <summary>
    /// 캐릭터 뼈대에 자세를 잡는다. 팔을 벌리고 선 바인드 포즈가 기준이고, 각도는 모두 캐릭터 축으로 말한다.
    /// x가 +면 앞으로 숙이고, y가 +면 왼쪽이 앞으로 나오게 돌고, z가 +면 왼쪽으로 기운다.
    /// </summary>
    internal sealed class CharacterPose
    {
        internal const string Hips = "spine";
        internal const string LowerChest = "spine.002";
        internal const string UpperChest = "spine.003";
        internal const string Neck = "spine.004";
        internal const string Head = "spine.006";
        internal const int Left = -1;
        internal const int Right = 1;

        private readonly Dictionary<string, Transform> _bones = new Dictionary<string, Transform>();
        private readonly Dictionary<string, Quaternion> _restWorld = new Dictionary<string, Quaternion>();
        private readonly Dictionary<string, Quaternion> _restLocal = new Dictionary<string, Quaternion>();
        private readonly string[] _tail;
        private readonly string[] _tongue;
        private readonly Vector3 _armaturePosition;
        private readonly Vector3 _armatureScale;
        private readonly Dictionary<string, Vector3> _restPosition = new Dictionary<string, Vector3>();
        private readonly Vector3 _hipsLocalPosition;

        internal Transform Armature { get; }
        internal IReadOnlyDictionary<string, Transform> Bones => _bones;

        internal CharacterPose(GameObject model, string armatureName, string[] tail, string[] tongue)
        {
            _tail = tail;
            _tongue = tongue;
            Armature = model.transform.Find(armatureName);
            _armaturePosition = Armature.localPosition;
            _armatureScale = Armature.localScale;

            var bindPoses = new Dictionary<Transform, Matrix4x4>();
            foreach (SkinnedMeshRenderer renderer in model.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                Matrix4x4[] inverseBinds = renderer.sharedMesh.bindposes;
                for (int index = 0; index < inverseBinds.Length; index++)
                    bindPoses[renderer.bones[index]] = renderer.transform.localToWorldMatrix * inverseBinds[index].inverse;
            }

            // 부모부터 놓아야 자식이 다시 밀리지 않는다. GetComponentsInChildren은 부모가 먼저 나온다.
            foreach (Transform bone in Armature.GetComponentsInChildren<Transform>())
            {
                if (bone == Armature || bone.name.EndsWith("_end") || !bindPoses.TryGetValue(bone, out Matrix4x4 bind))
                    continue;
                bone.SetPositionAndRotation(bind.GetColumn(3), bind.rotation);
                _bones[bone.name] = bone;
            }
            foreach (KeyValuePair<string, Transform> pair in _bones)
            {
                _restWorld[pair.Key] = pair.Value.rotation;
                _restLocal[pair.Key] = pair.Value.localRotation;
                _restPosition[pair.Key] = pair.Value.position;
            }
            _hipsLocalPosition = _bones[Hips].localPosition;
        }

        internal void Reset()
        {
            Armature.localPosition = _armaturePosition;
            Armature.localScale = _armatureScale;
            foreach (KeyValuePair<string, Transform> pair in _bones)
                pair.Value.localRotation = _restLocal[pair.Key];
            _bones[Hips].localPosition = _hipsLocalPosition;
        }

        internal void Rotate(string bone, float x, float y = 0f, float z = 0f) =>
            Rotate(bone, Quaternion.Euler(x, y, z));

        private void Rotate(string bone, Quaternion rotation)
        {
            // 기준 자세에서 캐릭터 축으로 돌린 것을 본의 축으로 옮긴다. 부모가 움직이면 함께 따라간다.
            Quaternion rest = _restWorld[bone];
            _bones[bone].localRotation = _restLocal[bone] * (Quaternion.Inverse(rest) * rotation * rest);
        }

        /// <summary>골반을 옮기고 돌린다. 발을 땅에 붙이는 PlantFoot보다 먼저 부른다.</summary>
        internal void MoveHips(Vector3 offset, float x = 0f, float y = 0f, float z = 0f)
        {
            _bones[Hips].position = _restPosition[Hips] + offset;
            Rotate(Hips, x, y, z);
        }

        /// <summary>가슴 두 마디에 나누어 돌린다.</summary>
        internal void Chest(float x, float y = 0f, float z = 0f)
        {
            Rotate(LowerChest, x * 0.5f, y * 0.5f, z * 0.5f);
            Rotate(UpperChest, x * 0.5f, y * 0.5f, z * 0.5f);
        }

        /// <summary>목이 먼저, 머리가 더 많이 돈다.</summary>
        internal void TurnHead(float x, float y = 0f, float z = 0f)
        {
            Rotate(Neck, x * 0.35f, y * 0.35f, z * 0.35f);
            Rotate(Head, x * 0.65f, y * 0.65f, z * 0.65f);
        }

        /// <summary>
        /// 팔. lower는 옆으로 뻗은 데서 내린 각도(90이면 차렷, 음수면 만세), forward는 앞으로 흔든 각도, bend는 팔꿈치를 앞으로 굽힌 각도다.
        /// </summary>
        internal void Arm(int side, float lower, float forward, float bend)
        {
            string suffix = Suffix(side);
            Rotate("upper_arm" + suffix, Quaternion.Euler(-forward, 0f, 0f) * Quaternion.Euler(0f, 0f, -side * lower));
            Rotate("forearm" + suffix, 0f, -side * bend, 0f);
        }

        internal void Arms(float lower, float forward, float bend)
        {
            Arm(Left, lower, forward, bend);
            Arm(Right, lower, forward, bend);
        }

        /// <summary>어깨를 으쓱 올린다.</summary>
        internal void Shrug(float angle)
        {
            Rotate("shoulder.L", 0f, 0f, -angle);
            Rotate("shoulder.R", 0f, 0f, angle);
        }

        /// <summary>땅에 닿지 않은 다리. 골반을 따라 움직인다. forward는 허벅지를 앞으로 든 각도, bend는 무릎을 굽힌 각도다.</summary>
        internal void Leg(int side, float forward, float bend, float spread = 0f, float foot = 0f)
        {
            string suffix = Suffix(side);
            Rotate("thigh" + suffix, Quaternion.Euler(0f, side * spread, 0f) * Quaternion.Euler(-forward, 0f, 0f));
            Rotate("shin" + suffix, bend);
            Rotate("foot" + suffix, foot);
        }

        internal void Legs(float forward, float bend, float spread = 0f, float foot = 0f)
        {
            Leg(Left, forward, bend, spread, foot);
            Leg(Right, forward, bend, spread, foot);
        }

        /// <summary>
        /// 발목을 바닥 기준 자리에 두고 다리를 거기에 맞춘다. 골반이 흔들려도 발은 그대로다.
        /// forward와 height는 똑바로 선 발에서 떨어진 거리(m), pitch는 +면 발끝이 내려간다.
        /// </summary>
        internal void PlantFoot(int side, float forward = 0f, float height = 0f, float pitch = 0f)
        {
            string suffix = Suffix(side);
            Transform thigh = _bones["thigh" + suffix];
            Transform shin = _bones["shin" + suffix];
            Transform foot = _bones["foot" + suffix];
            float upperLength = Vector3.Distance(thigh.position, shin.position);
            float lowerLength = Vector3.Distance(shin.position, foot.position);
            Vector3 hip = thigh.position;
            Vector3 target = _restPosition[foot.name] + new Vector3(0f, height, forward);

            Vector3 reach = target - hip;
            float distance = Mathf.Clamp(reach.magnitude, 0.05f, (upperLength + lowerLength) * 0.998f);
            Vector3 direction = reach.normalized;
            Vector3 bodyForward = _bones[Hips].rotation * Quaternion.Inverse(_restWorld[Hips]) * Vector3.forward;
            Vector3 pole = Vector3.ProjectOnPlane(bodyForward, direction).normalized;
            float along = (upperLength * upperLength - lowerLength * lowerLength + distance * distance) / (2f * distance);
            float sideways = Mathf.Sqrt(Mathf.Max(0f, upperLength * upperLength - along * along));
            Vector3 knee = hip + direction * along + pole * sideways;

            Aim(thigh, knee - hip, pole);
            Aim(shin, hip + direction * distance - knee, pole);
            foot.rotation = Quaternion.Euler(pitch, 0f, 0f) * _restWorld[foot.name];
        }

        private void Aim(Transform bone, Vector3 direction, Vector3 pole)
        {
            Quaternion rest = _restWorld[bone.name];
            Quaternion restFrame = Quaternion.LookRotation(rest * Vector3.up, Vector3.forward);
            bone.rotation = Quaternion.LookRotation(direction, pole) * Quaternion.Inverse(restFrame) * rest;
        }

        /// <summary>꼬리. 끝으로 갈수록 phaseLag만큼 늦게 따라온다. lift는 마디마다 들어 올리는 각도다.</summary>
        internal void Tail(float phase, float sway, float lift = 0f, float wave = 0f, float phaseLag = 0.8f) =>
            Chain(_tail, phase, sway, lift, wave, phaseLag);

        /// <summary>강아지의 혀. 혀가 없는 캐릭터에서는 아무 일도 없다.</summary>
        internal void Tongue(float phase, float sway, float lift, float wave) =>
            Chain(_tongue, phase, sway, lift, wave, 0.7f);

        private void Chain(string[] chain, float phase, float sway, float lift, float wave, float phaseLag)
        {
            for (int index = 0; index < chain.Length; index++)
            {
                float angle = phase - index * phaseLag;
                Rotate(chain[index], lift + wave * Mathf.Cos(2f * angle), sway * Mathf.Sin(angle), 0f);
            }
        }

        /// <summary>몸 전체를 띄우고 눌렀다 편다. 발까지 함께 움직이므로 다른 자세를 다 잡은 뒤에 부른다. squash가 1보다 작으면 납작하고, 부피는 그대로 둔다.</summary>
        internal void Body(float height, float squash)
        {
            float side = 1f / Mathf.Sqrt(squash);
            Armature.localPosition = _armaturePosition + Vector3.up * height;
            Armature.localScale = Vector3.Scale(_armatureScale, new Vector3(side, side, squash));
        }

        private static string Suffix(int side) => side == Left ? ".L" : ".R";
    }
}
