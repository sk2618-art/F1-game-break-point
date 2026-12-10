using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using System.IO;

public static class BuildMac
{
    public static void Build()
    {
        ShaderIncludeSetup.Ensure();
        // iPhone 9:16 竖屏窗口
        PlayerSettings.defaultScreenWidth = 450;
        PlayerSettings.defaultScreenHeight = 800;
        PlayerSettings.defaultIsNativeResolution = false;
        PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
        PlayerSettings.resizableWindow = true;
        PlayerSettings.runInBackground = true;
        string[] scenes = { "Assets/F1BrakeDemo/Demo.unity" };
        Directory.CreateDirectory("Builds");
        var r = BuildPipeline.BuildPlayer(scenes, "Builds/BreakPoint.app",
            BuildTarget.StandaloneOSX, BuildOptions.None);
        Debug.Log("[BuildMac] result=" + r.summary.result + " size=" + r.summary.totalSize);
        if (r.summary.result != BuildResult.Succeeded) EditorApplication.Exit(1);
    }
}
