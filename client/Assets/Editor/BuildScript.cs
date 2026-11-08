// Headless build: Unity -batchmode -projectPath client -executeMethod Lemurian.EditorTools.BuildScript.BuildMac -quit
// Output: <repo>/build/Lemurian.app. The game starts the local server itself (see GameBootstrap.TryStartServer).
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Lemurian.EditorTools
{
    public static class BuildScript
    {
        const string ScenePath = "Assets/Scenes/Main.unity";

        static string RepoRoot { get { return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..")); } }

        [MenuItem("Lemurian/Create Main Scene")]
        public static void CreateScene()
        {
            Directory.CreateDirectory(Path.Combine(Application.dataPath, "Scenes"));
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var cam = new GameObject("Main Camera");
            cam.tag = "MainCamera";
            cam.AddComponent<Camera>();
            cam.AddComponent<AudioListener>();
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        }

        /// Shaders are looked up by name at runtime, so they must be forced into the player.
        static void IncludeShaders()
        {
            var gs = AssetDatabase.LoadAssetAtPath<Object>("ProjectSettings/GraphicsSettings.asset");
            var so = new SerializedObject(gs);
            var list = so.FindProperty("m_AlwaysIncludedShaders");
            string[] names = { "Standard", "Sprites/Default", "Unlit/Color", "Universal Render Pipeline/Lit", "Universal Render Pipeline/Unlit", "Universal Render Pipeline/Terrain/Lit", "Skybox/Procedural", "Hidden/Universal Render Pipeline/FallbackError", "Lemurian/SurfFoam" };
            foreach (var n in names)
            {
                var sh = Shader.Find(n);
                if (sh == null) continue;
                bool have = false;
                for (int i = 0; i < list.arraySize; i++) if (list.GetArrayElementAtIndex(i).objectReferenceValue == sh) have = true;
                if (have) continue;
                list.arraySize++;
                list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = sh;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
        }

        [MenuItem("Lemurian/Build macOS")]
        public static void BuildMac()
        {
            PipelineSetup.CreateAssets();
            CreateScene();
            IncludeShaders();
            PlayerSettings.companyName = "Lemurian";
            PlayerSettings.productName = "Lemurian";
            PlayerSettings.defaultScreenWidth = 1920;
            PlayerSettings.defaultScreenHeight = 1080;
            PlayerSettings.fullScreenMode = FullScreenMode.MaximizedWindow;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = true;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Standalone, "id.lemurian.game");
            string outDir = Path.Combine(RepoRoot, "build");
            Directory.CreateDirectory(outDir);
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = Path.Combine(outDir, "Lemurian.app"),
                target = BuildTarget.StandaloneOSX,
                options = BuildOptions.None,
            });
            Debug.Log("BUILD " + report.summary.result + " size=" + report.summary.totalSize + " errors=" + report.summary.totalErrors);
            EditorApplication.Exit(report.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded ? 0 : 1);
        }
    }
}
