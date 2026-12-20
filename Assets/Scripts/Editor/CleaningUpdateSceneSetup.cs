using System.Collections.Generic;
using OverCleaning.InGame;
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

        private static readonly Collider[] OverlapBuffer = new Collider[16];

        [MenuItem("Tools/OverCleaning/Cleaning Update 씬 세팅")]
        public static void Run()
        {
            Scene scene = EditorSceneManager.OpenScene(ScenePath);
            Physics.SyncTransforms();

            Vacuum vacuum = Object.FindAnyObjectByType<Vacuum>();
            GameRound gameRound = Object.FindAnyObjectByType<GameRound>();
            DustField dustField = Object.FindAnyObjectByType<DustField>();
            if (vacuum == null || gameRound == null || dustField == null)
            {
                Debug.LogError("씬에서 Vacuum/GameRound/DustField를 찾지 못했습니다.");
                return;
            }

            Collider[] floors = ReadFloors(dustField);

            TrashCan trashCan = Object.FindAnyObjectByType<TrashCan>();
            DuplicateVacuum(vacuum, dustField, trashCan);

            GrimeField grimeField = Object.FindAnyObjectByType<GrimeField>();
            var spots = new List<GrimeSpot>();
            if (grimeField == null)
            {
                CreateWindowsWithStains(spots);
                CreateFloorStains(floors, spots);
                grimeField = CleaningPrefabs.CreateGrimeField(spots.ToArray());
            }
            else
            {
                // 다시 돌리면 모자란 창문만 만들어 기존 얼룩 목록 뒤에 잇는다.
                CreateWindowsWithStains(spots);
                if (spots.Count > 0)
                    AppendSpots(grimeField, spots);
            }

            CreateTools(vacuum, dustField, grimeField);

            DustClump[] dustClumps = CleaningPrefabs.EnsureDustClumps(
                vacuum.transform.position + Vector3.back * 1.5f, trashCan, dustField);
            Broom broom = Object.FindAnyObjectByType<Broom>();
            if (broom != null)
                CleaningPrefabs.SetReferences(broom, "_dustClumps", dustClumps);

            CleaningPrefabs.SetReference(gameRound, "_grimeField", grimeField);
            CleaningPrefabs.SetReferences(gameRound, "_dustClumps", dustClumps);

            CleaningPrefabs.RefreshNetworkObjectHashes();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log("Cleaning Update 씬 세팅 완료.");
        }

        // ---------- 청소기 복제 ----------

        private static void DuplicateVacuum(Vacuum vacuum, DustField dustField, TrashCan trashCan)
        {
            // 이미 두 대 이상이면(에디터에서 복제했다면) 더 만들지 않는다.
            if (Object.FindObjectsByType<Vacuum>().Length >= 2)
                return;

            Vacuum clone = CleaningPrefabs.Create("Vacuum", vacuum.transform.parent).GetComponent<Vacuum>();
            clone.name = "Vacuum (1)";
            CleaningPrefabs.SetReference(clone, "_dustField", dustField);
            CleaningPrefabs.SetReference(clone, "_trashCan", trashCan);
            BoxCollider collider = clone.GetComponent<BoxCollider>();
            clone.transform.position = FindFreeSpot(vacuum.transform.position,
                Vector3.Scale(collider.size, clone.transform.lossyScale) * 0.5f,
                collider, 1.2f);
        }

        // ---------- 새 도구 ----------

        private static void CreateTools(Vacuum vacuum, DustField dustField, GrimeField grimeField)
        {
            Vector3 anchor = vacuum.transform.position;
            CreateTool("Mop", anchor + Vector3.left * 1.5f, "_grimeField", grimeField);
            CreateTool("Window Wiper", anchor + Vector3.left * 3f, "_grimeField", grimeField);
            CreateTool("Broom", anchor + Vector3.left * 4.5f, "_dustField", dustField);
        }

        private static void CreateTool(string name, Vector3 position, string property, Component field)
        {
            if (GameObject.Find(name) != null)
                return;
            GameObject tool = CleaningPrefabs.Create(name);
            CleaningPrefabs.SetReference(tool.GetComponent<CarriableItem>(), property, field);
            BoxCollider collider = tool.GetComponent<BoxCollider>();
            tool.transform.position = position;
            Physics.SyncTransforms();
            tool.transform.position = FindFreeSpot(position,
                Vector3.Scale(collider.size, tool.transform.lossyScale) * 0.5f, collider, 0.8f);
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

        // ---------- 창문과 얼룩 ----------

        private static void CreateWindowsWithStains(List<GrimeSpot> spots)
        {
            Material pane = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Cleaning/WindowPane.mat");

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
                spots.Add(CleaningPrefabs.CreateWindowStain(window.transform, new Vector3(-0.4f, 0.15f, -0.03f), 0.5f));
                spots.Add(CleaningPrefabs.CreateWindowStain(window.transform, new Vector3(0.35f, -0.2f, -0.03f), 0.42f));
            }
        }

        private static void CreateFloorStains(Collider[] floors, List<GrimeSpot> spots)
        {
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

                Transform stain = CleaningPrefabs.CreateFloorStain(parent.transform, created + 1);
                stain.position = hit.point + Vector3.up * 0.012f;
                stain.rotation = Quaternion.Euler(90f, (float)random.NextDouble() * 360f, 0f);
                spots.Add(stain.GetComponentInChildren<GrimeSpot>());
                created++;
            }

            if (created < floorStainCount)
                Debug.LogWarning($"바닥 얼룩을 {created}개만 놓았습니다. 자리가 부족합니다.");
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

        private static BoxCollider FindNorthWall()
        {
            BoxCollider northWall = null;
            foreach (BoxCollider collider in Object.FindObjectsByType<BoxCollider>())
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
    }
}
