#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;

/// <summary>
/// Ensures Play Mode starts from the intro menu scene on fresh clones.
/// This avoids "blank screen" when the currently-open scene isn't MenuScene.
/// </summary>
[InitializeOnLoad]
internal static class PlayModeStartScene
{
    static PlayModeStartScene()
    {
        // Only set if the scene exists in this project.
        const string menuScenePath = "Assets/Scenes/MenuScene.unity";
        SceneAsset menuScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(menuScenePath);
        if (menuScene != null)
            EditorSceneManager.playModeStartScene = menuScene;
    }
}
#endif
