using UnityEditor;using UnityEngine;
namespace BlueMapMigration.Editor
{
    // Sheets of the new pixel-art look are shown pixel for pixel: no smoothing, no compression, no smaller copies.
    public sealed class PixelArtImporter:AssetPostprocessor
    {
        private void OnPreprocessTexture()
        {
            if(!assetPath.StartsWith("Assets/BlueMapCompletion/Runtime/Resources/BlueMapPixelArt/",System.StringComparison.Ordinal))return;
            var importer=(TextureImporter)assetImporter;
            importer.textureType=TextureImporterType.Default;importer.sRGBTexture=true;importer.isReadable=false;
            importer.mipmapEnabled=false;importer.filterMode=FilterMode.Point;importer.wrapMode=TextureWrapMode.Clamp;
            importer.npotScale=TextureImporterNPOTScale.None;importer.alphaIsTransparency=true;importer.alphaSource=TextureImporterAlphaSource.FromInput;
            importer.maxTextureSize=8192;importer.textureCompression=TextureImporterCompression.Uncompressed;
            var platform=importer.GetDefaultPlatformTextureSettings();platform.format=TextureImporterFormat.RGBA32;platform.textureCompression=TextureImporterCompression.Uncompressed;platform.maxTextureSize=8192;importer.SetPlatformTextureSettings(platform);
            importer.SetPlatformTextureSettings(new TextureImporterPlatformSettings{name="Standalone",overridden=true,format=TextureImporterFormat.RGBA32,textureCompression=TextureImporterCompression.Uncompressed,maxTextureSize=8192});
        }
    }
}
