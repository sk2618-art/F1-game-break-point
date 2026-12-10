using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using System.IO;

public static class BuildiOS
{
    public static void Build()
    {
        ShaderIncludeSetup.Ensure();

        PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
        PlayerSettings.allowedAutorotateToPortrait = true;
        PlayerSettings.allowedAutorotateToLandscapeLeft = false;
        PlayerSettings.allowedAutorotateToLandscapeRight = false;
        PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
        PlayerSettings.iOS.targetOSVersionString = "16.0";
        PlayerSettings.iOS.sdkVersion = iOSSdkVersion.DeviceSDK;
        PlayerSettings.iOS.targetDevice = iOSTargetDevice.iPhoneAndiPad;
        PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.iOS, "com.breakpointstudio.breakpoint");
        PlayerSettings.iOS.appleDeveloperTeamID = System.Environment.GetEnvironmentVariable("BP_IOS_TEAM") ?? "";
        PlayerSettings.iOS.appleEnableAutomaticSigning = true;
        PlayerSettings.productName = "Break Point";

        string[] scenes = { "Assets/F1BrakeDemo/Demo.unity" };
        Directory.CreateDirectory("Builds");
        var r = BuildPipeline.BuildPlayer(scenes, "Builds/iOS",
            BuildTarget.iOS, BuildOptions.None);
        Debug.Log("[BuildiOS] result=" + r.summary.result + " size=" + r.summary.totalSize);
        if (r.summary.result != BuildResult.Succeeded) EditorApplication.Exit(1);
    }
}
