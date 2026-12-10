using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using System.IO;

// 编辑器加载后自动打开 Demo.unity，省掉手动找场景这一步
[InitializeOnLoad]
public static class DemoAutoOpen
{
    const string ScenePath = "Assets/F1BrakeDemo/Demo.unity";
    const string Flag = "F1Demo_AutoOpened";

    static DemoAutoOpen()
    {
        if (SessionState.GetBool(Flag, false)) return;
        SessionState.SetBool(Flag, true);
        EditorApplication.delayCall += Open;
    }

    static void Open()
    {
        if (!File.Exists(ScenePath)) return;
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (EditorSceneManager.GetActiveScene().path == ScenePath) return;
        var sc = EditorSceneManager.OpenScene(ScenePath);
        Debug.Log("[DemoAutoOpen] 已打开 " + ScenePath + "，自动进入 Play");
        EditorApplication.isPlaying = true;
    }
}
