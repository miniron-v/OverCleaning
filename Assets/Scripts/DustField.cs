using System.Collections.Generic;
using OverCleaning.Lobby;
using Unity.Netcode;
using UnityEngine;

namespace OverCleaning.InGame
{
    public sealed class DustField : NetworkBehaviour
    {
        private const float SurfaceOffset = 0.02f;
        private const int PlacementAttemptsPerParticle = 20;

        /// <summary>저절로 사라지는 먼지가 마지막에 흐려지는 시간(초).</summary>
        private const float SpilledDustFadeDuration = 1f;

        /// <summary>아직 서버가 시드를 정해주지 않았다는 뜻. 시드는 1 이상만 쓴다.</summary>
        private const int UnsetSeed = 0;

        /// <summary>처음부터 깔려 있던 바닥 먼지의 출처. 출처를 따로 주지 않고 쏟은 먼지도 이것으로 친다.</summary>
        public const string FloorDustOrigin = "Dust";

        [Tooltip("Map/Floor 아래에서 먼지를 생성할 바닥 Collider만 등록하세요. 이름은 검사하지 않습니다. " +
                 "엘리베이터 칸처럼 움직이는 바닥도 되며, 그 위의 먼지는 바닥을 따라 움직입니다.")]
        [SerializeField] private Collider[] _floors = new Collider[0];
        [Range(0f, 1f)] [SerializeField] private float _clusterProbability = 0.8f;
        [Min(1)] [SerializeField] private int _clustersPerFloor = 3;
        [Min(0.1f)] [SerializeField] private float _clusterRadius = 1.4f;
        [Tooltip("생성을 피할 벽과 장애물 레이어. 대상 바닥 자체는 제외합니다.")]
        [SerializeField] private LayerMask _obstacleLayers = ~0;
        [Min(0f)] [SerializeField] private float _edgeMargin = 0.1f;
        [Min(0)] [SerializeField] private int _dustCount = 300;
        [Tooltip("쏟기와 흩뿌리기로 늘어날 수 있는 여유 칸. 부딪칠 때 나오는 씨앗은 새로 생기는 " +
                 "먼지라 이 여유가 없으면 바닥이 차 있을 때 조용히 사라진다.")]
        [Min(0)] [SerializeField] private int _spillHeadroom = 150;
        [Tooltip("쏟거나 흩뿌린 먼지가 저절로 사라지기까지의 시간(초). 0이면 치우기 전까지 남는다.")]
        [Min(0f)] [SerializeField] private float _spilledDustLifetime;
        [Tooltip("먼지 크기의 최솟값과 최댓값.")]
        [SerializeField] private Vector2 _dustSizeRange = new Vector2(0.1f, 0.25f);
        [SerializeField] private Color[] _dustColors =
        {
            new Color(0.22f, 0.16f, 0.1f),
            new Color(0.4f, 0.3f, 0.18f),
            new Color(0.3f, 0.28f, 0.25f),
        };
        [SerializeField] private Material _dustMaterial;
        [Tooltip("먼지마다 목록에서 모양을 무작위로 선택합니다. 빈 목록은 기본 원형을 사용합니다. 흰색 이미지에 Dust Colors가 곱해집니다.")]
        [SerializeField] private Texture2D[] _dustTextures = new Texture2D[0];

        private readonly Collider[] _overlapBuffer = new Collider[32];
        private readonly RaycastHit[] _spillCastBuffer = new RaycastHit[16];
        private readonly List<Collider> _activeFloors = new List<Collider>();
        private Vector3[][] _clusterCenters;
        private float _totalFloorArea;
        private ParticleSystem[] _particleSystems;
        private int[] _textureIndices;

        /// <summary>먼지마다 붙는 번호. 자리가 바뀌어도 따라다녀 기기 사이에서 같은 먼지를 가리킨다.</summary>
        private int[] _dustIds;

        /// <summary>먼지마다 저절로 사라질 시각. 사라지지 않는 먼지는 무한대다.</summary>
        private float[] _expireTimes;

        /// <summary>
        /// 먼지마다 어디서 생겼는지. 판이 끝나고 리뷰가 남은 먼지를 출처별로 센다.
        /// 쏟기는 모든 기기에서 같은 출처로 돌므로 이 값도 기기마다 같다.
        /// </summary>
        private string[] _origins;

        /// <summary>먼지마다 놓인 바닥(_activeFloors의 번호). 바닥이 옮겨지면(엘리베이터 칸) 옮겨진 만큼 따라간다.</summary>
        private int[] _restingFloorIndices;

        /// <summary>바닥마다 마지막으로 있던 자리와 이번 프레임에 옮겨진 만큼. 먼지마다가 아니라 바닥마다 한 번만 읽는다.</summary>
        private Vector3[] _floorPositions;
        private Vector3[] _floorMoves;

        /// <summary>쏟은 먼지가 튀어나온 자리와 바닥에 닿는 시각. 자리는 이미 정해졌고 날아가는 모습만 그린다.</summary>
        private Vector3[] _flightOrigins;
        private float[] _flightEndTimes;
        private bool _isAnyFlying;

        private const float FlightDuration = 0.4f;
        private const float FlightHeight = 0.7f;

        /// <summary>
        /// 쏟은 먼지에 붙일 다음 번호. 쏟기는 모든 기기에서 같은 시드로 같은 수만큼 도므로
        /// 이 값도 저절로 같이 움직인다. 따로 맞출 필요가 없다.
        /// </summary>
        private int _nextDustId;

        /// <summary>실제로 파티클에 쓰인 모양 목록. 비어 있던 경우의 기본 모양까지 반영한다.</summary>
        private List<Texture2D> _activeTextures;
        private int _floorTextureCount;
        private ParticleSystem.Particle[] _renderBuffer;
        private ParticleSystem.Particle[] _particles;
        private Material[] _runtimeMaterials;
        private Texture2D _defaultTexture;
        private SuctionState[] _suctionStates;

        private struct SuctionState
        {
            public bool IsActive;
            public Vacuum Source;
            public Vector3 StartPosition;
            public float StartSize;
            public float ElapsedTime;
            public float Duration;
        }

        /// <summary>흡입 중인 먼지도 포함하며, 흡입구에 도착한 순간 감소합니다.</summary>
        public int RemainingDustCount { get; private set; }

        /// <summary>
        /// 먼지 배치를 정하는 시드. 서버가 정해 모두에게 내려보낸다.
        /// 같은 시드로 만들면 각자 계산해도 똑같은 자리에 먼지가 놓인다.
        /// 먼지 하나하나의 좌표를 보내지 않아도 되므로 트래픽이 들지 않는다.
        /// </summary>
        private readonly NetworkVariable<int> _seed = new NetworkVariable<int>();

        private bool _isBuilt;

        /// <summary>먼지가 깔렸는가. 깔리기 전의 0개를 다 치운 것으로 오해하지 않게 한다.</summary>
        public bool IsBuilt => _isBuilt;

        /// <summary>
        /// 플레이 중 재컴파일되면 직렬화되지 않는 배열만 사라지고 수량은 남는다.
        /// 그 어긋난 프레임을 거르는 용도다.
        /// </summary>
        private bool HasDustArrays => _particles != null && _suctionStates != null;

        private void Start()
        {
            // 네트워크 없이 이 씬만 열어 확인하는 경우다. 혼자 보는 화면이라 시드를 맞출 상대가 없다.
            if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening)
                Build(NewSeed());
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer)
                _seed.Value = NewSeed();

            if (_seed.Value != UnsetSeed)
                Build(_seed.Value);
            else
                _seed.OnValueChanged += OnSeedChanged;
        }

        public override void OnNetworkDespawn()
        {
            _seed.OnValueChanged -= OnSeedChanged;
        }

        private void OnSeedChanged(int previousSeed, int newSeed)
        {
            if (newSeed != UnsetSeed)
                Build(newSeed);
        }

        private static int NewSeed() => Random.Range(1, int.MaxValue);

        private void Build(int seed)
        {
            if (_isBuilt)
                return;

            ValidateSettings();
            Physics.SyncTransforms();

            // 군집 중심을 뽑는 것부터 시드를 먹인다. 먼지 대부분이 군집에 모이므로
            // 군집 자리가 다르면 같은 난수열로 뽑아도 화면마다 배치가 달라진다.
            // 다른 곳의 난수가 영향을 받지 않도록 끝나면 원래 상태로 되돌린다.
            Random.State previousState = Random.state;
            Random.InitState(seed);
            try
            {
                CacheFloors();
                if (_activeFloors.Count == 0 || _dustMaterial == null)
                {
                    Debug.LogError("DustField에 활성 바닥 Collider 목록과 먼지 Material을 지정하세요.", this);
                    return;
                }

                ConfigureParticleSystems();
                GenerateDust();
                HotelFloorCulling.VisibleFloorChanged += UpdateRenderedParticles;
                _isBuilt = true;
            }
            finally
            {
                Random.state = previousState;
            }
        }

        private void CacheFloors()
        {
            _activeFloors.Clear();
            _totalFloorArea = 0f;
            foreach (Collider floor in _floors)
            {
                if (floor == null || !floor.enabled || !floor.gameObject.activeInHierarchy ||
                    _activeFloors.Contains(floor))
                    continue;
                float area = floor.bounds.size.x * floor.bounds.size.z;
                if (area <= 0f)
                    continue;
                _activeFloors.Add(floor);
                _totalFloorArea += area;
            }

            _clusterCenters = new Vector3[_activeFloors.Count][];
            for (int index = 0; index < _activeFloors.Count; index++)
            {
                Bounds bounds = _activeFloors[index].bounds;
                _clusterCenters[index] = new Vector3[_clustersPerFloor];
                for (int cluster = 0; cluster < _clustersPerFloor; cluster++)
                    _clusterCenters[index][cluster] = new Vector3(
                        Random.Range(bounds.min.x, bounds.max.x), bounds.max.y,
                        Random.Range(bounds.min.z, bounds.max.z));
            }
        }

        private int ChooseFloorIndex()
        {
            float selection = Random.value * _totalFloorArea;
            for (int index = 0; index < _activeFloors.Count; index++)
            {
                Bounds bounds = _activeFloors[index].bounds;
                selection -= bounds.size.x * bounds.size.z;
                if (selection <= 0f)
                    return index;
            }

            return _activeFloors.Count - 1;
        }

        private Vector3 SamplePosition(int floorIndex, float inset)
        {
            Bounds bounds = _activeFloors[floorIndex].bounds;
            if (Random.value < _clusterProbability)
            {
                Vector3[] centers = _clusterCenters[floorIndex];
                Vector2 offset = Random.insideUnitCircle * _clusterRadius;
                return centers[Random.Range(0, centers.Length)] + new Vector3(offset.x, 0f, offset.y);
            }

            return new Vector3(
                Random.Range(bounds.min.x + inset, bounds.max.x - inset),
                bounds.max.y,
                Random.Range(bounds.min.z + inset, bounds.max.z - inset));
        }

        private void ConfigureParticleSystems()
        {
            var textures = new List<Texture2D>();
            if (_dustTextures != null)
            {
                foreach (Texture2D texture in _dustTextures)
                {
                    if (texture != null)
                        textures.Add(texture);
                }
            }
            if (textures.Count == 0)
            {
                _defaultTexture = CreateDefaultTexture();
                textures.Add(_defaultTexture);
            }

            // 쏟을 때 모양을 지정할 수 있도록, 실제로 쓰인 모양 목록을 들고 있는다.
            _activeTextures = textures;
            _floorTextureCount = textures.Count;

            _particleSystems = new ParticleSystem[textures.Count];
            _runtimeMaterials = new Material[textures.Count];
            for (int index = 0; index < textures.Count; index++)
                CreateDustSystem(textures[index], index);
        }

        private void CreateDustSystem(Texture2D texture, int index)
        {
            var child = new GameObject($"Dust {texture.name}");
            child.transform.SetParent(transform, false);
            _particleSystems[index] = child.AddComponent<ParticleSystem>();
            ConfigureParticleSystem(_particleSystems[index]);
            _runtimeMaterials[index] = CreateDustMaterial(texture);
            var particleRenderer = child.GetComponent<ParticleSystemRenderer>();
            particleRenderer.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
            particleRenderer.sharedMaterial = _runtimeMaterials[index];
        }

        /// <summary>
        /// 이 모양을 그릴 파티클을 찾고, 없으면 새로 만든다. 플레이어마다 원하는 모양을
        /// 들고 와도 받아 줄 수 있다. 쏟기는 모든 기기에서 같은 순서로 돌므로
        /// 새 모양이 받는 자리 번호도 기기마다 같다.
        /// </summary>
        private int EnsureDustSystem(Texture2D texture)
        {
            int index = _activeTextures.IndexOf(texture);
            if (index >= 0)
                return index;

            index = _particleSystems.Length;
            System.Array.Resize(ref _particleSystems, index + 1);
            System.Array.Resize(ref _runtimeMaterials, index + 1);
            _activeTextures.Add(texture);
            CreateDustSystem(texture, index);
            return index;
        }

        private void ConfigureParticleSystem(ParticleSystem particleSystem)
        {
            particleSystem.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = particleSystem.main;
            main.playOnAwake = false;
            main.loop = false;
            main.startSpeed = 0f;
            main.startLifetime = float.PositiveInfinity;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = Mathf.Max(1, _dustCount + _spillHeadroom);
            var emission = particleSystem.emission;
            emission.enabled = false;
            var shape = particleSystem.shape;
            shape.enabled = false;
        }

        private Material CreateDustMaterial(Texture2D texture)
        {
            // 모양별 인스턴스를 사용하므로 공유 Material 에셋은 변경하지 않습니다.
            var material = new Material(_dustMaterial);
            material.SetTexture("_BaseMap", texture);
            return material;
        }

        private static Texture2D CreateDefaultTexture()
        {
            const int resolution = 64;
            var texture = new Texture2D(resolution, resolution, TextureFormat.RGBA32, true)
            {
                name = "Default Dust Circle",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            var pixels = new Color[resolution * resolution];
            for (int y = 0; y < resolution; y++)
            {
                for (int x = 0; x < resolution; x++)
                {
                    Vector2 point = new Vector2(x, y) / (resolution - 1f) * 2f - Vector2.one;
                    float alpha = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 1f, point.magnitude));
                    pixels[y * resolution + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            texture.SetPixels(pixels);
            texture.Apply(true, true);
            return texture;
        }

        // NetworkBehaviour도 OnDestroy에서 정리할 것이 있으므로 가리지 않고 이어서 부른다.
        public override void OnDestroy()
        {
            HotelFloorCulling.VisibleFloorChanged -= UpdateRenderedParticles;
            base.OnDestroy();
            if (_runtimeMaterials != null)
            {
                foreach (Material material in _runtimeMaterials)
                {
                    if (material != null)
                        Destroy(material);
                }
            }
            if (_particleSystems != null)
            {
                foreach (ParticleSystem particleSystem in _particleSystems)
                {
                    if (particleSystem != null)
                        Destroy(particleSystem.gameObject);
                }
            }
            if (_defaultTexture != null)
                Destroy(_defaultTexture);
        }

        private void GenerateDust()
        {
            // 쏟기로 늘어날 수 있는 만큼 여유를 두고 잡는다. 처음 까는 수는 _dustCount 그대로다.
            int capacity = _dustCount + _spillHeadroom;
            _particles = new ParticleSystem.Particle[capacity];
            _textureIndices = new int[capacity];
            _dustIds = new int[capacity];
            _expireTimes = new float[capacity];
            System.Array.Fill(_expireTimes, float.PositiveInfinity);
            _origins = new string[capacity];
            System.Array.Fill(_origins, FloorDustOrigin);
            _restingFloorIndices = new int[capacity];
            _flightOrigins = new Vector3[capacity];
            _flightEndTimes = new float[capacity];
            _floorPositions = new Vector3[_activeFloors.Count];
            for (int floorIndex = 0; floorIndex < _activeFloors.Count; floorIndex++)
                _floorPositions[floorIndex] = _activeFloors[floorIndex].transform.position;
            _floorMoves = new Vector3[_activeFloors.Count];
            _renderBuffer = new ParticleSystem.Particle[capacity];
            _suctionStates = new SuctionState[capacity];
            RemainingDustCount = 0;
            for (int index = 0; index < _dustCount; index++)
            {
                float size = Random.Range(_dustSizeRange.x, _dustSizeRange.y);
                int floorIndex = ChooseFloorIndex();
                if (TryFindPosition(floorIndex, size, out Vector3 position))
                {
                    _particles[RemainingDustCount] = CreateParticle(position, size);
                    _restingFloorIndices[RemainingDustCount] = floorIndex;
                    _textureIndices[RemainingDustCount] = Random.Range(0, _floorTextureCount);
                    // 만든 순서를 그대로 이름으로 쓴다. 같은 시드로 만들었으므로 모두에게서 같은
                    // 먼지가 같은 번호를 받는다. 지울 때 자리가 바뀌어도 번호는 따라다닌다.
                    _dustIds[RemainingDustCount] = RemainingDustCount;
                    RemainingDustCount++;
                }
            }

            // 쏟은 먼지는 이 뒤 번호를 이어 받는다. 살아 있는 먼지와 겹치지 않게 한다.
            _nextDustId = RemainingDustCount;

            UpdateRenderedParticles();
            if (RemainingDustCount < _dustCount)
                Debug.LogWarning($"먼지 {_dustCount}개 중 {RemainingDustCount}개 생성: 바닥 크기나 장애물 배치를 확인하세요.", this);
        }

        private void UpdateRenderedParticles()
        {
            // 전체 수량은 한 번만 관리하고, 텍스처별 렌더러에 해당 먼지만 전달합니다.
            for (int textureIndex = 0; textureIndex < _particleSystems.Length; textureIndex++)
            {
                int count = 0;
                for (int index = 0; index < RemainingDustCount; index++)
                {
                    if (_textureIndices[index] == textureIndex &&
                        !HotelFloorCulling.IsHidden(_particles[index].position))
                    {
                        _renderBuffer[count] = _particles[index];
                        _renderBuffer[count++].position = GetVisiblePosition(index);
                    }
                }

                _particleSystems[textureIndex].SetParticles(_renderBuffer, count);
                _particleSystems[textureIndex].Pause();
            }
        }

        private bool TryFindPosition(int floorIndex, float size, out Vector3 position)
        {
            Collider floor = _activeFloors[floorIndex];
            Bounds bounds = floor.bounds;
            // 회전한 사각 파티클의 모서리까지 포함하는 보수적인 검사 범위입니다.
            float halfExtent = size * Mathf.Sqrt(2f) * 0.5f;
            float inset = halfExtent + _edgeMargin;
            position = default;
            if (bounds.size.x <= inset * 2f || bounds.size.z <= inset * 2f)
                return false;

            for (int attempt = 0; attempt < PlacementAttemptsPerParticle; attempt++)
            {
                Vector3 candidate = SamplePosition(floorIndex, inset);
                if (!TryGetFloorPoint(floor, candidate, out Vector3 surface))
                    continue;
                if (!IsFootprintSupported(floor, surface, inset))
                    continue;

                candidate = surface + Vector3.up * SurfaceOffset;
                if (OverlapsObstacle(floor, candidate, halfExtent))
                    continue;

                position = candidate;
                return true;
            }

            return false;
        }

        private bool TryGetFloorPoint(Collider floor, Vector3 origin, out Vector3 point)
        {
            origin.y = floor.bounds.max.y + 1f;
            bool hitFloor = floor.Raycast(new Ray(origin, Vector3.down),
                out RaycastHit hit, floor.bounds.size.y + 2f);
            point = hit.point;
            return hitFloor && hit.normal.y > 0.999f;
        }

        private bool IsFootprintSupported(Collider floor, Vector3 center, float halfExtent)
        {
            // 회전한 바닥의 AABB 밖 모서리나 표면 높이가 다른 위치를 제외합니다.
            for (int x = -1; x <= 1; x += 2)
            {
                for (int z = -1; z <= 1; z += 2)
                {
                    Vector3 corner = center + new Vector3(x * halfExtent, 0f, z * halfExtent);
                    if (!TryGetFloorPoint(floor, corner, out Vector3 point) || Mathf.Abs(point.y - center.y) > 0.01f)
                        return false;
                }
            }

            return true;
        }

        private bool OverlapsObstacle(Collider floor, Vector3 position, float halfExtent)
        {
            int count = Physics.OverlapBoxNonAlloc(position,
                new Vector3(halfExtent, SurfaceOffset, halfExtent), _overlapBuffer,
                Quaternion.identity, _obstacleLayers, QueryTriggerInteraction.Ignore);
            // 버퍼가 가득 차면 누락된 장애물이 있을 수 있으므로 이 위치는 사용하지 않습니다.
            if (count == _overlapBuffer.Length)
                return true;
            for (int index = 0; index < count; index++)
            {
                if (_overlapBuffer[index] != floor)
                    return true;
            }

            return false;
        }

        /// <summary>쏟아져 날아가는 중이면 포물선 위의 자리, 아니면 놓인 자리.</summary>
        private Vector3 GetVisiblePosition(int index)
        {
            Vector3 position = _particles[index].position;
            float progress = 1f - (_flightEndTimes[index] - Time.time) / FlightDuration;
            if (progress >= 1f || _suctionStates[index].IsActive)
                return position;
            return Vector3.Lerp(_flightOrigins[index], position, progress) +
                   Vector3.up * (Mathf.Sin(progress * Mathf.PI) * FlightHeight);
        }

        private ParticleSystem.Particle CreateParticle(Vector3 position, float size)
        {
            return new ParticleSystem.Particle
            {
                position = position,
                startSize = size,
                startColor = _dustColors[Random.Range(0, _dustColors.Length)],
                rotation = Random.Range(0f, 360f),
                startLifetime = float.PositiveInfinity,
                remainingLifetime = float.PositiveInfinity,
            };
        }

        /// <summary>흡입 가능한 먼지를 예약하고 실제 선택 수량을 반환합니다.</summary>
        public int BeginSuction(Vacuum source, int maximumCount, float duration)
        {
            if (!HasDustArrays || source == null || !source.IsRunning ||
                maximumCount <= 0 || duration <= 0f)
                return 0;

            int selectedCount = 0;
            float squaredRadius = source.SuctionRadius * source.SuctionRadius;
            for (int index = RemainingDustCount - 1; index >= 0 && selectedCount < maximumCount; index--)
            {
                if (_suctionStates[index].IsActive ||
                    (_particles[index].position - source.SuctionPosition).sqrMagnitude > squaredRadius ||
                    !source.CanReachDust(_particles[index].position))
                    continue;
                if (!source.TryReserveDust())
                    break;

                _suctionStates[index] = new SuctionState
                {
                    IsActive = true,
                    Source = source,
                    StartPosition = _particles[index].position,
                    StartSize = _particles[index].startSize,
                    Duration = duration,
                };
                selectedCount++;
            }

            return selectedCount;
        }

        private void Update()
        {
            if (!HasDustArrays)
                return;

            // 다 내려앉은 프레임까지 그려 준 뒤에 멈춘다.
            bool changed = _isAnyFlying;
            _isAnyFlying = false;
            for (int index = RemainingDustCount - 1; index >= 0; index--)
            {
                _isAnyFlying |= Time.time < _flightEndTimes[index];

                // 흘린 먼지는 모든 기기에서 같은 때 쏟아지므로 각자 시계로 지워도 화면이 맞는다.
                float remainingLifetime = _expireTimes[index] - Time.time;
                if (remainingLifetime <= 0f)
                {
                    RemoveParticleAt(index);
                    changed = true;
                    continue;
                }
                if (remainingLifetime < SpilledDustFadeDuration)
                {
                    Color32 color = _particles[index].startColor;
                    color.a = (byte)(255f * remainingLifetime / SpilledDustFadeDuration);
                    _particles[index].startColor = color;
                    changed = true;
                }

                SuctionState suction = _suctionStates[index];
                if (!suction.IsActive)
                    continue;

                changed = true;
                if (suction.Source == null || !suction.Source.IsRunning ||
                    !suction.Source.CanReachDust(_particles[index].position))
                {
                    CancelSuction(index);
                    continue;
                }

                float remainingDuration = suction.Duration - suction.ElapsedTime;
                suction.ElapsedTime += Time.deltaTime;
                float progress = Mathf.Clamp01(suction.ElapsedTime / suction.Duration);
                if (progress >= 1f)
                {
                    suction.Source.CompleteDustSuction(_dustIds[index]);
                    _suctionStates[index] = default;
                    RemoveParticleAt(index);
                    continue;
                }

                _particles[index].position = Vector3.Lerp(_particles[index].position,
                    suction.Source.SuctionPosition, Time.deltaTime / remainingDuration);
                _particles[index].startSize = Mathf.Lerp(suction.StartSize, 0f, progress);
                _suctionStates[index] = suction;
            }

            if (changed)
                UpdateRenderedParticles();
        }

        /// <summary>
        /// 놓인 바닥이 옮겨졌으면 옮겨진 만큼 따라간다. 엘리베이터 칸은 Update에서 옮겨지므로 그 뒤에 한다.
        /// 빨려 들어가는 먼지도 따라가고, 흡입이 취소되면 돌아갈 자리도 함께 옮긴다.
        /// </summary>
        private void LateUpdate()
        {
            if (!HasDustArrays)
                return;

            bool isAnyFloorMoved = false;
            for (int floorIndex = 0; floorIndex < _floorPositions.Length; floorIndex++)
            {
                Vector3 floorPosition = _activeFloors[floorIndex].transform.position;
                _floorMoves[floorIndex] = floorPosition - _floorPositions[floorIndex];
                _floorPositions[floorIndex] = floorPosition;
                isAnyFloorMoved |= _floorMoves[floorIndex] != Vector3.zero;
            }
            if (!isAnyFloorMoved)
                return;

            for (int index = 0; index < RemainingDustCount; index++)
            {
                Vector3 floorMove = _floorMoves[_restingFloorIndices[index]];
                _particles[index].position += floorMove;
                _suctionStates[index].StartPosition += floorMove;
            }

            UpdateRenderedParticles();
        }

        private void CancelSuction(int index)
        {
            if (_suctionStates[index].Source != null)
                _suctionStates[index].Source.ReleaseDustReservation();
            _particles[index].position = _suctionStates[index].StartPosition;
            _particles[index].startSize = _suctionStates[index].StartSize;
            _suctionStates[index] = default;
        }

        /// <summary>
        /// 번호로 먼지 하나를 지운다. 빨아들인 사람이 아닌 기기에서 결과만 반영할 때 쓴다.
        /// 빨리는 연출은 그 사람 화면에서만 보이고, 다른 화면에서는 그냥 사라진다.
        /// </summary>
        public void RemoveDustById(int dustId)
        {
            if (!HasDustArrays)
                return;
            for (int index = 0; index < RemainingDustCount; index++)
            {
                if (_dustIds[index] != dustId)
                    continue;
                RemoveParticleAt(index);
                UpdateRenderedParticles();
                return;
            }
        }

        public void CancelSuctionFor(Vacuum source)
        {
            if (!HasDustArrays)
                return;

            bool changed = false;
            for (int index = 0; index < RemainingDustCount; index++)
            {
                if (_suctionStates[index].IsActive && _suctionStates[index].Source == source)
                {
                    CancelSuction(index);
                    changed = true;
                }
            }
            if (changed)
                UpdateRenderedParticles();
        }

        private void OnDisable()
        {
            if (!HasDustArrays)
                return;

            bool changed = false;
            for (int index = 0; index < RemainingDustCount; index++)
            {
                if (_suctionStates[index].IsActive)
                {
                    CancelSuction(index);
                    changed = true;
                }
            }
            if (changed)
                UpdateRenderedParticles();
        }

        private void RemoveParticleAt(int index)
        {
            if (_suctionStates[index].IsActive)
                CancelSuction(index);
            RemainingDustCount--;
            _particles[index] = _particles[RemainingDustCount];
            _textureIndices[index] = _textureIndices[RemainingDustCount];
            _dustIds[index] = _dustIds[RemainingDustCount];
            _expireTimes[index] = _expireTimes[RemainingDustCount];
            _origins[index] = _origins[RemainingDustCount];
            _restingFloorIndices[index] = _restingFloorIndices[RemainingDustCount];
            _flightOrigins[index] = _flightOrigins[RemainingDustCount];
            _flightEndTimes[index] = _flightEndTimes[RemainingDustCount];
            _suctionStates[index] = _suctionStates[RemainingDustCount];
            _suctionStates[RemainingDustCount] = default;
        }

        /// <summary>
        /// 범위 안에서 아직 흡입 중이 아닌 먼지의 번호를 담아 주고 그 수를 돌려준다.
        /// 빗자루처럼 번호로 집어 치우는 도구가 쓴다. 번호는 모든 기기에서 같으므로
        /// 내 기기에서 고른 먼지를 서버와 남의 기기에서도 똑같이 지울 수 있다.
        /// </summary>
        public int GetDustIdsInRange(Vector3 center, float radius, int[] buffer)
        {
            if (!HasDustArrays)
                return 0;

            int count = 0;
            float squaredRadius = radius * radius;
            for (int index = 0; index < RemainingDustCount && count < buffer.Length; index++)
            {
                if (_suctionStates[index].IsActive)
                    continue;
                if ((_particles[index].position - center).sqrMagnitude > squaredRadius)
                    continue;
                buffer[count++] = _dustIds[index];
            }

            return count;
        }

        /// <summary>남은 먼지를 출처별로 세어 더한다. 흡입 중인 먼지도 아직 남은 것으로 친다.</summary>
        public void AddRemainingByOrigin(Dictionary<string, int> counts)
        {
            if (!HasDustArrays)
                return;
            for (int index = 0; index < RemainingDustCount; index++)
            {
                counts.TryGetValue(_origins[index], out int count);
                counts[_origins[index]] = count + 1;
            }
        }

        /// <summary>월드 좌표 범위 내 먼지를 최대 지정 수량만큼 즉시 제거하고 실제 제거량을 반환합니다.</summary>
        public int RemoveDustInRange(Vector3 center, float radius, int maximumCount)
        {
            if (_particleSystems == null || radius <= 0f || maximumCount <= 0)
                return 0;

            int removedCount = 0;
            float squaredRadius = radius * radius;
            for (int index = RemainingDustCount - 1; index >= 0 && removedCount < maximumCount; index--)
            {
                if ((_particles[index].position - center).sqrMagnitude > squaredRadius)
                    continue;

                RemoveParticleAt(index);
                removedCount++;
            }

            if (removedCount > 0)
                UpdateRenderedParticles();
            return removedCount;
        }

        /// <summary>
        /// 쓰레기통이 넘어졌을 때처럼 먼지를 그 자리 주변 바닥에 다시 흩뿌리고 실제로 놓은 수를 반환합니다.
        /// 모아둔 먼지를 되돌리는 것이라 처음 만든 수보다 많아질 일은 없지만, 자리를 잡지 못한
        /// 먼지는 그냥 사라집니다. origin은 리뷰가 남은 먼지를 출처별로 셀 때 쓰는 이름입니다.
        /// </summary>
        public int SpillDust(Vector3 center, float radius, int count, int seed, Texture2D texture = null,
            string origin = FloorDustOrigin)
        {
            if (!HasDustArrays || radius <= 0f || count <= 0)
                return 0;

            // 모양이 지정되면 그 모양으로만 쏟는다. 처음 보는 모양이면 전용 파티클을 만들어 받는다.
            int fixedTextureIndex = texture != null && _activeTextures != null
                ? EnsureDustSystem(texture)
                : -1;

            // 먼지 생성과 같은 방식이다. 같은 시드를 먹이면 어느 기기에서 돌려도 같은 자리에
            // 같은 수만큼 놓이므로 좌표를 주고받지 않아도 화면이 갈라지지 않는다.
            Random.State previousState = Random.state;
            Random.InitState(seed);

            int spilledCount = 0;
            for (int index = 0; index < count && RemainingDustCount < _particles.Length; index++)
            {
                float size = Random.Range(_dustSizeRange.x, _dustSizeRange.y);
                if (!TryFindSpillPosition(center, radius, size, out Vector3 position, out int floorIndex))
                    continue;

                _particles[RemainingDustCount] = CreateParticle(position, size);
                _restingFloorIndices[RemainingDustCount] = floorIndex;
                if (fixedTextureIndex >= 0)
                {
                    // 지정한 모양은 제 색을 그대로 보여 준다. 바닥 먼지 색으로 물들이지 않는다.
                    ParticleSystem.Particle particle = _particles[RemainingDustCount];
                    particle.startColor = Color.white;
                    _particles[RemainingDustCount] = particle;
                }
                _textureIndices[RemainingDustCount] = fixedTextureIndex >= 0
                    ? fixedTextureIndex
                    : Random.Range(0, _floorTextureCount);
                // 흡입되어 비었던 자리를 다시 쓴다. 그 자리에는 아직 살아 있는 먼지의 번호와
                // 흡입 상태가 남아 있으므로, 새 번호를 붙이고 상태를 지운다.
                _dustIds[RemainingDustCount] = _nextDustId++;
                _expireTimes[RemainingDustCount] = _spilledDustLifetime > 0f
                    ? Time.time + _spilledDustLifetime
                    : float.PositiveInfinity;
                _origins[RemainingDustCount] = origin;
                _flightOrigins[RemainingDustCount] = center + Vector3.up * 0.5f;
                _flightEndTimes[RemainingDustCount] = Time.time + FlightDuration;
                _isAnyFlying = true;
                _suctionStates[RemainingDustCount] = default;
                RemainingDustCount++;
                spilledCount++;
            }

            Random.state = previousState;
            if (spilledCount < count && RemainingDustCount >= _particles.Length)
                Debug.LogWarning($"먼지가 가득 차 {count - spilledCount}개를 쏟지 못했습니다. " +
                    "Spill Headroom을 늘려 주세요.", this);
            if (spilledCount > 0)
                UpdateRenderedParticles();
            return spilledCount;
        }

        private bool TryFindSpillPosition(Vector3 center, float radius, float size, out Vector3 position,
            out int restingFloorIndex)
        {
            // 회전한 사각 파티클의 모서리까지 포함하는 보수적인 검사 범위입니다.
            float halfExtent = size * Mathf.Sqrt(2f) * 0.5f;
            float inset = halfExtent + _edgeMargin;
            position = default;
            restingFloorIndex = -1;
            int spillFloor = HotelFloorCulling.GetFloorAt(center.y);

            for (int attempt = 0; attempt < PlacementAttemptsPerParticle; attempt++)
            {
                Vector2 offset = Random.insideUnitCircle * radius;
                Vector3 candidate = center + new Vector3(offset.x, 0f, offset.y);
                // 위아래로 겹친 바닥 중 쏟은 층의 표면만 고른다.
                for (int floorIndex = 0; floorIndex < _activeFloors.Count; floorIndex++)
                {
                    Collider floor = _activeFloors[floorIndex];
                    if (!TryGetFloorPoint(floor, candidate, out Vector3 surface) ||
                        HotelFloorCulling.GetFloorAt(surface.y) != spillFloor)
                        continue;
                    if (!IsFootprintSupported(floor, surface, inset))
                        continue;

                    Vector3 point = surface + Vector3.up * SurfaceOffset;
                    if (OverlapsObstacle(floor, point, halfExtent))
                        continue;
                    // 쏟은 자리와 벽으로 갈린 지점이면 버린다. 먼지가 벽 너머로 넘어가지 않는다.
                    if (SpillCrossesObstacle(center, point))
                        continue;

                    position = point;
                    restingFloorIndex = floorIndex;
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 쏟은 자리에서 놓일 자리까지 바닥 조금 위로 그은 선이 벽에 막히는지 본다.
        /// 모든 기기가 같은 씬에서 같은 검사를 하므로 시드 동기화는 그대로 맞는다.
        /// </summary>
        private bool SpillCrossesObstacle(Vector3 origin, Vector3 destination)
        {
            Vector3 from = origin;
            from.y = destination.y + 0.25f;
            Vector3 to = destination + Vector3.up * 0.25f;
            Vector3 displacement = to - from;
            float distance = displacement.magnitude;
            if (distance < 0.0001f)
                return false;

            int count = Physics.RaycastNonAlloc(from, displacement / distance, _spillCastBuffer,
                distance, _obstacleLayers, QueryTriggerInteraction.Ignore);
            // 버퍼가 가득 차면 걸러지지 않은 벽이 있을 수 있으므로 막힌 것으로 본다.
            return count > 0;
        }

        private void OnValidate() => ValidateSettings();

        private void ValidateSettings()
        {
            if (_floors == null)
                _floors = new Collider[0];
            _clusterProbability = Mathf.Clamp01(_clusterProbability);
            _clustersPerFloor = Mathf.Max(1, _clustersPerFloor);
            _clusterRadius = Mathf.Max(0.1f, _clusterRadius);
            _edgeMargin = Mathf.Max(0f, _edgeMargin);
            _dustCount = Mathf.Max(0, _dustCount);
            _dustSizeRange.x = Mathf.Max(0.01f, _dustSizeRange.x);
            _dustSizeRange.y = Mathf.Max(_dustSizeRange.x, _dustSizeRange.y);
            if (_dustColors == null || _dustColors.Length == 0)
                _dustColors = new[] { new Color(0.22f, 0.16f, 0.1f) };
        }

        private void OnDrawGizmosSelected()
        {
            if (_floors == null)
                return;
            Gizmos.color = Color.yellow;
            foreach (Collider floor in _floors)
            {
                if (floor != null)
                    Gizmos.DrawWireCube(floor.bounds.center, floor.bounds.size);
            }
        }
    }
}
