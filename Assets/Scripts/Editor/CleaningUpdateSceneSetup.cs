using System.Collections.Generic;
using System.Reflection;
using OverCleaning.InGame;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace OverCleaning.EditorTools
{
    /// <summary>
    /// 청소 업데이트의 씬 배치를 한 번에 한다. 에디터 없이도 batchmode로 돌릴 수 있다.
    /// 청소기 한 대 복제, 새 도구(물걸레·창문닦이·빗자루) 배치, 벽에 창문과 얼룩,
    /// 바닥에 얼룩, GrimeField 생성과 GameRound 연결까지.
    /// 씬을 저장하므로 NetworkObject의 GlobalObjectIdHash는 Unity가 정식으로 만든다.
    /// 다시 돌려도 이미 만든 것은 건너뛴다.
    /// </summary>
    public static class CleaningUpdateSceneSetup
    {
        private const string ScenePath = "Assets/Scenes/DustCleaningTest.unity";
        private const string MaterialFolder = "Assets/Materials/Cleaning";

        private static readonly Collider[] OverlapBuffer = new Collider[16];

        [MenuItem("Tools/OverCleaning/Cleaning Update 씬 세팅")]
        public static void Run()
        {
            Scene scene = EditorSceneManager.OpenScene(ScenePath);
            Physics.SyncTransforms();

            Vacuum vacuum = Object.FindFirstObjectByType<Vacuum>();
            GameRound gameRound = Object.FindFirstObjectByType<GameRound>();
            DustField dustField = Object.FindFirstObjectByType<DustField>();
            if (vacuum == null || gameRound == null || dustField == null)
            {
                Debug.LogError("씬에서 Vacuum/GameRound/DustField를 찾지 못했습니다.");
                return;
            }

            Collider[] floors = ReadFloors(dustField);
            Bounds mapBounds = CombineBounds(floors);

            DuplicateVacuum(vacuum);

            GrimeField grimeField = Object.FindFirstObjectByType<GrimeField>();
            var spots = new List<GrimeSpot>();
            if (grimeField == null)
            {
                CreateWindowsWithStains(mapBounds, spots);
                CreateFloorStains(floors, spots);
                grimeField = CreateField<GrimeField>("Grime Field", "_spots", spots.ToArray());
            }
            else
            {
                // 다시 돌리면 모자란 창문만 만들어 기존 얼룩 목록 뒤에 잇는다.
                CreateWindowsWithStains(mapBounds, spots);
                if (spots.Count > 0)
                    AppendSpots(grimeField, spots);
            }

            CreateTools(vacuum, dustField, grimeField);

            TrashCan trashCan = Object.FindFirstObjectByType<TrashCan>();
            DustClump[] dustClumps = EnsureDustClumps(vacuum, trashCan, dustField);
            Broom broom = Object.FindFirstObjectByType<Broom>();
            if (broom != null)
                SetReferenceArray(broom, "_dustClumps", dustClumps);

            var round = new SerializedObject(gameRound);
            round.FindProperty("_grimeField").objectReferenceValue = grimeField;
            SerializedProperty clumpArray = round.FindProperty("_dustClumps");
            clumpArray.arraySize = dustClumps.Length;
            for (int index = 0; index < dustClumps.Length; index++)
                clumpArray.GetArrayElementAtIndex(index).objectReferenceValue = dustClumps[index];
            round.ApplyModifiedPropertiesWithoutUndo();

            RefreshNetworkObjectHashes();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log("Cleaning Update 씬 세팅 완료.");
        }

        // ---------- 청소기 복제 ----------

        private static void DuplicateVacuum(Vacuum vacuum)
        {
            // 이미 두 대 이상이면(에디터에서 복제했다면) 더 만들지 않는다.
            if (Object.FindObjectsByType<Vacuum>(FindObjectsSortMode.None).Length >= 2)
                return;

            GameObject clone = Object.Instantiate(vacuum.gameObject, vacuum.transform.parent);
            clone.name = "Vacuum 2";
            BoxCollider collider = clone.GetComponent<BoxCollider>();
            clone.transform.position = FindFreeSpot(vacuum.transform.position,
                Vector3.Scale(collider.size, clone.transform.lossyScale) * 0.5f,
                collider, 1.2f);
        }

        // ---------- 새 도구 ----------

        private static void CreateTools(Vacuum vacuum, DustField dustField, GrimeField grimeField)
        {
            Material handle = EnsureOpaqueMaterial("ToolHandle", new Color(0.55f, 0.38f, 0.2f));
            Material mopPad = EnsureOpaqueMaterial("MopPad", new Color(0.25f, 0.45f, 0.8f));
            Material blade = EnsureOpaqueMaterial("WiperBlade", new Color(0.2f, 0.2f, 0.22f));
            Material bristles = EnsureOpaqueMaterial("BroomBristles", new Color(0.85f, 0.7f, 0.3f));

            Vector3 anchor = vacuum.transform.position;

            if (GameObject.Find("Mop") == null)
            {
                GameObject mop = CreateToolRoot("Mop", vacuum,
                    new Vector3(0.45f, 1.1f, 0.8f), new Vector3(0f, 0.55f, 0.2f));
                Transform wipePoint = AddPoint(mop, "Wipe Point", new Vector3(0f, 0.1f, 0.45f));
                AddPart(wipePoint.gameObject, PrimitiveType.Cube, "Mop Pad",
                    new Vector3(0f, -0.04f, 0f), Vector3.zero, new Vector3(0.4f, 0.12f, 0.5f), mopPad);
                AddPart(wipePoint.gameObject, PrimitiveType.Cylinder, "Mop Handle",
                    new Vector3(0f, 0.5f, -0.33f), new Vector3(-20f, 0f, 0f), new Vector3(0.06f, 0.55f, 0.06f), handle);
                var wiper = mop.AddComponent<Wiper>();
                var serialized = new SerializedObject(wiper);
                serialized.FindProperty("_itemName").stringValue = "물걸레";
                serialized.FindProperty("_targetKind").enumValueIndex = (int)GrimeKind.Floor;
                serialized.FindProperty("_grimeField").objectReferenceValue = grimeField;
                serialized.FindProperty("_wipePoint").objectReferenceValue = wipePoint;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                PlaceTool(mop, anchor + new Vector3(-1.5f, 0f, 0f));
            }

            if (GameObject.Find("Window Wiper") == null)
            {
                GameObject squeegee = CreateToolRoot("Window Wiper", vacuum,
                    new Vector3(0.55f, 1.15f, 0.35f), new Vector3(0f, 0.58f, 0.3f));
                AddPart(squeegee, PrimitiveType.Cube, "Wiper Blade",
                    new Vector3(0f, 1.05f, 0.35f), Vector3.zero, new Vector3(0.5f, 0.08f, 0.07f), blade);
                AddPart(squeegee, PrimitiveType.Cylinder, "Wiper Handle",
                    new Vector3(0f, 0.55f, 0.32f), Vector3.zero, new Vector3(0.05f, 0.48f, 0.05f), handle);
                Transform wipePoint = AddPoint(squeegee, "Wipe Point", new Vector3(0f, 1.05f, 0.4f));
                var wiper = squeegee.AddComponent<Wiper>();
                var serialized = new SerializedObject(wiper);
                serialized.FindProperty("_itemName").stringValue = "창문닦이";
                serialized.FindProperty("_targetKind").enumValueIndex = (int)GrimeKind.Window;
                serialized.FindProperty("_grimeField").objectReferenceValue = grimeField;
                serialized.FindProperty("_wipePoint").objectReferenceValue = wipePoint;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                PlaceTool(squeegee, anchor + new Vector3(-3f, 0f, 0f));
            }

            if (GameObject.Find("Broom") == null)
            {
                GameObject broom = CreateToolRoot("Broom", vacuum,
                    new Vector3(0.5f, 1.3f, 0.55f), new Vector3(0f, 0.65f, 0.25f));
                AddPart(broom, PrimitiveType.Cube, "Broom Head",
                    new Vector3(0f, 0.15f, 0.42f), Vector3.zero, new Vector3(0.45f, 0.3f, 0.12f), bristles);
                AddPart(broom, PrimitiveType.Cylinder, "Broom Handle",
                    new Vector3(0f, 0.75f, 0.22f), new Vector3(-18f, 0f, 0f), new Vector3(0.05f, 0.55f, 0.05f), handle);
                Transform sweepPoint = AddPoint(broom, "Sweep Point", new Vector3(0f, 0.1f, 0.5f));
                var broomItem = broom.AddComponent<Broom>();
                var serialized = new SerializedObject(broomItem);
                serialized.FindProperty("_dustField").objectReferenceValue = dustField;
                serialized.FindProperty("_sweepPoint").objectReferenceValue = sweepPoint;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                PlaceTool(broom, anchor + new Vector3(-4.5f, 0f, 0f));
            }
        }

        private const int DustClumpCount = 4;

        /// <summary>
        /// 빗자루로 쓸어 모은 먼지가 뭉칠 자리들을 만든다. 비어 있으면 보이지 않으므로
        /// 아무 자리에나 두면 되고, 쓸기 시작하면 쓸던 자리 앞에 깔린다.
        /// </summary>
        private static DustClump[] EnsureDustClumps(Vacuum vacuum, TrashCan trashCan, DustField dustField)
        {
            // 예전 단일 뭉치는 1번으로 이름을 바꿔 소급한다.
            GameObject legacy = GameObject.Find("Dust Clump");
            if (legacy != null)
                legacy.name = "Dust Clump 1";

            Material body = EnsureOpaqueMaterial("DustClump", new Color(0.35f, 0.28f, 0.2f));
            var clumps = new DustClump[DustClumpCount];
            for (int index = 0; index < DustClumpCount; index++)
            {
                string name = $"Dust Clump {index + 1}";
                GameObject existing = GameObject.Find(name);
                if (existing != null)
                {
                    clumps[index] = existing.GetComponent<DustClump>();
                    continue;
                }

                GameObject root = CreateToolRoot(name, vacuum,
                    new Vector3(0.6f, 0.6f, 0.6f), new Vector3(0f, 0.3f, 0f));
                GameObject ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                ball.name = "Clump Ball";
                Object.DestroyImmediate(ball.GetComponent<Collider>());
                ball.transform.SetParent(root.transform, false);
                ball.transform.localScale = Vector3.one * 0.25f;
                ball.GetComponent<Renderer>().sharedMaterial = body;
                ball.SetActive(false);

                var clump = root.AddComponent<DustClump>();
                var serialized = new SerializedObject(clump);
                serialized.FindProperty("_trashCan").objectReferenceValue = trashCan;
                serialized.FindProperty("_dustField").objectReferenceValue = dustField;
                serialized.FindProperty("_ball").objectReferenceValue = ball.transform;
                serialized.FindProperty("_carrySpeedMultiplier").floatValue = 0.8f;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                root.transform.position =
                    vacuum.transform.position + new Vector3(index * 0.8f, 0f, -1.5f);
                clumps[index] = clump;
            }

            return clumps;
        }

        /// <summary>새 얼룩들을 기존 GrimeField 목록 뒤에 잇는다. 앞 번호들은 그대로다.</summary>
        private static void AppendSpots(GrimeField grimeField, List<GrimeSpot> spots)
        {
            var serialized = new SerializedObject(grimeField);
            SerializedProperty array = serialized.FindProperty("_spots");
            int start = array.arraySize;
            array.arraySize = start + spots.Count;
            for (int index = 0; index < spots.Count; index++)
                array.GetArrayElementAtIndex(start + index).objectReferenceValue = spots[index];
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetReferenceArray(Component component, string property, Object[] values)
        {
            var serialized = new SerializedObject(component);
            SerializedProperty array = serialized.FindProperty(property);
            array.arraySize = values.Length;
            for (int index = 0; index < values.Length; index++)
                array.GetArrayElementAtIndex(index).objectReferenceValue = values[index];
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>청소기와 같은 구성(BoxCollider + NetworkObject + NetworkTransform)의 빈 도구를 만든다.</summary>
        private static GameObject CreateToolRoot(string name, Vacuum vacuum,
            Vector3 colliderSize, Vector3 colliderCenter)
        {
            var root = new GameObject(name);
            root.layer = vacuum.gameObject.layer;

            BoxCollider collider = root.AddComponent<BoxCollider>();
            collider.size = colliderSize;
            collider.center = colliderCenter;

            NetworkObject networkObject = root.AddComponent<NetworkObject>();
            EditorUtility.CopySerialized(vacuum.GetComponent<NetworkObject>(), networkObject);

            NetworkTransform networkTransform = root.AddComponent<NetworkTransform>();
            EditorUtility.CopySerialized(vacuum.GetComponent<NetworkTransform>(), networkTransform);
            return root;
        }

        private static void AddPart(GameObject root, PrimitiveType type, string name,
            Vector3 position, Vector3 rotation, Vector3 scale, Material material)
        {
            GameObject part = GameObject.CreatePrimitive(type);
            part.name = name;
            Object.DestroyImmediate(part.GetComponent<Collider>());
            part.transform.SetParent(root.transform, false);
            part.transform.localPosition = position;
            part.transform.localEulerAngles = rotation;
            part.transform.localScale = scale;
            part.GetComponent<Renderer>().sharedMaterial = material;
        }

        private static Transform AddPoint(GameObject root, string name, Vector3 position)
        {
            var point = new GameObject(name);
            point.transform.SetParent(root.transform, false);
            point.transform.localPosition = position;
            return point.transform;
        }

        private static void PlaceTool(GameObject tool, Vector3 preferredPosition)
        {
            BoxCollider collider = tool.GetComponent<BoxCollider>();
            tool.transform.position = preferredPosition;
            Physics.SyncTransforms();
            tool.transform.position = FindFreeSpot(preferredPosition,
                Vector3.Scale(collider.size, tool.transform.lossyScale) * 0.5f, collider, 0.8f);
        }

        // ---------- 창문과 얼룩 ----------

        private static void CreateWindowsWithStains(Bounds mapBounds, List<GrimeSpot> spots)
        {
            Material pane = EnsureTransparentMaterial("WindowPane", new Color(0.6f, 0.8f, 0.95f, 0.35f));
            Material windowStain = EnsureTransparentMaterial("WindowStain", new Color(0.35f, 0.3f, 0.2f, 0.85f));

            // 게임 카메라는 남쪽 상공에서 북쪽을 본다. 남쪽을 향한 면만 화면에 보이므로
            // 창문은 모두 북쪽 벽의 안쪽 면에 일렬로 단다.
            BoxCollider northWall = FindNorthWall();
            if (northWall == null)
            {
                Debug.LogWarning("창문을 붙일 북쪽 벽을 찾지 못했습니다.");
                return;
            }

            const int windowCount = 3;
            Bounds wallBounds = northWall.bounds;
            float z = wallBounds.min.z - 0.02f;
            for (int index = 0; index < windowCount; index++)
            {
                // 이미 있는 창문은 건너뛴다. 다시 돌려도 늘어난 수만큼만 더 생긴다.
                if (GameObject.Find($"Window {index + 1}") != null)
                    continue;

                float x = Mathf.Lerp(wallBounds.min.x + 1.5f, wallBounds.max.x - 1.5f,
                    windowCount > 1 ? (float)index / (windowCount - 1) : 0.5f);

                var window = new GameObject($"Window {index + 1}");
                window.transform.position = new Vector3(x, 1.4f, z);
                window.transform.rotation = Quaternion.identity;

                GameObject paneQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                paneQuad.name = "Pane";
                Object.DestroyImmediate(paneQuad.GetComponent<Collider>());
                paneQuad.transform.SetParent(window.transform, false);
                paneQuad.transform.localScale = new Vector3(1.6f, 1.1f, 1f);
                paneQuad.GetComponent<Renderer>().sharedMaterial = pane;
                paneQuad.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

                // 창문마다 얼룩 두 개. 창문보다 살짝 앞에 띄워 겹쳐 그리지 않는다.
                CreateStainQuad(window.transform, new Vector3(-0.4f, 0.15f, -0.03f), 0.5f,
                    GrimeKind.Window, windowStain, spots);
                CreateStainQuad(window.transform, new Vector3(0.35f, -0.2f, -0.03f), 0.42f,
                    GrimeKind.Window, windowStain, spots);
            }
        }

        private static void CreateFloorStains(Collider[] floors, List<GrimeSpot> spots)
        {
            Material floorStain = EnsureTransparentMaterial("FloorStain", new Color(0.3f, 0.22f, 0.12f, 0.85f));
            var random = new System.Random(20261018);

            var parent = new GameObject("Floor Stains");
            const int floorStainCount = 3;
            int created = 0;
            for (int attempt = 0; attempt < 120 && created < floorStainCount; attempt++)
            {
                Collider floor = floors[created % floors.Length];
                Bounds bounds = floor.bounds;
                var candidate = new Vector3(
                    Mathf.Lerp(bounds.min.x + 0.6f, bounds.max.x - 0.6f, (float)random.NextDouble()),
                    bounds.max.y + 1f,
                    Mathf.Lerp(bounds.min.z + 0.6f, bounds.max.z - 0.6f, (float)random.NextDouble()));
                if (!floor.Raycast(new Ray(candidate, Vector3.down), out RaycastHit hit, 3f))
                    continue;
                if (IsBlocked(hit.point + Vector3.up * 0.3f, new Vector3(0.45f, 0.28f, 0.45f), floor))
                    continue;

                var stain = new GameObject($"Floor Stain {created + 1}");
                stain.transform.SetParent(parent.transform);
                stain.transform.position = hit.point + Vector3.up * 0.012f;
                stain.transform.rotation = Quaternion.Euler(90f, (float)random.NextDouble() * 360f, 0f);
                CreateStainQuad(stain.transform, Vector3.zero, 0.7f, GrimeKind.Floor, floorStain, spots);
                created++;
            }

            if (created < floorStainCount)
                Debug.LogWarning($"바닥 얼룩을 {created}개만 놓았습니다. 자리가 부족합니다.");
        }

        private static void CreateStainQuad(Transform parent, Vector3 localPosition, float size,
            GrimeKind kind, Material material, List<GrimeSpot> spots)
        {
            GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = kind == GrimeKind.Window ? "Window Stain" : "Stain";
            Object.DestroyImmediate(quad.GetComponent<Collider>());
            quad.transform.SetParent(parent, false);
            quad.transform.localPosition = localPosition;
            quad.transform.localScale = new Vector3(size, size, 1f);
            quad.GetComponent<Renderer>().sharedMaterial = material;
            // 투명 쿼드의 그림자는 네모난 판으로 드리워 떠 보인다. 끈다.
            quad.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var spot = quad.AddComponent<GrimeSpot>();
            var serialized = new SerializedObject(spot);
            serialized.FindProperty("_kind").enumValueIndex = (int)kind;
            serialized.FindProperty("_renderer").objectReferenceValue = quad.GetComponent<Renderer>();
            serialized.ApplyModifiedPropertiesWithoutUndo();
            spots.Add(spot);
        }

        // ---------- 공통 도우미 ----------

        private static T CreateField<T>(string name, string arrayProperty, Object[] entries)
            where T : NetworkBehaviour
        {
            var root = new GameObject(name);
            root.AddComponent<NetworkObject>();
            T field = root.AddComponent<T>();
            var serialized = new SerializedObject(field);
            SerializedProperty array = serialized.FindProperty(arrayProperty);
            array.arraySize = entries.Length;
            for (int index = 0; index < entries.Length; index++)
                array.GetArrayElementAtIndex(index).objectReferenceValue = entries[index];
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return field;
        }

        private static Collider[] ReadFloors(DustField dustField)
        {
            var serialized = new SerializedObject(dustField);
            SerializedProperty array = serialized.FindProperty("_floors");
            var floors = new List<Collider>();
            for (int index = 0; index < array.arraySize; index++)
            {
                var floor = array.GetArrayElementAtIndex(index).objectReferenceValue as Collider;
                if (floor != null)
                    floors.Add(floor);
            }

            if (floors.Count == 0)
                throw new System.InvalidOperationException("DustField에 등록된 바닥이 없습니다.");
            return floors.ToArray();
        }

        private static Bounds CombineBounds(Collider[] colliders)
        {
            Bounds bounds = colliders[0].bounds;
            foreach (Collider collider in colliders)
                bounds.Encapsulate(collider.bounds);
            return bounds;
        }

        /// <summary>
        /// 북쪽 벽을 찾는다. 이름이 Wall로 시작하는 동서로 긴 Collider 중 가장 북쪽 것.
        /// 카메라가 남쪽에서 보므로 이 벽의 안쪽 면만 창문이 보이는 자리다.
        /// </summary>
        private static BoxCollider FindNorthWall()
        {
            BoxCollider northWall = null;
            foreach (BoxCollider collider in Object.FindObjectsByType<BoxCollider>(FindObjectsSortMode.None))
            {
                if (!collider.name.StartsWith("Wall") || collider.bounds.size.y <= 1f)
                    continue;
                if (collider.bounds.size.x <= collider.bounds.size.z)
                    continue;
                if (northWall == null || collider.bounds.center.z > northWall.bounds.center.z)
                    northWall = collider;
            }

            return northWall;
        }

        /// <summary>그 자리가 다른 Collider와 겹치는가. 바닥과 자기 자신은 빼고 본다.</summary>
        private static bool IsBlocked(Vector3 center, Vector3 halfExtents, Collider ignored)
        {
            int count = Physics.OverlapBoxNonAlloc(center, halfExtents, OverlapBuffer,
                Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
            for (int index = 0; index < count; index++)
            {
                if (OverlapBuffer[index] != ignored && !OverlapBuffer[index].name.Contains("Floor"))
                    return true;
            }

            return false;
        }

        /// <summary>처음 자리부터 주변을 돌며 아무것과도 겹치지 않는 자리를 찾는다.</summary>
        private static Vector3 FindFreeSpot(Vector3 origin, Vector3 halfExtents, BoxCollider self, float step)
        {
            for (int ring = 1; ring <= 6; ring++)
            {
                for (int direction = 0; direction < 8; direction++)
                {
                    Vector3 offset = Quaternion.Euler(0f, direction * 45f, 0f) *
                        Vector3.forward * (ring * step);
                    Vector3 candidate = origin + offset;
                    Vector3 center = candidate + self.center;
                    if (!IsBlocked(center, halfExtents, self))
                        return candidate;
                }
            }

            Debug.LogWarning($"{self.name}의 빈자리를 찾지 못해 원래 자리 옆에 둡니다.");
            return origin + Vector3.forward * step;
        }

        private static Material EnsureOpaqueMaterial(string name, Color color)
        {
            return EnsureMaterial(name, color, false);
        }

        private static Material EnsureTransparentMaterial(string name, Color color)
        {
            return EnsureMaterial(name, color, true);
        }

        private static Material EnsureMaterial(string name, Color color, bool transparent)
        {
            if (!AssetDatabase.IsValidFolder(MaterialFolder))
                AssetDatabase.CreateFolder("Assets/Materials", "Cleaning");
            string path = $"{MaterialFolder}/{name}.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null)
                return existing;

            var material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            material.SetColor("_BaseColor", color);
            if (transparent)
            {
                material.SetFloat("_Surface", 1f);
                material.SetOverrideTag("RenderType", "Transparent");
                material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                material.SetFloat("_ZWrite", 0f);
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                // 얼룩 Quad는 뒤집혀 보여도 되도록 양면으로 그린다.
                material.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Off);
            }

            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        /// <summary>
        /// 복제·새로 만든 NetworkObject의 GlobalObjectIdHash를 저장 전에 갱신해 둔다.
        /// OnValidate가 하는 일과 같다. 복제본이 원본의 해시를 그대로 들고 저장되는 것을 막는다.
        /// </summary>
        private static void RefreshNetworkObjectHashes()
        {
            MethodInfo onValidate = typeof(NetworkObject).GetMethod(
                "OnValidate", BindingFlags.Instance | BindingFlags.NonPublic);
            foreach (NetworkObject networkObject in
                Object.FindObjectsByType<NetworkObject>(FindObjectsSortMode.None))
            {
                onValidate?.Invoke(networkObject, null);
                EditorUtility.SetDirty(networkObject);
            }
        }
    }
}
