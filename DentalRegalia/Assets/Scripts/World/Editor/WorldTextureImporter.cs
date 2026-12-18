using UnityEditor;
using UnityEngine;

namespace DentalRegalia.World.EditorTools
{
    /// <summary>
    /// マップと歩行シートの PNG をドット絵向けに取り込む(Point・無圧縮・ミップ無し・2の累乗に伸ばさない)。
    /// 対象: Assets/Resources/TK/maps/, Assets/Resources/TK/chars/, Assets/Resources/WorldTest/
    /// </summary>
    public class WorldTextureImporter : AssetPostprocessor
    {
        static bool Target(string path)
        {
            path = path.Replace('\\', '/');
            return path.StartsWith("Assets/Resources/TK/maps/") || path.StartsWith("Assets/Resources/TK/chars/")
                || path.StartsWith("Assets/Resources/WorldTest/");
        }

        public override int GetPostprocessOrder() => 10;

        void OnPreprocessTexture()
        {
            if (!Target(assetPath)) return;
            var ti = (TextureImporter)assetImporter;
            ti.textureType = TextureImporterType.Default;
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.mipmapEnabled = false;
            ti.filterMode = FilterMode.Point;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.alphaIsTransparency = true;
            ti.alphaSource = TextureImporterAlphaSource.FromInput;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.maxTextureSize = 8192;
            ti.isReadable = false;
            ti.sRGBTexture = true;
        }
    }
}
