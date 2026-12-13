using System.IO;
using RubberbandRacing.Track;
using UnityEditor;
using UnityEngine;

namespace RubberbandRacing.EditorTools
{
    /// <summary>Bake the directional relief data after changing the bedroom props or their poses.</summary>
    public static class MountainReliefBaker
    {
        const string Folder = "Assets/_Game/Art/Sky/";
        const string Path = Folder + "MountainRelief.png";

        [MenuItem("Rubberband Racing/Art/Bake mountain relief")]
        public static void Bake()
        {
            const int n = ParkToys.Resolution;
            var atlas = new Texture2D(n * ParkToys.Count, n, TextureFormat.RGBA32, false, true);
            try
            {
                for (int i = 0; i < ParkToys.Count; i++)
                    atlas.SetPixels32(i * n, 0, n, n, ParkToys.Bake((ParkToys.Toy)i, n));
                atlas.Apply();
                File.WriteAllBytes(Path, atlas.EncodeToPNG());
            }
            finally { Object.DestroyImmediate(atlas); }
            AssetDatabase.ImportAsset(Path, ImportAssetOptions.ForceSynchronousImport);
            var import = (TextureImporter)AssetImporter.GetAtPath(Path);
            import.sRGBTexture = false;
            import.textureCompression = TextureImporterCompression.Uncompressed;
            import.alphaIsTransparency = false;
            import.wrapMode = TextureWrapMode.Clamp;
            import.filterMode = FilterMode.Trilinear;
            import.mipmapEnabled = true;
            import.npotScale = TextureImporterNPOTScale.None;
            AssetDatabase.WriteImportSettingsIfDirty(Path);
            AssetDatabase.ImportAsset(Path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(Path);
            if (!texture || texture.width != n * ParkToys.Count || texture.height != n)
                throw new System.InvalidOperationException("Mountain relief did not import at the requested resolution.");

            var sky = AssetDatabase.LoadAssetAtPath<Material>(Folder + "StylisedSky.mat");
            sky.SetTexture("_MountainRelief", texture);
            EditorUtility.SetDirty(sky);
            AssetDatabase.SaveAssetIfDirty(sky);
        }
    }
}
