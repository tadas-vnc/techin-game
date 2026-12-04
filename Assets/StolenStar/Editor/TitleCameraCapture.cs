using System.IO;
using UnityEditor;
using UnityEngine;

internal static class TitleCameraCapture
{
    private const string PosePath = "Assets/StolenStar/Resources/TitleCameraPose.json";
    private const string ExteriorScene = "Assets/Scenes/WorkshopExterior.unity";

    [InitializeOnLoadMethod]
    private static void CaptureFirstView()
    {
        if (!Application.isBatchMode && !HasCapture())
            EditorApplication.update += CaptureWhenReady;
    }

    private static void CaptureWhenReady()
    {
        var view = SceneView.lastActiveSceneView;
        if (view == null || view.camera == null || view.camera.pixelHeight <= 0 ||
            UnityEngine.SceneManagement.SceneManager.GetActiveScene().path != ExteriorScene ||
            EditorApplication.isPlayingOrWillChangePlaymode)
            return;

        EditorApplication.update -= CaptureWhenReady;
        if (!HasCapture())
            Capture(view);
    }

    [MenuItem("The Stolen Star/Use Scene View as Title Camera")]
    private static void CaptureCurrentView()
    {
        var view = SceneView.lastActiveSceneView;
        if (view == null || view.camera == null ||
            UnityEngine.SceneManagement.SceneManager.GetActiveScene().path != ExteriorScene)
        {
            Debug.LogWarning("Open WorkshopExterior and frame the title shot in the Scene view first.");
            return;
        }

        Capture(view);
    }

    private static void Capture(SceneView view)
    {
        var camera = view.camera;
        var pose = new WorkshopTitleCameraPose
        {
            version = 1,
            position = view.pivot - view.rotation * Vector3.forward * view.cameraDistance,
            rotation = view.rotation,
            fieldOfView = camera.fieldOfView,
            orthographic = view.orthographic,
            orthographicSize = camera.orthographicSize
        };
        File.WriteAllText(PosePath, JsonUtility.ToJson(pose, true));
        AssetDatabase.ImportAsset(PosePath);
        Debug.Log($"Saved title camera from Scene view at {pose.position.ToString("F3")}.");
    }

    private static bool HasCapture() => File.Exists(PosePath) &&
        JsonUtility.FromJson<WorkshopTitleCameraPose>(File.ReadAllText(PosePath))?.version == 1;
}
