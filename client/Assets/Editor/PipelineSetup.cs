// Creates the URP pipeline asset and makes it the default for every quality level.
// Run: Unity -batchmode -nographics -quit -projectPath client -executeMethod Lemurian.EditorTools.PipelineSetup.CreateAssets
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Lemurian.EditorTools
{
    public static class PipelineSetup
    {
        const string Dir = "Assets/Settings";
        const string RendererPath = Dir + "/Lemurian_Renderer.asset";
        const string PipelinePath = Dir + "/Lemurian_URP.asset";

        [MenuItem("Lemurian/Create URP Assets")]
        public static void CreateAssets()
        {
            Directory.CreateDirectory(Dir);
            var pipe = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath);
            if (pipe == null)
            {
                var rd = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(rd, RendererPath);
                try
                {
                    var ssao = ScriptableObject.CreateInstance<ScreenSpaceAmbientOcclusion>();
                    ssao.name = "SSAO";
                    AssetDatabase.AddObjectToAsset(ssao, rd);
                    rd.rendererFeatures.Add(ssao);
                    EditorUtility.SetDirty(rd);
                }
                catch (System.Exception e) { Debug.LogWarning("SSAO feature skipped: " + e.Message); }
                pipe = UniversalRenderPipelineAsset.Create(rd);
                AssetDatabase.CreateAsset(pipe, PipelinePath);
            }
            pipe.supportsHDR = true;
            pipe.msaaSampleCount = 4;
            pipe.shadowDistance = 85f;
            pipe.shadowCascadeCount = 3;
            pipe.supportsCameraDepthTexture = true;
            EditorUtility.SetDirty(pipe);
            GraphicsSettings.defaultRenderPipeline = pipe;
            int cur = QualitySettings.GetQualityLevel();
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = pipe;
            }
            QualitySettings.SetQualityLevel(cur, false);
            AssetDatabase.SaveAssets();
            Debug.Log("URP assets ready: " + PipelinePath);
        }
    }
}
