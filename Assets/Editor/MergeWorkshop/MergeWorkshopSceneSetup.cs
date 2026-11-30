using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 작업장 머지 씬을 만든다 (기존 씬은 건드리지 않음).
/// - P0 테스트 씬 (빌드 목록에 넣지 않음): Tools/MergeWorkshop/Build Prototype Scene
/// - 본 게임 작업장 (기획서 10 P1): Tools/MergeWorkshop/Build In-Game Scene → 씬 MergeWorkshop + 장소 Resources/MergeWorkshopZone + Build Settings.
///   광장 입구는 스위치(Tools/MergeWorkshop/In-Game Workshop, 웹은 주소에 ?workshop=1)를 켜야 보인다.
/// 물품 그림은 Tools/MergeWorkshop/make_art.py가 만든 Assets/Art/MergeWorkshop, 완공 그림 · 해달 얼굴은 기존 자산.
/// </summary>
public static class MergeWorkshopSceneSetup
{
    public const string ScenePath = "Assets/Scenes/Prototype/MergeWorkshopPrototype.unity";
    public const string InGameScenePath = "Assets/Scenes/" + MergeWorkshopPrototype.KingdomSceneName + ".unity";
    private const string ZonePath = "Assets/Resources/" + MergeWorkshopPrototype.ZoneResourcePath + ".asset";
    private const string ToggleMenu = "Tools/MergeWorkshop/In-Game Workshop";
    private const string Art = "Assets/Art/MergeWorkshop/";
    private const string Otters = "Assets/Scriptable Obejects/Settlement/Otters";

    [MenuItem("Tools/MergeWorkshop/Build Prototype Scene")]
    public static void Build()
    {
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;
        BuildScene(ScenePath);
    }

    /// <summary>본 게임 작업장 씬 + 장소 + 빌드 목록 (여러 번 실행해도 같음). 배치: -executeMethod MergeWorkshopSceneSetup.BuildInGame</summary>
    [MenuItem("Tools/MergeWorkshop/Build In-Game Scene")]
    public static void BuildInGame()
    {
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;
        BuildScene(InGameScenePath);

        var zone = AssetDatabase.LoadAssetAtPath<ZoneDefinition>(ZonePath);
        if (zone == null)
        {
            if (!AssetDatabase.IsValidFolder("Assets/Resources"))
                AssetDatabase.CreateFolder("Assets", "Resources");
            zone = ScriptableObject.CreateInstance<ZoneDefinition>();
            AssetDatabase.CreateAsset(zone, ZonePath);
        }
        var zso = new SerializedObject(zone);
        zso.FindProperty("_zoneId").stringValue = MergeWorkshopPrototype.KingdomSceneName;
        zso.FindProperty("_displayName").stringValue = "작업장";
        zso.FindProperty("_subtitle").stringValue = "재료 합치기";
        zso.FindProperty("_lockedSubtitle").stringValue = "준비 중";
        if (zso.FindProperty("_icon").objectReferenceValue == null)
            zso.FindProperty("_icon").objectReferenceValue = Sprite("Assets/Art/Industry/Prop_Sawhorse.png");
        zso.FindProperty("_sceneName").stringValue = MergeWorkshopPrototype.KingdomSceneName;
        zso.FindProperty("_isAvailable").boolValue = true;
        zso.FindProperty("_requiredDevelopment").stringValue = MergeWorkshopEntrance.RequiredDevelopment;
        zso.FindProperty("_developmentLockedSubtitle").stringValue = "첫 집을 지으면 열려요";
        zso.FindProperty("_requiredLevel").intValue = 0;
        zso.FindProperty("_sortOrder").intValue = 20;
        zso.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(zone);

        var scenes = EditorBuildSettings.scenes.ToList();
        if (!scenes.Any(s => s.path == InGameScenePath))
        {
            scenes.Add(new EditorBuildSettingsScene(InGameScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"[MergeWorkshop] 본 게임 연결: {InGameScenePath}, {ZonePath}, Build Settings");
    }

    [MenuItem(ToggleMenu)]
    private static void ToggleInGame()
    {
        MergeWorkshopFeature.Enabled = !MergeWorkshopFeature.Enabled;
        Debug.Log("[MergeWorkshop] 본 게임 작업장 " + (MergeWorkshopFeature.Enabled ? "켬" : "끔"));
    }

    [MenuItem(ToggleMenu, true)]
    private static bool ToggleInGameCheck()
    {
        Menu.SetChecked(ToggleMenu, MergeWorkshopFeature.Enabled);
        return true;
    }

    private static void BuildScene(string path)
    {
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
        foreach (var order in MergeOrders.All.Concat(MergeKingdomOrders.Definitions))
            if (residents.Find(r => r.name == order.ResidentId) == null)
                Debug.LogError("[MergeWorkshop] 해달 없음: " + order.ResidentId);

        Directory.CreateDirectory(Path.GetDirectoryName(path));
        EditorSceneManager.SaveScene(scene, path);
        AssetDatabase.SaveAssets();
        Debug.Log($"[MergeWorkshop] {path} 만듦 (해달 {residents.Count}명)");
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
