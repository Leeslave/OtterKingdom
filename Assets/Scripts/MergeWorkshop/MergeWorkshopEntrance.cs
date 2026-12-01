using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 광장의 "작업장" 버튼 (기획서 10 P1). 작업장 스위치(MergeWorkshopFeature)가 켜져 있고, 첫 집(house_1)을 지은 뒤에만 보인다.
/// 누르면 작업장 장소(Resources/MergeWorkshopZone → 씬 MergeWorkshop)로 간다.
/// 광장 씬은 손대지 않고 광장이 열릴 때 여기서 만든다 (광산의 오래된 갱도 입구와 같은 방식).
/// v2 광장(Assets/Scenes/Prototype/Plaza)에서는 스위치 없이 보이고, 씬을 바꾸지 않고 작업장 씬을 광장 위에 겹쳐 연다 (닫으면 그대로 광장).
/// </summary>
public class MergeWorkshopEntrance : MonoBehaviour
{
    public const string RequiredDevelopment = "house_1";
    private const string Label = "작업장";

    private ZoneDefinition _zone;
    private bool _overlay;
    private Canvas _canvas;
    private bool _shown;
    private float _checkTimer;

    /// <summary>작업장 씬이 광장 위에 겹쳐 열리는 중 (작업장 쪽이 시작할 때 한 번 가져감)</summary>
    private static bool _overlayRequested;
    public static bool OverlayOpen { get; private set; }

    public static bool TakeOverlayRequest()
    {
        bool requested = _overlayRequested;
        _overlayRequested = false;
        return requested;
    }

    public static void OverlayClosed() => OverlayOpen = false;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        SceneManager.sceneLoaded += HandleSceneLoaded;
        Spawn(SceneManager.GetActiveScene());
    }

    private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode) => Spawn(scene);

    private static void Spawn(Scene scene)
    {
        if (scene.name != ZoneTutorials.Plaza)
            return;
        bool overlay = MergeWorkshopFeature.IsPrototypeScene(scene);
        if (!overlay && !MergeWorkshopFeature.Enabled)
            return;
        if (!CanLoadWorkshop(overlay))
        {
            if (overlay) Debug.LogWarning($"[작업장] 작업장 씬({WorkshopScenePath})을 열 수 없어 버튼을 만들지 않아요");
            return;
        }
        var zone = Resources.Load<ZoneDefinition>(MergeWorkshopPrototype.ZoneResourcePath);
        if (zone == null && !overlay)
            return;
        foreach (var root in scene.GetRootGameObjects())
            if (root.GetComponent<MergeWorkshopEntrance>() != null)
                return;
        var go = new GameObject("MergeWorkshopEntrance");
        SceneManager.MoveGameObjectToScene(go, scene);
        go.AddComponent<MergeWorkshopEntrance>().Setup(zone, overlay);
        if (overlay) Debug.Log($"[작업장] v2 광장에 버튼 준비 ({scene.path}) — 첫 집({RequiredDevelopment})을 지으면 보여요");
    }

    private const string WorkshopScenePath = "Assets/Scenes/" + MergeWorkshopPrototype.KingdomSceneName + ".unity";

    // 에디터의 v2 광장에서는 빌드 목록과 상관없이 경로로 엶 (빌드는 빌드 목록에 있어야 함)
    private static bool CanLoadWorkshop(bool overlay)
    {
#if UNITY_EDITOR
        if (overlay) return System.IO.File.Exists(WorkshopScenePath);
#endif
        return Application.CanStreamedLevelBeLoaded(MergeWorkshopPrototype.KingdomSceneName);
    }

    private static void LoadWorkshopOverlay()
    {
#if UNITY_EDITOR
        UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(WorkshopScenePath,
            new LoadSceneParameters(LoadSceneMode.Additive));
#else
        SceneManager.LoadSceneAsync(MergeWorkshopPrototype.KingdomSceneName, LoadSceneMode.Additive);
#endif
    }

    private void Setup(ZoneDefinition zone, bool overlay)
    {
        _zone = zone;
        _overlay = overlay;
        OverlayOpen = false;
        var font = RuntimeUIKit.Style.TitleFont;
        if (font != null) font.TryAddCharacters(Label + "지금은 갈 수 없어요", out _);
        _canvas = RuntimeUIKit.CreateCanvas("MergeWorkshopEntry", 90, false);
        _canvas.transform.SetParent(transform, false);
        var button = RuntimeUIKit.CreateButton(_canvas.transform, Label, Enter, RuntimeUIKit.ButtonKind.Feature);
        var rect = (RectTransform)button.transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1f, 0f);
        rect.anchoredPosition = new Vector2(-40f, 270f);
        rect.sizeDelta = new Vector2(260f, 100f);
        SetShown(false);
        Check();
    }

    private void SetShown(bool shown)
    {
        if (_overlay && shown && !_shown) Debug.Log("[작업장] 작업장 버튼 보임 (오른쪽 아래)");
        _shown = shown;
        if (_canvas != null) _canvas.gameObject.SetActive(shown);
    }

    private void Update()
    {
        _checkTimer -= Time.unscaledDeltaTime;
        if (_checkTimer > 0f) return;
        Check();
    }

    private void Check()
    {
        _checkTimer = 0.5f;
        var settlement = SettlementManager.Instance;
        bool open = settlement != null && settlement.IsLoaded && settlement.HasDevelopment(RequiredDevelopment) && !OverlayOpen;
        if (open != _shown) SetShown(open);
    }

    private void Enter()
    {
        var game = GameManager.Instance;
        if (game != null && game.IsModalOpen) return;
        if (_overlay)
        {
            if (OverlayOpen) return;
            // 씬을 바꾸지 않고 광장 위에 겹쳐 엶 (광장 · GameManager가 그대로 살아 있음)
            _overlayRequested = true;
            OverlayOpen = true;
            SetShown(false);
            LoadWorkshopOverlay();
            return;
        }
        var navigator = FindAnyObjectByType<SceneNavigator>();
        if (navigator == null || !navigator.TryGo(_zone))
        {
            if (game != null) game.ShowAlert("지금은 작업장에 갈 수 없어요");
        }
    }
}
