// Normal maps (`*_n.jpg`) must import as normal maps; everything in Resources/Tex tiles with mipmaps and anisotropy.
using UnityEditor;

namespace Lemurian.EditorTools
{
    public sealed class TextureImport : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith("Assets/Resources/Tex/")) return;
            var ti = (TextureImporter)assetImporter;
            ti.textureType = assetPath.EndsWith("_n.jpg") ? TextureImporterType.NormalMap : TextureImporterType.Default;
            ti.mipmapEnabled = true;
            ti.anisoLevel = 8;
            ti.maxTextureSize = 1024;
            ti.wrapMode = UnityEngine.TextureWrapMode.Repeat;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
        }
    }
}
