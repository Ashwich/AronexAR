using UnityEditor;
using UnityEditor.SceneManagement;

namespace AronexEditor
{
    /// <summary>Batch-mode entry for the automated play-through (see Aronex.SmokeTest).</summary>
    [InitializeOnLoad]
    public static class AronexSmoke
    {
        const string Pending = "aronex_smoke_pending";

        // Packages (the ads plugin's dependency manager) can change scripting defines on startup, which queues a
        // recompile. Entering play mode before it ran made Unity reload all scripts in the middle of the test.
        // So the test waits until the editor is idle (surviving a script reload on the way), and once playing,
        // script reloads are held until it ends.
        static AronexSmoke()
        {
            if (SessionState.GetBool(Pending, false)) EditorApplication.update += WaitThenPlay;
        }

        public static void Run()
        {
            EditorPrefs.SetInt("ScriptCompilationDuringPlay", 1);   // recompile after finished playing
            SessionState.SetBool(Pending, true);
            EditorApplication.update += WaitThenPlay;
        }

        static int idleFrames;

        static void WaitThenPlay()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) { idleFrames = 0; return; }
            if (++idleFrames < 300) return;   // a few seconds of quiet
            EditorApplication.update -= WaitThenPlay;
            SessionState.SetBool(Pending, false);
            EditorSceneManager.OpenScene("Assets/Scenes/Main.unity");
            EditorApplication.LockReloadAssemblies();
            EditorApplication.EnterPlaymode();
        }
    }
}
