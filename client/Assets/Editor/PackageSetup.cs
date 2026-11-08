// Installs the packages the game needs at the version Unity recommends for this editor.
// Run: Unity -batchmode -nographics -projectPath client -executeMethod Lemurian.EditorTools.PackageSetup.Install -logFile x.log
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEditor.PackageManager.Requests;
using UnityEngine;

namespace Lemurian.EditorTools
{
    public static class PackageSetup
    {
        static AddRequest _req;

        public static void Install()
        {
            _req = Client.Add("com.unity.render-pipelines.universal");
            EditorApplication.update += Wait;
        }

        static void Wait()
        {
            if (!_req.IsCompleted) return;
            EditorApplication.update -= Wait;
            Debug.Log("PACKAGE " + _req.Status + " " + (_req.Result != null ? _req.Result.packageId : "") + " " + (_req.Error != null ? _req.Error.message : ""));
            EditorApplication.Exit(_req.Status == StatusCode.Success ? 0 : 1);
        }
    }
}
