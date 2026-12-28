using System;
using System.Collections.Generic;
using OverCleaning.InGame;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace OverCleaning.EditorTools
{
    /// <summary>
    /// 스테이지 씬들을 DustCleaningTest에서 떠 만든다. 원본 씬을 통째로 복사한 뒤
    /// 호텔 방 하나로 줄이고, 스테이지마다 정해진 도구만 남겨 참조를 다시 잇는다.
    /// 도구와 UI는 원본의 것을 그대로 쓴다.
    ///
    /// 캐릭터(키 1.8m)와 침대(퀸, 1.7×2.3m)가 실제 크기다. 실제 스탠다드 객실(약 4×7m)은
    /// 4명이 놀기엔 좁아 1층은 10×9m, 2층은 12×10m로 키웠다.
    /// 서쪽 끝 4m는 침실, 동쪽 벽은 거실이고 그 사이는 비워 둔다. 가구와 도구는 창문이 있는
    /// 북쪽 벽을 기준으로, 입구 줄과 쓰레기통은 남쪽 벽을 기준으로 놓는다.
    /// 이미 있는 스테이지 씬은 덮어쓴다.
    /// </summary>
    public static class StageSceneBuilder
    {
        private const string SourceScenePath = "Assets/Scenes/DustCleaningTest.unity";
        private const string SceneFolder = "Assets/Scenes/Stages";
        private const string StageFolder = "Assets/Stages";

        private const float BedroomWidth = 4f;
        private const float WallThickness = 0.35f;
        private const float WallHeight = 2f;

        [Flags]
        private enum StageItems
        {
            Broom = 1,
            Vacuum = 2,
            WindowWiper = 4,
            Sofa = 8,
            Mop = 16,
            Plant = 32,
        }

        private readonly struct StageLayout
        {
            public readonly string Name;
            public readonly float Width;
            public readonly float Depth;
            public readonly StageItems Items;

            public StageLayout(string name, float width, float depth, StageItems items)
            {
                Name = name;
                Width = width;
                Depth = depth;
                Items = items;
            }

            public bool Has(StageItems item) => (Items & item) != 0;
        }

        private static readonly StageLayout[] Stages =
        {
            new StageLayout("Stage1-1", 10f, 9f, StageItems.Broom),
            new StageLayout("Stage1-2", 10f, 9f, StageItems.Broom | StageItems.Plant),
            new StageLayout("Stage1-3", 10f, 9f, StageItems.Broom | StageItems.Plant | StageItems.WindowWiper),
            new StageLayout("Stage2-1", 12f, 10f, StageItems.Vacuum | StageItems.Plant | StageItems.WindowWiper),
            new StageLayout("Stage2-2", 12f, 10f,
                StageItems.Vacuum | StageItems.Plant | StageItems.WindowWiper | StageItems.Sofa),
            new StageLayout("Stage2-3", 12f, 10f,
                StageItems.Vacuum | StageItems.Plant | StageItems.WindowWiper | StageItems.Sofa | StageItems.Mop),
        };

        [MenuItem("Tools/OverCleaning/스테이지 씬 만들기")]
        public static void Run()
        {
            if (!EditorUtility.DisplayDialog("스테이지 씬 만들기",
                    "DustCleaningTest에서 스테이지 씬을 다시 만듭니다. 이미 있는 스테이지 씬은 덮어씁니다.",
                    "만들기", "취소"))
                return;
            BuildAll();
        }

        public static void BuildAll()
        {
            if (!AssetDatabase.IsValidFolder(SceneFolder))
                AssetDatabase.CreateFolder("Assets/Scenes", "Stages");
            // 덮어쓸 씬이 열려 있으면 디스크의 새 내용 대신 열린 것을 다시 쓰게 되므로 비워 둔다.
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);

            foreach (StageLayout stage in Stages)
            {
                string scenePath = $"{SceneFolder}/{stage.Name}.unity";
                Build(stage, scenePath);
                PointStageToScene(stage.Name);
                AddToBuildSettings(scenePath);
            }

            AssetDatabase.SaveAssets();
            Debug.Log("스테이지 씬 만들기 완료.");
        }

        private static void Build(StageLayout stage, string scenePath)
        {
            // 이미 있으면 내용만 덮어써 GUID를 지킨다. 빌드 목록이 GUID로 씬을 가리킨다.
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePath) != null)
            {
                System.IO.File.Copy(SourceScenePath, scenePath, true);
                AssetDatabase.ImportAsset(scenePath);
            }
            else
            {
                AssetDatabase.CopyAsset(SourceScenePath, scenePath);
            }
            Scene scene = EditorSceneManager.OpenScene(scenePath);

            float halfWidth = stage.Width * 0.5f;
            float halfDepth = stage.Depth * 0.5f;
            // 침실 칸(서쪽 끝 칸)의 가운데.
            float bedroomX = -halfWidth + BedroomWidth * 0.5f;

            Collider floor = BuildShell(halfWidth, halfDepth);
            ArrangeFurniture(halfWidth, halfDepth, bedroomX);
            List<GrimeSpot> spots = ArrangeGrime(stage, halfWidth, halfDepth, bedroomX);
            DustClump[] clumps = ArrangeTools(stage, halfWidth, halfDepth, bedroomX);

            GrimeField grimeField = Object.FindAnyObjectByType<GrimeField>();
            if (spots.Count == 0)
            {
                Object.DestroyImmediate(grimeField.gameObject);
                grimeField = null;
            }
            else
            {
                CleaningPrefabs.SetReferences(grimeField, "_spots", spots.ToArray());
            }

            DustField dustField = Object.FindAnyObjectByType<DustField>();
            CleaningPrefabs.SetReferences(dustField, "_floors", new Object[] { floor });
            var dustSettings = new SerializedObject(dustField);
            // 원본의 밀도(먼지 크기가 커서 듬성듬성)를 넓이에 맞춰 옮긴다. 7㎡마다 10개.
            dustSettings.FindProperty("_dustCount").intValue = Mathf.RoundToInt(stage.Width * stage.Depth / 7f * 10f);
            dustSettings.ApplyModifiedPropertiesWithoutUndo();

            GameRound gameRound = Object.FindAnyObjectByType<GameRound>();
            string music = stage.Name.StartsWith("Stage1-", StringComparison.Ordinal) ? "SunlitSweep" : "BubbleRelay";
            CleaningPrefabs.SetReference(gameRound, "_backgroundMusic",
                AssetDatabase.LoadAssetAtPath<AudioClip>($"Assets/Music/{music}.ogg"));
            CleaningPrefabs.SetReference(gameRound, "_grimeField", grimeField);
            CleaningPrefabs.SetReferences(gameRound, "_dustClumps", clumps);

            ArrangeSpawnPoints(halfDepth, 1f);
            ApplyRoomLook(halfWidth, halfDepth);

            CleaningPrefabs.RefreshNetworkObjectHashes();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        // ---------- 방 ----------

        /// <summary>바닥 한 장과 사방 벽. 남북 벽은 방 너비만, 동서 벽이 모서리까지 덮어 겹치지 않는다.</summary>
        private static Collider BuildShell(float halfWidth, float halfDepth)
        {
            Transform floors = Find("Map/Floor");
            Transform roomFloor = floors.Find("DustFloor_Room2");
            DestroyChildrenExcept(floors, roomFloor);
            roomFloor.name = "Room Floor";
            roomFloor.position = Vector3.zero;
            roomFloor.localScale = new Vector3(halfWidth * 2f, halfDepth * 2f, 1f);

            Transform walls = Find("Map/Walls");
            Transform west = walls.Find("Wall");
            Transform east = walls.Find("Wall (1)");
            Transform south = walls.Find("Wall (2)");
            Transform north = walls.Find("Wall (3)");
            DestroyChildrenExcept(walls, west, east, south, north);

            float sideX = halfWidth + WallThickness * 0.5f;
            float sideZ = halfDepth + WallThickness * 0.5f;
            var sideScale = new Vector3(WallThickness, WallHeight, halfDepth * 2f + WallThickness * 2f);
            var endScale = new Vector3(halfWidth * 2f, WallHeight, WallThickness);
            PlaceWall(west, new Vector3(-sideX, 0f, 0f), sideScale);
            PlaceWall(east, new Vector3(sideX, 0f, 0f), sideScale);
            PlaceWall(south, new Vector3(0f, 0f, -sideZ), endScale);
            PlaceWall(north, new Vector3(0f, 0f, sideZ), endScale);

            return roomFloor.GetComponent<Collider>();
        }

        private static void PlaceWall(Transform wall, Vector3 position, Vector3 scale)
        {
            wall.position = position + Vector3.up * WallHeight * 0.5f;
            wall.localScale = scale;
        }

        /// <summary>
        /// 침대는 머리를 서쪽 벽에 붙이고 양옆에 협탁을 둔다. 거실은 동쪽 벽의 TV 앞에
        /// 러그와 탁자를 둔다. 창문은 칸마다 하나다.
        /// </summary>
        private static void ArrangeFurniture(float halfWidth, float halfDepth, float bedroomX)
        {
            Transform furniture = Find("Furniture");
            Transform tvStand = furniture.Find("TV Stand");
            Transform tv = furniture.Find("TV");
            Transform rug = furniture.Find("Rug");
            Transform coffeeTable = furniture.Find("Coffee Table");
            DestroyChildrenExcept(furniture, tvStand, tv, rug, coffeeTable);

            Transform decor = Find("Hotel Decor");
            Transform bed = decor.Find("Hotel Bed");
            List<Transform> nightstands = FindChildren(decor, "Hotel Nightstand");
            DestroyChildrenExcept(decor, bed, nightstands[0], nightstands[1]);

            // 침대 길이 2.3m의 절반만큼 서쪽 벽에서 띄운다. 머리판이 +z라 -90도 돌려 서쪽을 보게 한다.
            float bedroomWest = bedroomX - BedroomWidth * 0.5f;
            float bedZ = halfDepth - 2.5f;
            Place(bed, new Vector3(bedroomWest + 1.17f, 0f, bedZ), -90f);
            Place(nightstands[0], new Vector3(bedroomWest + 0.27f, 0f, bedZ + 1.15f), 0f);
            Place(nightstands[1], new Vector3(bedroomWest + 0.27f, 0f, bedZ - 1.15f), 0f);

            // TV는 화면이 +z라 -90도 돌려 서쪽(방 안)을 보게 동쪽 벽에 붙인다.
            float tvZ = halfDepth - 3f;
            Place(tvStand, new Vector3(halfWidth - 0.27f, tvStand.position.y, tvZ), -90f);
            Place(tv, new Vector3(halfWidth - 0.17f, tv.position.y, tvZ), -90f);
            Place(rug, new Vector3(halfWidth - 1.8f, rug.position.y, tvZ), 90f);
            Place(coffeeTable, new Vector3(halfWidth - 1.4f, coffeeTable.position.y, tvZ), 90f);

            // 창문은 북쪽 벽 안쪽 면에 고르게 셋 단다. 카메라가 남쪽에서 보므로 이 면만 보인다.
            Transform[] windows = { Find("Window 1"), Find("Window 2"), Find("Window 3") };
            for (int index = 0; index < windows.Length; index++)
            {
                float x = -halfWidth + halfWidth * 2f * (index + 0.5f) / windows.Length;
                windows[index].position = new Vector3(x, windows[index].position.y, halfDepth - 0.02f);
            }
        }

        /// <summary>창문 얼룩은 창문닦이가, 바닥 얼룩은 물걸레가 있을 때만 남긴다. 창문 것이 앞 번호다.</summary>
        private static List<GrimeSpot> ArrangeGrime(StageLayout stage, float halfWidth, float halfDepth, float bedroomX)
        {
            var spots = new List<GrimeSpot>();
            for (int index = 1; index <= 3; index++)
            {
                Transform window = Find($"Window {index}", false);
                if (window == null)
                    continue;
                foreach (GrimeSpot spot in window.GetComponentsInChildren<GrimeSpot>(true))
                {
                    if (stage.Has(StageItems.WindowWiper))
                        spots.Add(spot);
                    else
                        Object.DestroyImmediate(spot.gameObject);
                }
            }

            Transform floorStains = Find("Floor Stains");
            if (!stage.Has(StageItems.Mop))
            {
                Object.DestroyImmediate(floorStains.gameObject);
                return spots;
            }

            // 가구 없는 바닥 위. 침실 쪽 둘, 거실 쪽 둘.
            Vector3[] positions =
            {
                new Vector3(bedroomX - 0.5f, 0f, halfDepth - 4.8f),
                new Vector3(bedroomX + 2.6f, 0f, halfDepth - 2.5f),
                new Vector3(halfWidth - 1.5f, 0f, halfDepth - 5.2f),
                new Vector3(halfWidth - 1.2f, 0f, halfDepth - 0.9f),
            };
            for (int index = floorStains.childCount - 1; index >= positions.Length; index--)
                Object.DestroyImmediate(floorStains.GetChild(index).gameObject);
            for (int index = 0; index < positions.Length; index++)
            {
                Transform stain = index < floorStains.childCount
                    ? floorStains.GetChild(index)
                    : CleaningPrefabs.CreateFloorStain(floorStains, index + 1);
                stain.position = positions[index] + Vector3.up * 0.012f;
                spots.Add(stain.GetComponentInChildren<GrimeSpot>(true));
            }

            return spots;
        }

        /// <summary>
        /// 열린 스테이지를 로비와 같은 호텔로 보이게 한다. 밝은 조명을 쓰고, 벽 아래에 갈색 띠와
        /// 아이보리 몰딩을, 러그 둘레에 갈색 테두리를 두르고, 가구의 모서리를 둥글린다. 다시 불러도 겹쳐 생기지 않는다.
        /// </summary>
        public static void ApplyRoomLook(float halfWidth, float halfDepth)
        {
            // 톤매핑은 아이보리를 연둣빛 회색으로 누르므로 스테이지 프로필에서는 끈다.
            // 그래서 해와 주변광을 합친 밝기가 1 근처여야 하얗게 날아가지 않는다.
            Find("Global Volume").GetComponent<Volume>().sharedProfile =
                AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/Settings/Stage Profile.asset");
            RenderSettings.ambientSkyColor = new Color(0.7f, 0.68f, 0.66f);
            RenderSettings.ambientEquatorColor = new Color(0.68f, 0.64f, 0.6f);
            RenderSettings.ambientGroundColor = new Color(0.5f, 0.45f, 0.4f);
            Light sun = Find("Directional Light").GetComponent<Light>();
            sun.color = new Color(1f, 0.97f, 0.92f);
            sun.useColorTemperature = false;
            sun.intensity = 0.9f;
            sun.shadowStrength = 0.55f;

            Camera camera = Find("Main Camera").GetComponent<Camera>();
            camera.backgroundColor = new Color(0.122f, 0.106f, 0.098f);
            camera.GetUniversalAdditionalCameraData().antialiasing =
                AntialiasingMode.SubpixelMorphologicalAntiAliasing;

            var wood = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Hotel/Hotel Dark Wood.mat");
            var ivory = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Hotel/Trim Ivory.mat");

            // 벽과 함께 반투명해지도록 WallFader가 있는 Walls 밑에 둔다. 남쪽 벽 안쪽은 카메라에 보이지 않는다.
            Transform walls = Find("Map/Walls");
            var northScale = new Vector3(halfWidth * 2f, 0f, 0f);
            var sideScale = new Vector3(0f, 0f, halfDepth * 2f);
            foreach ((string name, Material material, float height, float bottom, float thickness) in new[]
                     {
                         ("Wainscot", wood, 0.6f, 0f, 0.04f),
                         ("Moulding", ivory, 0.08f, 0.6f, 0.07f),
                     })
            {
                float y = bottom + height * 0.5f;
                Vector3 extra = new Vector3(0f, height, thickness);
                PlaceBox(walls, $"{name} North", material, new Vector3(0f, y, halfDepth), northScale + extra);
                extra = new Vector3(thickness, height, 0f);
                PlaceBox(walls, $"{name} West", material, new Vector3(-halfWidth, y, 0f), sideScale + extra);
                PlaceBox(walls, $"{name} East", material, new Vector3(halfWidth, y, 0f), sideScale + extra);
            }

            Transform rug = Find("Furniture/Rug");
            PlaceBox(rug.parent, "Rug Border", wood, new Vector3(rug.position.x, 0.004f, rug.position.z),
                new Vector3(rug.lossyScale.z + 0.24f, 0.008f, rug.lossyScale.x + 0.24f));

            RoundedBoxes.RoundAll(rug.parent);
            RoundedBoxes.RoundAll(Find("Hotel Decor"));
        }

        /// <summary>충돌하지 않는 장식 상자. 같은 이름이 있으면 그것을 고쳐 쓴다.</summary>
        private static void PlaceBox(Transform parent, string name, Material material, Vector3 position, Vector3 scale)
        {
            Transform box = parent.Find(name);
            if (box == null)
            {
                box = GameObject.CreatePrimitive(PrimitiveType.Cube).transform;
                Object.DestroyImmediate(box.GetComponent<Collider>());
                box.name = name;
                box.SetParent(parent);
            }

            box.position = position;
            box.localScale = scale;
            box.GetComponent<Renderer>().sharedMaterial = material;
        }

        // ---------- 도구 ----------

        /// <summary>스테이지에 없는 도구는 지우고, 남은 도구를 놓는다. 남긴 먼지 뭉치를 돌려준다.</summary>
        private static DustClump[] ArrangeTools(StageLayout stage, float halfWidth, float halfDepth, float bedroomX)
        {
            Object.DestroyImmediate(Find("Vacuum (1)").gameObject);

            Transform trashCan = Find("Trash Can");
            // 남쪽 벽에 붙이면 카메라에서 벽에 가려 보이지 않는다. 입구 줄보다 조금 안쪽 동쪽 벽에 둔다.
            trashCan.position = new Vector3(halfWidth - 0.45f, 0f, -halfDepth + 2.3f);

            KeepOrDestroy("Vacuum", stage.Has(StageItems.Vacuum), new Vector3(bedroomX + 1f, 0f, halfDepth - 5.1f));
            KeepOrDestroy("Broom", stage.Has(StageItems.Broom), new Vector3(bedroomX - 0.8f, 0f, halfDepth - 4.9f));
            KeepOrDestroy("Window Wiper", stage.Has(StageItems.WindowWiper),
                new Vector3(bedroomX + 0.9f, 0f, halfDepth - 0.6f));
            KeepOrDestroy("Sofa", stage.Has(StageItems.Sofa), new Vector3(halfWidth - 3f, 0f, halfDepth - 3f), -90f);
            KeepOrDestroy("Mop", stage.Has(StageItems.Mop), new Vector3(halfWidth - 2.8f, 0f, halfDepth - 5.7f));
            // 화분은 입구 옆 구석에 두고, 놓을 자리는 북쪽 벽 가운데 창문 앞에 둔다.
            KeepOrDestroy("Potted Plant", stage.Has(StageItems.Plant),
                new Vector3(-halfWidth + 1f, 0f, -halfDepth + 2.2f));
            KeepOrDestroy("Plant Spot", stage.Has(StageItems.Plant),
                new Vector3(0f, 0f, halfDepth - 0.6f));

            // 뭉치는 비어 있으면 보이지 않고, 쓸기 시작하면 쓸던 자리 앞으로 옮겨진다.
            var clumps = new List<DustClump>();
            for (int index = 1; index <= 4; index++)
            {
                Transform clump = Find($"Dust Clump {index}");
                if (!stage.Has(StageItems.Broom))
                {
                    Object.DestroyImmediate(clump.gameObject);
                    continue;
                }

                clump.position = new Vector3(-halfWidth + 0.5f + (index - 1) * 0.6f, 0f, -halfDepth + 0.5f);
                clumps.Add(clump.GetComponent<DustClump>());
            }

            return clumps.ToArray();
        }

        private static void KeepOrDestroy(string name, bool keep, Vector3 position, float yaw = 0f)
        {
            Transform item = Find(name);
            if (keep)
                Place(item, position, yaw);
            else
                Object.DestroyImmediate(item.gameObject);
        }

        /// <summary>입구(남쪽 벽) 앞에 한 줄로 선다.</summary>
        private static void ArrangeSpawnPoints(float halfDepth, float spacing)
        {
            Transform spawner = Find("PlayerSpawner");
            for (int index = 0; index < spawner.childCount; index++)
            {
                float x = (index - (spawner.childCount - 1) * 0.5f) * spacing;
                spawner.GetChild(index).position = new Vector3(x, 0f, -halfDepth + 1.2f);
            }
        }

        // ---------- 스테이지 등록 ----------

        private static void PointStageToScene(string stageName)
        {
            var definition = AssetDatabase.LoadAssetAtPath<Stages.StageDefinition>($"{StageFolder}/{stageName}.asset");
            if (definition == null)
            {
                Debug.LogWarning($"{stageName} 스테이지 에셋이 없습니다.");
                return;
            }

            var serialized = new SerializedObject(definition);
            serialized.FindProperty("_sceneName").stringValue = stageName;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void AddToBuildSettings(string scenePath)
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            if (scenes.Exists(scene => scene.path == scenePath))
                return;
            scenes.Add(new EditorBuildSettingsScene(scenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        // ---------- 공통 도우미 ----------

        private static Transform Find(string path, bool required = true)
        {
            GameObject found = GameObject.Find(path);
            if (found == null && required)
                throw new InvalidOperationException($"원본 씬에서 {path}을(를) 찾지 못했습니다.");
            return found != null ? found.transform : null;
        }

        private static List<Transform> FindChildren(Transform parent, string name)
        {
            var children = new List<Transform>();
            foreach (Transform child in parent)
            {
                if (child.name == name)
                    children.Add(child);
            }

            return children;
        }

        private static void DestroyChildrenExcept(Transform parent, params Transform[] kept)
        {
            for (int index = parent.childCount - 1; index >= 0; index--)
            {
                Transform child = parent.GetChild(index);
                if (Array.IndexOf(kept, child) < 0)
                    Object.DestroyImmediate(child.gameObject);
            }
        }

        private static void Place(Transform target, Vector3 position, float yaw)
        {
            target.position = position;
            target.rotation = Quaternion.Euler(0f, yaw, 0f);
        }
    }
}
