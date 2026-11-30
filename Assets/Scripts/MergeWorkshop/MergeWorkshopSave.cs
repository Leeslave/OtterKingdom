using System;
using UnityEngine;

/// <summary>
/// 작업장 P0 저장 (PlayerPrefs 한 칸, 본 게임 save.json과 따로).
/// 읽을 수 없는 저장은 지우지 않고 ".broken" 칸에 옮겨 두고 새로 시작한다.
/// </summary>
public static class MergeWorkshopSave
{
    public const string Key = "MergeWorkshopPrototype.v1";

    public static string ToJson(MergeWorkshopState state) => JsonUtility.ToJson(state);

    /// <summary>JSON → 상태. 비었거나 깨졌으면 null</summary>
    public static MergeWorkshopState FromJson(string json)
    {
        if (string.IsNullOrEmpty(json)) return null;
        try
        {
            var state = JsonUtility.FromJson<MergeWorkshopState>(json);
            if (state == null) return null;
            state.Normalize();
            return state;
        }
        catch (Exception)
        {
            return null;
        }
    }

    public static MergeWorkshopState Load()
    {
        string json = PlayerPrefs.GetString(Key, "");
        var state = FromJson(json);
        if (state != null) return state;
        if (!string.IsNullOrEmpty(json))
        {
            Debug.LogWarning("[MergeWorkshop] 저장을 읽지 못해 새로 시작해요 (옛 저장은 " + Key + ".broken)");
            PlayerPrefs.SetString(Key + ".broken", json);
        }
        return MergeWorkshopState.CreateNew();
    }

    public static void Save(MergeWorkshopState state)
    {
        PlayerPrefs.SetString(Key, ToJson(state));
        PlayerPrefs.Save();
    }

    public static void Delete()
    {
        PlayerPrefs.DeleteKey(Key);
        PlayerPrefs.Save();
    }
}
