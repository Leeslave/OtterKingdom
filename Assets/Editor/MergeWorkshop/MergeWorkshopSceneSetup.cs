using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 작업장 머지 P0 프로토타입 씬을 만든다 (기존 씬은 건드리지 않음, 빌드 목록에도 넣지 않음).
/// 물품 그림은 Tools/MergeWorkshop/make_art.py가 만든 Assets/Art/MergeWorkshop, 완공 그림 · 해달 얼굴은 기존 자산.
/// </summary>
public static class MergeWorkshopSceneSetup
{
    public const string ScenePath = "Assets/Scenes/Prototype/MergeWorkshopPrototype.unity";
    private const string Art = "Assets/Art/MergeWorkshop/";
    private const string Otters = "Assets/Scriptable Obejects/Settlement/Otters";

    [MenuItem("Tools/MergeWorkshop/Build Prototype Scene")]
    public static void Build()
    {
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var cameraGo = new GameObject("Main Camera");
        cameraGo.tag = "MainCamera";
        var camera = cameraGo.AddComponent<Camera>();
        camera.orthographic = true;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color32(0xF4, 0xE6, 0xCC, 0xFF);
        cameraGo.transform.position = new Vector3(0f, 0f, -10f);

        var root = new GameObject("MergeWorkshopPrototype");
        var prototype = root.AddComponent<MergeWorkshopPrototype>();
        var so = new SerializedObject(prototype);

        var icons = so.FindProperty("_itemIcons");
        icons.arraySize = MergeCatalog.All.Count;
        for (int i = 0; i < MergeCatalog.All.Count; i++)
            icons.GetArrayElementAtIndex(i).objectReferenceValue = Sprite(Art + "Merge_" + MergeCatalog.All[i].ItemId + ".png");

        Set(so, "_goldIcon", Sprite("Assets/Art/UI/Currency/Gold.png"));
        Set(so, "_chairPicture", Sprite("Assets/Art/Item/Furniture/ICON_Furniture_Bench.png"));
        Set(so, "_housePicture", Sprite("Assets/Art/Industry/TownHouse_Blue.png"));
        Set(so, "_stockpilePicture", Sprite("Assets/Art/Industry/Prop_WarehouseCrates.png"));
        Set(so, "_shelterPicture", Sprite("Assets/Art/Item/Furniture/ICON_Furniture_Picnic.png"));
        Set(so, "_finishPicture", Sprite("Assets/Art/Industry/Prop_Sawhorse.png"));

        var residents = new List<SettlementOtterDefinition>();
        foreach (var guid in AssetDatabase.FindAssets("t:SettlementOtterDefinition", new[] { Otters }))
        {
            var otter = AssetDatabase.LoadAssetAtPath<SettlementOtterDefinition>(AssetDatabase.GUIDToAssetPath(guid));
            if (otter != null) residents.Add(otter);
        }
        residents.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
        var list = so.FindProperty("_residents");
        list.arraySize = residents.Count;
        for (int i = 0; i < residents.Count; i++)
            list.GetArrayElementAtIndex(i).objectReferenceValue = residents[i];
        so.ApplyModifiedPropertiesWithoutUndo();

        // 주문에 나오는 해달이 다 있는지
        foreach (var order in MergeOrders.All)
            if (residents.Find(r => r.name == order.ResidentId) == null)
                Debug.LogError("[MergeWorkshop] 해달 없음: " + order.ResidentId);

        Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
        EditorSceneManager.SaveScene(scene, ScenePath);
        AssetDatabase.SaveAssets();
        Debug.Log($"[MergeWorkshop] {ScenePath} 만듦 (해달 {residents.Count}명)");
    }

    private static Sprite Sprite(string path)
    {
        var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        if (sprite == null)
            Debug.LogError("[MergeWorkshop] 그림 없음: " + path);
        return sprite;
    }

    private static void Set(SerializedObject so, string field, Object value)
    {
        var property = so.FindProperty(field);
        if (property == null)
        {
            Debug.LogError("[MergeWorkshop] 필드 없음: " + field);
            return;
        }
        property.objectReferenceValue = value;
    }
}
