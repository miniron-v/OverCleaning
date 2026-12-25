using OverCleaning.Lobby;
using UnityEngine;

namespace OverCleaning.InGame
{
    /// <summary>
    /// 덩어리 연기와 별, 잠꼬대 Z. 보는 사람 기기만의 연출이라 기기마다 모양이 조금 달라도 된다.
    /// 어느 씬에서든 쓰도록 Resources의 프리팹을 처음 부를 때 한 번 놓는다.
    /// </summary>
    public sealed class CartoonEffects : MonoBehaviour
    {
        private const string PrefabPath = "Cartoon Effects";

        /// <summary>연기 한 덩어리를 이루는 구슬 수. 큰 것 하나에 작은 것이 붙는다.</summary>
        private const int BallsPerPuff = 3;

        private static readonly Color Orange = new Color(1f, 0.6f, 0.04f);
        private static readonly Color Pink = new Color(1f, 0.31f, 0.55f);

        [SerializeField] private ParticleSystem _puffs;
        [SerializeField] private ParticleSystem _stars;
        [SerializeField] private ParticleSystem _snores;

        private static CartoonEffects _instance;

        private static CartoonEffects Instance
        {
            get
            {
                if (_instance == null)
                    _instance = Instantiate(Resources.Load<CartoonEffects>(PrefabPath));
                return _instance;
            }
        }

        /// <summary>연기 한 덩어리를 피운다.</summary>
        public static void Puff(Vector3 position, Vector3 velocity, float size, float lifetime)
        {
            if (HotelFloorCulling.IsHidden(position))
                return;

            for (int index = 0; index < BallsPerPuff; index++)
            {
                bool isMain = index == 0;
                var emitParams = new ParticleSystem.EmitParams
                {
                    position = isMain ? position : position + Random.insideUnitSphere * (size * 0.6f),
                    velocity = velocity * Random.Range(0.7f, 1.15f),
                    startSize = size * (isMain ? Random.Range(1f, 1.45f) : Random.Range(0.45f, 0.85f)),
                    startLifetime = lifetime * Random.Range(0.75f, 1.2f),
                };
                Instance._puffs.Emit(emitParams, 1);
            }
        }

        /// <summary>연기를 둥글게 퍼뜨린다. velocity의 x는 바깥으로, y는 위로 가는 속도다.</summary>
        public static void PuffRing(Vector3 center, int count, float radius, Vector2 velocity, float size, float lifetime)
        {
            for (int index = 0; index < count; index++)
            {
                Vector3 direction = GetRingDirection(index, count);
                Puff(center + direction * radius, direction * velocity.x + Vector3.up * velocity.y, size, lifetime);
            }
        }

        /// <summary>별을 둥글게 터뜨린다. velocity의 x는 바깥으로, y는 위로 가는 속도다.</summary>
        public static void StarBurst(Vector3 center, int count, Vector2 velocity)
        {
            if (HotelFloorCulling.IsHidden(center))
                return;

            for (int index = 0; index < count; index++)
            {
                var emitParams = new ParticleSystem.EmitParams
                {
                    position = center,
                    velocity = GetRingDirection(index, count) * velocity.x +
                               Vector3.up * (velocity.y * Random.Range(1f, 1.4f)),
                    startSize = Random.Range(0.3f, 0.45f),
                    startLifetime = Random.Range(0.7f, 0.95f),
                    startColor = index % 3 == 0 ? Pink : Orange,
                };
                Instance._stars.Emit(emitParams, 1);
            }
        }

        /// <summary>자는 머리 위로 Z 하나를 띄운다.</summary>
        public static void Snore(Vector3 position, float size)
        {
            if (HotelFloorCulling.IsHidden(position))
                return;

            var emitParams = new ParticleSystem.EmitParams
            {
                position = position,
                velocity = new Vector3(Random.Range(0.12f, 0.3f), 0.55f, 0f),
                startSize = size,
                startLifetime = 1.8f,
            };
            Instance._snores.Emit(emitParams, 1);
        }

        private static Vector3 GetRingDirection(int index, int count) =>
            Quaternion.Euler(0f, 360f * index / count, 0f) * Vector3.forward;
    }
}
