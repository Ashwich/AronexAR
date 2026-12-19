using UnityEditor;
using UnityEngine;

namespace AronexEditor
{
    /// <summary>Import settings for the Blender-made gun / prop models in Resources/Guns.</summary>
    public class AronexModelImport : AssetPostprocessor
    {
        void OnPreprocessModel()
        {
            if (!assetPath.Contains("/Resources/Guns/")) return;
            var mi = (ModelImporter)assetImporter;
            mi.bakeAxisConversion = true;
            mi.useFileScale = true;
            mi.globalScale = 1f;
            mi.importAnimation = false;
            mi.importCameras = false;
            mi.importLights = false;
            mi.importBlendShapes = false;
            mi.importNormals = ModelImporterNormals.Import;
            mi.meshCompression = ModelImporterMeshCompression.Off;
            mi.isReadable = false;
            mi.addCollider = false;
            mi.animationType = ModelImporterAnimationType.None;
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        }

        /// <summary>Gun paintings: the "_m" maps hold numbers (metal, smoothness, glow), not colours.</summary>
        void OnPreprocessTexture()
        {
            if (assetPath.Contains("/Resources/UI/"))
            {
                // Flat menu art: exact size, no mipmaps, see-through edges, lossless-looking on phones.
                var ui = (TextureImporter)assetImporter;
                ui.textureType = TextureImporterType.Default;
                ui.npotScale = TextureImporterNPOTScale.None;
                ui.mipmapEnabled = false;
                ui.alphaIsTransparency = true;
                ui.wrapMode = TextureWrapMode.Clamp;
                ui.maxTextureSize = 2048;
                ui.textureCompression = TextureImporterCompression.Uncompressed;
                return;
            }
            if (!assetPath.Contains("/Resources/GunTex/")) return;
            var ti = (TextureImporter)assetImporter;
            bool mask = assetPath.EndsWith("_m.png"), normal = assetPath.EndsWith("_n.png");
            ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            ti.sRGBTexture = !mask && !normal;
            ti.alphaIsTransparency = false;
            ti.maxTextureSize = mask || normal ? 1024 : 2048;
            ti.mipmapEnabled = true;
            ti.anisoLevel = 4;
            // Phones: ASTC. Colour and normals get the sharper 5x5 blocks, the number maps 6x6.
            foreach (var platform in new[] { "Android", "iPhone" })
                ti.SetPlatformTextureSettings(new TextureImporterPlatformSettings
                {
                    name = platform, overridden = true, maxTextureSize = ti.maxTextureSize,
                    format = mask ? TextureImporterFormat.ASTC_6x6 : TextureImporterFormat.ASTC_5x5, compressionQuality = 50
                });
        }

        /// <summary>Restores nested parts the Blender script exported flat as "Name@Parent".</summary>
        void OnPostprocessModel(GameObject g)
        {
            if (!assetPath.Contains("/Resources/Guns/")) return;
            var all = g.GetComponentsInChildren<Transform>(true);
            var byName = new System.Collections.Generic.Dictionary<string, Transform>();
            foreach (var t in all) if (!t.name.Contains("@")) byName[t.name] = t;
            // Parents first: resolve until nothing is left (handles chains like A@B where B was B@C).
            for (int pass = 0; pass < 4; pass++)
            {
                bool any = false;
                foreach (var t in all)
                {
                    int at = t.name.IndexOf('@');
                    if (at < 0) continue;
                    string own = t.name.Substring(0, at), par = t.name.Substring(at + 1);
                    if (!byName.TryGetValue(par, out var parent)) continue;
                    t.SetParent(parent, true);
                    t.name = own;
                    byName[own] = t;
                    any = true;
                }
                if (!any) break;
            }
        }
    }

    public static class AronexProbe
    {
        [MenuItem("Aronex/Debug/Probe Gun Models")]
        public static void Probe()
        {
            foreach (var id in new[] { "props" })
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/AronexAR/Resources/Guns/" + id + ".fbx");
                if (prefab == null) { Debug.Log("[Probe] missing " + id); continue; }
                var inst = Object.Instantiate(prefab);
                inst.transform.position = Vector3.zero;
                inst.transform.rotation = Quaternion.identity;
                foreach (var t in inst.GetComponentsInChildren<Transform>())
                {
                    string n = t.name;
                    if (n == "Muzzle" || n == "ViewHip" || n == "ViewADS" || n == "Eject" || n == "HandR" || n == "HandL" || n == "Mag" || n == "Grip" || n == "Coin" || n == "Grenade" || t == inst.transform)
                        Debug.Log("[Probe] " + id + "/" + n + " pos=" + t.position.ToString("F3") + " rot=" + t.rotation.eulerAngles.ToString("F1") + " lscale=" + t.localScale.ToString("F2"));
                }
                var rs = inst.GetComponentsInChildren<Renderer>();
                var b = rs[0].bounds;
                foreach (var r in rs) b.Encapsulate(r.bounds);
                Debug.Log("[Probe] " + id + " bounds center=" + b.center.ToString("F3") + " size=" + b.size.ToString("F3") + " renderers=" + rs.Length);
                foreach (var r in rs)
                    if (r.name == "Upper" || r.name == "HandR" || r.name == "Frame")
                    {
                        Debug.Log("[Probe] " + id + "/" + r.name + " bounds center=" + r.bounds.center.ToString("F3") + " mats=" + string.Join(",", System.Array.ConvertAll(r.sharedMaterials, m => m != null ? m.name + "(" + m.shader.name + ")" : "null")));
                    }
                foreach (var r in rs)
                    Debug.Log("[ProbeR] " + id + " " + r.name + " parent=" + r.transform.parent.name + " c=" + r.bounds.center.ToString("F3") + " s=" + r.bounds.size.ToString("F3"));
                Object.DestroyImmediate(inst);
            }
        }
    }
}
