using System;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Builds the browser version into Builds/Web. The settings it changes are put back afterwards: the product name in
// particular has to stay as it is in the project, because the saves on this computer are filed under it.
internal static class WebBuild
{
    private const string Folder = "Builds/Web";

    [MenuItem("Stolen Star/Build for Web")]
    public static void Build()
    {
        string name = PlayerSettings.productName, company = PlayerSettings.companyName, template = PlayerSettings.WebGL.template;
        var compression = PlayerSettings.WebGL.compressionFormat;
        bool fallback = PlayerSettings.WebGL.decompressionFallback, background = PlayerSettings.runInBackground;
        BuildReport report;
        try
        {
            PlayerSettings.productName = "The Stolen Star";
            PlayerSettings.companyName = "StolenStar";
            PlayerSettings.WebGL.template = "PROJECT:StolenStar";
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = true; // (works on any web host, whatever headers it sends)
            PlayerSettings.runInBackground = false;
            report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Scenes/WorkshopExterior.unity" }, locationPathName = Folder, target = BuildTarget.WebGL, targetGroup = BuildTargetGroup.WebGL,
            });
        }
        finally
        {
            PlayerSettings.productName = name;
            PlayerSettings.companyName = company;
            PlayerSettings.WebGL.template = template;
            PlayerSettings.WebGL.compressionFormat = compression;
            PlayerSettings.WebGL.decompressionFallback = fallback;
            PlayerSettings.runInBackground = background;
        }
        if (report.summary.result != BuildResult.Succeeded) throw new BuildFailedException("The web build failed: " + report.summary.result);
        Debug.Log($"Web build done: {Folder}, {report.summary.totalSize / 1048576} MB, {report.summary.totalTime}");
    }
}
