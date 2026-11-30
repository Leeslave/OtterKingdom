using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 광장의 "작업장" 버튼 (기획서 10 P1). 작업장 스위치(MergeWorkshopFeature)가 켜져 있고, 첫 집(house_1)을 지은 뒤에만 보인다.
/// 누르면 작업장 장소(Resources/MergeWorkshopZone → 씬 MergeWorkshop)로 간다.
/// 광장 씬은 손대지 않고 광장이 열릴 때 여기서 만든다 (광산의 오래된 갱도 입구와 같은 방식).
/// </summary>
public class MergeWorkshopEntrance : MonoBehaviour
{
    public const string RequiredDevelopment = "house_1";
    private const string Label = "작업장";

    private ZoneDefinition _zone;
    private Canvas _canvas;
    private bool _shown;
    private float _checkTimer;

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
        if (scene.name != ZoneTutorials.Plaza || !MergeWorkshopFeature.Enabled)
            return;
        if (!Application.CanStreamedLevelBeLoaded(MergeWorkshopPrototype.KingdomSceneName))
            return;
        var zone = Resources.Load<ZoneDefinition>(MergeWorkshopPrototype.ZoneResourcePath);
        if (zone == null)
            return;
        foreach (var root in scene.GetRootGameObjects())
            if (root.GetComponent<MergeWorkshopEntrance>() != null)
                return;
        var go = new GameObject("MergeWorkshopEntrance");
        SceneManager.MoveGameObjectToScene(go, scene);
        go.AddComponent<MergeWorkshopEntrance>().Setup(zone);
    }

    private void Setup(ZoneDefinition zone)
    {
        _zone = zone;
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
        bool open = settlement != null && settlement.IsLoaded && settlement.HasDevelopment(RequiredDevelopment);
        if (open != _shown) SetShown(open);
    }

    private void Enter()
    {
        var game = GameManager.Instance;
        if (game != null && game.IsModalOpen) return;
        var navigator = FindAnyObjectByType<SceneNavigator>();
        if (navigator == null || !navigator.TryGo(_zone))
        {
            if (game != null) game.ShowAlert("지금은 작업장에 갈 수 없어요");
        }
    }
}
