using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// 一次性脚本：生成可玩场景 Assets/F1BrakeDemo/Demo.unity（空物体挂 DemoBootstrap）
public static class SceneSetup
{
    public static void Build()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var go = new GameObject("F1BrakeDemo");
        go.AddComponent<DemoBootstrap>();
        System.IO.Directory.CreateDirectory("Assets/F1BrakeDemo");
        EditorSceneManager.SaveScene(scene, "Assets/F1BrakeDemo/Demo.unity");
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene("Assets/F1BrakeDemo/Demo.unity", true) };
        AssetDatabase.SaveAssets();
        Debug.Log("[SceneSetup] 场景已生成: Assets/F1BrakeDemo/Demo.unity");
    }
}
