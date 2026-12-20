using System.Collections.Generic;
using OverCleaning.InGame;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace OverCleaning.EditorTools
{
    /// <summary>
    /// 아이템 테스트 씬(ItemTest)을 만든다. ObjectTest를 복사해 자동 호스트·스포너·
    /// 청소기 같은 뼈대를 물려받고, 구역 다섯 칸(청소기/물걸레/창문닦이/빗자루/소파)을
    /// 깔아 도구와 청소 대상을 구역마다 놓는다. 도구와 소파는 공통 프리팹을 배치해
    /// 실제 게임과 같은 설정을 쓴다. 키 셔플이 없는 씬이라 기본 WASD/E로 움직인다.
    /// 마지막에 빌드 목록에서 ObjectTest를 ItemTest로 바꾸고 ObjectTest를 지운다.
    /// </summary>
    public static class ItemTestSceneSetup
    {
        private const string SourceScenePath = "Assets/Scenes/ObjectTest.unity";
        private const string ScenePath = "Assets/Scenes/ItemTest.unity";
        private const string MaterialFolder = "Assets/Materials/ItemTest";
        private const string FontPath = "Assets/Fonts/NanumGothic SDF.asset";

        private const float ZoneWidth = 8f;
        private const float ZoneDepth = 12f;
        private const int ZoneCount = 5;

        [MenuItem("Tools/OverCleaning/ItemTest 씬 만들기")]
        public static void Run()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null)
            {
                if (!AssetDatabase.CopyAsset(SourceScenePath, ScenePath))
                {
                    Debug.LogError("ObjectTest 씬을 복사하지 못했습니다.");
                    return;
                }
            }

            Scene scene = EditorSceneManager.OpenScene(ScenePath);
            SceneManager.SetActiveScene(scene);

            RemoveOldLayout();

            BoxCollider[] zoneFloors;
            Transform northWall;
            if (GameObject.Find("Zones") == null)
            {
                zoneFloors = BuildZones(out northWall);
                PlaceInfrastructure(zoneFloors);
            }
            else
            {
                // 다시 돌릴 때는 이미 깔린 구역을 그대로 쓴다. 두 번 깔지 않는다.
                zoneFloors = FindZoneFloors();
                GameObject north = GameObject.Find("Wall North");
                northWall = north != null ? north.transform : null;
            }

            GrimeField grimeField = Object.FindAnyObjectByType<GrimeField>();
            if (grimeField == null)
            {
                var spots = new List<GrimeSpot>();
                CreateWindowsWithStains(northWall, spots);
                CreateFloorStains(zoneFloors[1], spots);
                grimeField = CleaningPrefabs.CreateGrimeField(spots.ToArray());
            }

            // 청소기를 들고 좁은 틈·넓은 곳 통과를 시험하는 구역. 이미 있으면 그대로 둔다.
            BuildGapTestArea();

            DustField dustField = Object.FindAnyObjectByType<DustField>();
            PlaceTools(grimeField, dustField);

            CleaningPrefabs.RefreshNetworkObjectHashes();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            ReplaceInBuildSettings();
            AssetDatabase.DeleteAsset(SourceScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log("ItemTest 씬 세팅 완료.");
        }

        // ---------- 옛 배치 정리 ----------

        private static void RemoveOldLayout()
        {
            string[] names =
            {
                "Test Floor", "Test Obstacle",
                "Test Wall North", "Test Wall South", "Test Wall East", "Test Wall West",
            };
            foreach (string name in names)
            {
                GameObject target = GameObject.Find(name);
                if (target != null)
                    Object.DestroyImmediate(target);
            }
        }

        // ---------- 구역 바닥과 벽 ----------

        private static BoxCollider[] BuildZones(out Transform northWall)
        {
            Color[] zoneColors =
            {
                new Color(0.72f, 0.76f, 0.8f),  // 청소기
                new Color(0.68f, 0.76f, 0.88f), // 물걸레
                new Color(0.72f, 0.84f, 0.88f), // 창문닦이
                new Color(0.86f, 0.8f, 0.64f),  // 빗자루
                new Color(0.86f, 0.72f, 0.72f), // 소파
            };
            string[] zoneLabels = { "청소기", "물걸레", "창문닦이", "빗자루", "소파 (2인)" };

            var ground = new GameObject("Zones");
            var floors = new BoxCollider[ZoneCount];
            for (int index = 0; index < ZoneCount; index++)
            {
                Material material = EnsureMaterial($"Zone{index + 1}", zoneColors[index]);
                GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
                floor.name = $"Zone Floor {index + 1}";
                floor.transform.SetParent(ground.transform);
                floor.transform.position = new Vector3(ZoneWidth * (index + 0.5f), -0.1f, ZoneDepth * 0.5f);
                floor.transform.localScale = new Vector3(ZoneWidth, 0.2f, ZoneDepth);
                floor.GetComponent<Renderer>().sharedMaterial = material;
                floors[index] = floor.GetComponent<BoxCollider>();

                CreateLabel(zoneLabels[index],
                    new Vector3(ZoneWidth * (index + 0.5f), 2.4f, ZoneDepth - 2f));
            }

            Material wallMaterial = EnsureMaterial("TestWall", new Color(0.55f, 0.55f, 0.58f));
            float width = ZoneWidth * ZoneCount;
            // 북쪽 벽만 높여 창문을 붙일 자리를 준다. 나머지는 낮아 화면을 가리지 않는다.
            northWall = CreateWall("Wall North", new Vector3(width * 0.5f, 1.1f, ZoneDepth + 0.15f),
                new Vector3(width + 0.6f, 2.2f, 0.3f), wallMaterial);
            CreateWall("Wall South", new Vector3(width * 0.5f, 0.6f, -0.15f),
                new Vector3(width + 0.6f, 1.2f, 0.3f), wallMaterial);
            CreateWall("Wall West", new Vector3(-0.15f, 0.6f, ZoneDepth * 0.5f),
                new Vector3(0.3f, 1.2f, ZoneDepth), wallMaterial);
            CreateWall("Wall East", new Vector3(width + 0.15f, 0.6f, ZoneDepth * 0.5f),
                new Vector3(0.3f, 1.2f, ZoneDepth), wallMaterial);

            // 구역 사이 칸막이. 남쪽에 통로를 남겨 걸어서 오갈 수 있다.
            Material dividerMaterial = EnsureMaterial("TestDivider", new Color(0.8f, 0.8f, 0.82f));
            for (int index = 1; index < ZoneCount; index++)
            {
                CreateWall($"Divider {index}", new Vector3(ZoneWidth * index, 0.5f, 8f),
                    new Vector3(0.3f, 1f, 8f), dividerMaterial);
            }

            return floors;
        }

        private static Transform CreateWall(string name, Vector3 position, Vector3 scale, Material material)
        {
            GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = name;
            wall.transform.position = position;
            wall.transform.localScale = scale;
            wall.GetComponent<Renderer>().sharedMaterial = material;
            return wall.transform;
        }

        private static void CreateLabel(string text, Vector3 position)
        {
            var label = new GameObject($"Label {text}");
            label.transform.position = position;
            label.transform.rotation = Quaternion.Euler(45f, 0f, 0f);
            TextMeshPro tmp = label.AddComponent<TextMeshPro>();
            tmp.font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
            tmp.text = text;
            tmp.fontSize = 8f;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.rectTransform.sizeDelta = new Vector2(8f, 2f);
        }

        // ---------- 좁은 틈·넓은 곳 통과 시험 구역 ----------

        /// <summary>
        /// 다섯 구역 동쪽에 통과 시험 구역을 붙인다. 소파 구역(5구역)과 맞닿은 동쪽 벽을
        /// 바깥으로 밀어 통로를 열고, 그 너머에 넓은 바닥을 깐다. 가운데에는 폭이 다른
        /// 틈(1.6·1.3·1.0·0.85m)이 뚫린 가로벽을 세워, 청소기를 들고 좁은 틈을 비집고
        /// 지나는 동작을 시험한다. 틈 사이로 못 지나가면 너비를 넓혀 보며 감을 잡는다.
        /// 남쪽 절반과 동쪽 끝 한 칸은 벽이 없어 넓은 곳의 움직임과 견줄 수 있다.
        /// </summary>
        private static void BuildGapTestArea()
        {
            if (GameObject.Find("Gap Test") != null)
                return;

            const float areaWest = ZoneWidth * ZoneCount; // 기존 다섯 구역의 동쪽 끝(=40)
            const float areaWidth = 16f;
            float areaEast = areaWest + areaWidth;
            float centerX = areaWest + areaWidth * 0.5f;

            var root = new GameObject("Gap Test");

            // 넓은 바닥.
            Material floorMaterial = EnsureMaterial("GapZone", new Color(0.78f, 0.82f, 0.74f));
            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Gap Test Floor";
            floor.transform.SetParent(root.transform);
            floor.transform.position = new Vector3(centerX, -0.1f, ZoneDepth * 0.5f);
            floor.transform.localScale = new Vector3(areaWidth, 0.2f, ZoneDepth);
            floor.GetComponent<Renderer>().sharedMaterial = floorMaterial;

            // 5구역과 맞닿은 동쪽 벽을 새 구역 바깥으로 밀어 통로를 연다.
            GameObject eastWall = GameObject.Find("Wall East");
            if (eastWall != null)
                eastWall.transform.position = new Vector3(areaEast + 0.15f, 0.6f, ZoneDepth * 0.5f);

            // 새 구역을 둘러 낮은 벽을 둘러 청소기가 떨어지지 않게 한다(동쪽 벽은 위에서 옮겼다).
            Material wallMaterial = EnsureMaterial("TestWall", new Color(0.55f, 0.55f, 0.58f));
            CreateWall("Gap Wall North", new Vector3(centerX, 0.6f, ZoneDepth + 0.15f),
                new Vector3(areaWidth, 1.2f, 0.3f), wallMaterial).SetParent(root.transform);
            CreateWall("Gap Wall South", new Vector3(centerX, 0.6f, -0.15f),
                new Vector3(areaWidth, 1.2f, 0.3f), wallMaterial).SetParent(root.transform);

            // 가운데 가로벽에 폭이 다른 틈을 낸다. 벽이 없는 조각 = 틈.
            Material gapWallMaterial = EnsureMaterial("GapWall", new Color(0.62f, 0.6f, 0.66f));
            const float barrierZ = ZoneDepth * 0.5f;
            float[] gapCenters = { areaWest + 3f, areaWest + 6.5f, areaWest + 9.5f, areaWest + 12f };
            float[] gapWidths = { 1.6f, 1.3f, 1.0f, 0.85f };

            // 틈 사이와 양 끝을 벽으로 채운다. 마지막 틈 동쪽은 벽 없이 열어 넓은 통로로 둔다.
            float cursor = areaWest;
            for (int index = 0; index < gapCenters.Length; index++)
            {
                float gapStart = gapCenters[index] - gapWidths[index] * 0.5f;
                if (gapStart > cursor + 0.05f)
                {
                    float segCenter = (cursor + gapStart) * 0.5f;
                    CreateWall($"Gap Barrier {index}", new Vector3(segCenter, 0.6f, barrierZ),
                        new Vector3(gapStart - cursor, 1.2f, 0.3f), gapWallMaterial).SetParent(root.transform);
                }
                cursor = gapCenters[index] + gapWidths[index] * 0.5f;

                CreateLabel($"{gapWidths[index]:0.00}m",
                    new Vector3(gapCenters[index], 1.8f, barrierZ + 0.6f));
            }

            CreateLabel("좁은 틈 통과 시험 (동쪽 끝은 넓게 열림)",
                new Vector3(centerX, 2.4f, ZoneDepth - 2f));
        }

        // ---------- 물려받은 뼈대 재배치 ----------

        private static void PlaceInfrastructure(BoxCollider[] zoneFloors)
        {
            // 스폰은 가운데 통로에서 한다. 어느 구역으로든 바로 걸어갈 수 있다.
            for (int index = 0; index < 4; index++)
            {
                GameObject point = GameObject.Find($"SpawnPoint {index + 1}");
                if (point != null)
                    point.transform.position = new Vector3(17f + index * 2f, 0f, 2f);
            }

            // 1구역: 청소기와 쓰레기통은 ObjectTest 것을 자리만 옮겨 쓴다.
            Vacuum vacuum = Object.FindAnyObjectByType<Vacuum>();
            if (vacuum != null)
                vacuum.transform.SetPositionAndRotation(new Vector3(3f, 0f, 6f), Quaternion.identity);
            TrashCan trashCan = Object.FindAnyObjectByType<TrashCan>();
            if (trashCan != null)
                trashCan.transform.position = new Vector3(6f, trashCan.transform.position.y, 9f);

            // 먼지는 1구역(청소기)과 4구역(빗자루)에 깔린다. 빗자루도 같은 먼지를 치운다.
            DustField dustField = Object.FindAnyObjectByType<DustField>();
            if (dustField != null)
            {
                var serialized = new SerializedObject(dustField);
                SerializedProperty floors = serialized.FindProperty("_floors");
                floors.arraySize = 2;
                floors.GetArrayElementAtIndex(0).objectReferenceValue = zoneFloors[0];
                floors.GetArrayElementAtIndex(1).objectReferenceValue = zoneFloors[3];
                serialized.FindProperty("_dustCount").intValue = 80;
                serialized.FindProperty("_clustersPerFloor").intValue = 2;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }

            // 넓은 맵이라 카메라가 따라다녀야 한다. 대상은 스폰 때 NetworkPlayer가 걸어 준다.
            Camera mainCamera = Camera.main;
            if (mainCamera != null && mainCamera.GetComponent<CameraFollow>() == null)
                mainCamera.gameObject.AddComponent<CameraFollow>();
        }

        private static void PlaceTools(GrimeField grimeField, DustField dustField)
        {
            GameObject mop = Place("Mop", new Vector3(12f, 0f, 6f));
            GameObject wiper = Place("Window Wiper", new Vector3(20f, 0f, 6f));
            GameObject broom = Place("Broom", new Vector3(28f, 0f, 6f));
            Place("Sofa", new Vector3(36f, 0f, 7f));
            CleaningPrefabs.SetReference(mop.GetComponent<Wiper>(), "_grimeField", grimeField);
            CleaningPrefabs.SetReference(wiper.GetComponent<Wiper>(), "_grimeField", grimeField);
            CleaningPrefabs.SetReference(broom.GetComponent<Broom>(), "_dustField", dustField);

            TrashCan trashCan = Object.FindAnyObjectByType<TrashCan>();
            DustClump[] clumps = CleaningPrefabs.EnsureDustClumps(new Vector3(29f, 0f, 7.5f), trashCan, dustField);
            CleaningPrefabs.SetReferences(broom.GetComponent<Broom>(), "_dustClumps", clumps);
        }

        private static GameObject Place(string name, Vector3 position)
        {
            GameObject existing = GameObject.Find(name);
            if (existing != null)
                return existing;

            GameObject item = CleaningPrefabs.Create(name);
            item.transform.position = position;
            return item;
        }

        /// <summary>이미 깔려 있는 구역 바닥들을 이름으로 되찾는다.</summary>
        private static BoxCollider[] FindZoneFloors()
        {
            var floors = new BoxCollider[ZoneCount];
            for (int index = 0; index < ZoneCount; index++)
            {
                GameObject floor = GameObject.Find($"Zone Floor {index + 1}");
                floors[index] = floor != null ? floor.GetComponent<BoxCollider>() : null;
            }

            return floors;
        }

        // ---------- 얼룩과 쓰레기 ----------

        private static void CreateWindowsWithStains(Transform northWall, List<GrimeSpot> spots)
        {
            Material pane = LoadCleaningMaterial("WindowPane");

            // 3구역(창문닦이) 북쪽 벽에 창문 두 개를 붙인다.
            float[] windowCenters = { 18.5f, 21.5f };
            for (int index = 0; index < windowCenters.Length; index++)
            {
                var window = new GameObject($"Window {index + 1}");
                window.transform.position = new Vector3(
                    windowCenters[index], 1.3f, northWall.position.z - 0.17f);
                window.transform.rotation = Quaternion.identity;

                GameObject paneQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                paneQuad.name = "Pane";
                Object.DestroyImmediate(paneQuad.GetComponent<Collider>());
                paneQuad.transform.SetParent(window.transform, false);
                paneQuad.transform.localScale = new Vector3(1.8f, 1.2f, 1f);
                paneQuad.GetComponent<Renderer>().sharedMaterial = pane;
                paneQuad.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

                spots.Add(CleaningPrefabs.CreateWindowStain(window.transform, new Vector3(-0.45f, 0.2f, -0.03f), 0.5f));
                spots.Add(CleaningPrefabs.CreateWindowStain(window.transform, new Vector3(0.4f, -0.25f, -0.03f), 0.42f));
            }
        }

        private static void CreateFloorStains(BoxCollider floor, List<GrimeSpot> spots)
        {
            var parent = new GameObject("Floor Stains");
            // Collider.bounds는 물리 갱신 전(batchmode의 갓 만든 바닥)에는 0이라 쓰지 않는다.
            Vector3 center = FloorCenter(floor, out float floorTop);
            parent.transform.position = new Vector3(center.x, 0f, center.z);
            Vector2[] offsets = { new Vector2(-2f, 2f), new Vector2(1.5f, 3f), new Vector2(-1f, -2f), new Vector2(2f, -0.5f) };
            for (int index = 0; index < offsets.Length; index++)
            {
                Transform stain = CleaningPrefabs.CreateFloorStain(parent.transform, index + 1);
                stain.position = new Vector3(
                    center.x + offsets[index].x, floorTop + 0.012f, center.z + offsets[index].y);
                stain.rotation = Quaternion.Euler(90f, index * 70f, 0f);
                spots.Add(stain.GetComponentInChildren<GrimeSpot>());
            }
        }

        /// <summary>바닥 큐브의 중심과 윗면 높이를 Transform에서 계산한다.</summary>
        private static Vector3 FloorCenter(BoxCollider floor, out float top)
        {
            Transform floorTransform = floor.transform;
            top = floorTransform.position.y + floorTransform.lossyScale.y * 0.5f;
            return floorTransform.position;
        }

        private static Material LoadCleaningMaterial(string name)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>($"Assets/Materials/Cleaning/{name}.mat");
            if (material == null)
                Debug.LogError($"Assets/Materials/Cleaning/{name}.mat 이 없습니다.");
            return material;
        }

        private static Material EnsureMaterial(string name, Color color)
        {
            if (!AssetDatabase.IsValidFolder(MaterialFolder))
                AssetDatabase.CreateFolder("Assets/Materials", "ItemTest");
            string path = $"{MaterialFolder}/{name}.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null)
                return existing;

            var material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            material.SetColor("_BaseColor", color);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static void ReplaceInBuildSettings()
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            scenes.RemoveAll(entry => entry.path == SourceScenePath || entry.path == ScenePath);
            scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
