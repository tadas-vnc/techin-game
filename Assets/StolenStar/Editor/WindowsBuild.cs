using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Builds the Windows version into Builds/Windows. Like WebBuild, it puts the settings back afterwards: the saves made in
// the editor are filed under the project's own name.
internal static class WindowsBuild
{
    private const string Folder = "Builds/Windows";

    [MenuItem("Stolen Star/Build for Windows")]
    public static void Build()
    {
        string name = PlayerSettings.productName, company = PlayerSettings.companyName, version = PlayerSettings.bundleVersion;
        BuildReport report;
        try
        {
            PlayerSettings.productName = "The Stolen Star";
            PlayerSettings.companyName = "StolenStar";
            PlayerSettings.bundleVersion = "1.0";
            report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Scenes/WorkshopExterior.unity" }, locationPathName = Folder + "/The Stolen Star.exe",
                target = BuildTarget.StandaloneWindows64, targetGroup = BuildTargetGroup.Standalone,
            });
        }
        finally
        {
            PlayerSettings.productName = name;
            PlayerSettings.companyName = company;
            PlayerSettings.bundleVersion = version;
        }
        if (report.summary.result != BuildResult.Succeeded) throw new BuildFailedException("The Windows build failed: " + report.summary.result);
        Debug.Log($"Windows build done: {Folder}, {report.summary.totalSize / 1048576} MB, {report.summary.totalTime}");
    }
}
