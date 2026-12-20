using System.Reflection;
using OverCleaning.InGame;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;

namespace OverCleaning.EditorTools
{
    /// <summary>씬 생성 도구에서 공통 프리팹을 배치하고 씬마다 다른 참조를 연결한다.</summary>
    internal static class CleaningPrefabs
    {
        public static GameObject Create(string name, Transform parent = null)
        {
            string path = $"Assets/Prefabs/Cleaning/{name}.prefab";
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
                throw new System.InvalidOperationException($"프리팹을 찾지 못했습니다. {path}");
            return (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        }

        public static void SetReference(Component component, string property, Object value)
        {
            var serialized = new SerializedObject(component);
            serialized.FindProperty(property).objectReferenceValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void SetReferences(Component component, string property, Object[] values)
        {
            var serialized = new SerializedObject(component);
            SerializedProperty array = serialized.FindProperty(property);
            array.arraySize = values.Length;
            for (int index = 0; index < values.Length; index++)
                array.GetArrayElementAtIndex(index).objectReferenceValue = values[index];
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        public static GrimeField CreateGrimeField(GrimeSpot[] spots)
        {
            GrimeField field = Create("Grime Field").GetComponent<GrimeField>();
            SetReferences(field, "_spots", spots);
            return field;
        }

        public static GrimeSpot CreateWindowStain(Transform parent, Vector3 position, float size)
        {
            GameObject stain = Create("Window Stain", parent);
            stain.transform.localPosition = position;
            stain.transform.localScale = new Vector3(size, size, 1f);
            PrefabUtility.RecordPrefabInstancePropertyModifications(stain.transform);
            return stain.GetComponent<GrimeSpot>();
        }

        public static Transform CreateFloorStain(Transform parent, int number)
        {
            GameObject stain = Create("Floor Stain", parent);
            stain.name = $"Floor Stain {number}";
            return stain.transform;
        }

        /// <summary>
        /// 빗자루로 쓸어 모은 먼지가 뭉칠 자리들을 만든다. 비어 있으면 보이지 않으므로
        /// 아무 자리에나 두면 되고, 쓸기 시작하면 쓸던 자리 앞에 깔린다.
        /// </summary>
        public static DustClump[] EnsureDustClumps(Vector3 start, TrashCan trashCan, DustField dustField)
        {
            // 예전 단일 뭉치는 1번으로 이름을 바꿔 소급한다.
            GameObject legacy = GameObject.Find("Dust Clump");
            if (legacy != null)
                legacy.name = "Dust Clump 1";

            var clumps = new DustClump[4];
            for (int index = 0; index < clumps.Length; index++)
            {
                string name = $"Dust Clump {index + 1}";
                GameObject existing = GameObject.Find(name);
                if (existing != null)
                {
                    clumps[index] = existing.GetComponent<DustClump>();
                    continue;
                }

                DustClump clump = Create("Dust Clump").GetComponent<DustClump>();
                clump.name = name;
                SetReference(clump, "_dustField", dustField);
                SetReference(clump, "_trashCan", trashCan);
                clump.transform.position = start + Vector3.right * (index * 0.8f);
                clumps[index] = clump;
            }

            return clumps;
        }

        // 복사한 씬에서도 저장 전에 각 네트워크 오브젝트의 식별자를 갱신한다.
        public static void RefreshNetworkObjectHashes()
        {
            MethodInfo onValidate = typeof(NetworkObject).GetMethod(
                "OnValidate", BindingFlags.Instance | BindingFlags.NonPublic);
            foreach (NetworkObject networkObject in Object.FindObjectsByType<NetworkObject>())
            {
                onValidate?.Invoke(networkObject, null);
                if (PrefabUtility.IsPartOfPrefabInstance(networkObject))
                    PrefabUtility.RecordPrefabInstancePropertyModifications(networkObject);
                EditorUtility.SetDirty(networkObject);
            }
        }
    }
}
