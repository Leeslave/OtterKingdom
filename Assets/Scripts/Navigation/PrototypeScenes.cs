using UnityEngine;
using UnityEngine.SceneManagement;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

/// <summary>
/// v2 씬(Assets/Scenes/Prototype)끼리 오가게 해 주는 길잡이.
/// v2 씬에서 플레이를 시작하면, 이름으로 씬을 열 때 같은 이름의 v2 씬이 있으면 그걸 연다
/// (v2 타이틀 → v2 광장 → v2 농장 …). v1 씬에서 시작하면 지금과 똑같이 v1만 쓴다.
/// 에디터에서는 빌드 목록에 없어도 경로로 열고, 빌드에서는 v2가 빌드 목록에 있을 때만 쓴다.
/// </summary>
public static class PrototypeScenes
{
    public const string Folder = "Assets/Scenes/Prototype/";

    /// <summary>지금 활성 씬이 v2인가 (겹쳐 연 작업장 씬은 활성 씬이 아니라서 광장 기준 그대로)</summary>
    public static bool Active => IsPrototype(SceneManager.GetActiveScene());

    public static bool IsPrototype(Scene scene) =>
        !string.IsNullOrEmpty(scene.path) && scene.path.StartsWith(Folder);

    /// <summary>지금 v2로 놀고 있고 이 이름의 v2 씬이 있으면 그 경로, 아니면 null</summary>
    public static string PathFor(string sceneName)
    {
        if (!Active || string.IsNullOrEmpty(sceneName))
            return null;
        string path = Folder + sceneName + ".unity";
#if UNITY_EDITOR
        return System.IO.File.Exists(path) ? path : null;
#else
        return SceneUtility.GetBuildIndexByScenePath(path) >= 0 ? path : null;
#endif
    }

    private static void LogRedirect(string path) => Debug.Log($"[PrototypeScenes] v2로 이동: {path}");

    public static void Load(string sceneName)
    {
        string path = PathFor(sceneName);
        if (path == null)
        {
            SceneManager.LoadScene(sceneName);
            return;
        }
        LogRedirect(path);
#if UNITY_EDITOR
        EditorSceneManager.LoadSceneInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Single));
#else
        SceneManager.LoadScene(path);
#endif
    }

    public static AsyncOperation LoadAsync(string sceneName)
    {
        string path = PathFor(sceneName);
        if (path == null)
            return SceneManager.LoadSceneAsync(sceneName);
        LogRedirect(path);
#if UNITY_EDITOR
        return EditorSceneManager.LoadSceneAsyncInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Single));
#else
        return SceneManager.LoadSceneAsync(path);
#endif
    }
}
