using UnityEditor;
using UnityEditor.SceneManagement;

namespace AronexEditor
{
    /// <summary>Batch-mode entry for the automated play-through (see Aronex.SmokeTest).</summary>
    public static class AronexSmoke
    {
        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/Main.unity");
            EditorApplication.EnterPlaymode();
        }
    }
}
