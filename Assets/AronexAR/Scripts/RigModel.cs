using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

namespace Aronex
{
    /// <summary>
    /// One model file from Resources/Rigs (made by Tools/blender/vm/export.py): meshes, bones, marker points and
    /// animation clips sampled at 30 fps. Loaded once and shared by every copy in the scene.
    /// </summary>
    public class RigFile
    {
        public class Part { public string name; public Vector3 pivot; public Mesh mesh; public string[] mats; public bool skinned; }

        public class Clip
        {
            public string name;
            public float dur, move;         // seconds; metres walked per loop
            public int frames, bones;
            public short[] boneKeys, rootKeys;
            public readonly Dictionary<string, short[]> parts = new Dictionary<string, short[]>();
            public readonly Dictionary<string, float> events = new Dictionary<string, float>();
            /// <summary>When (0..1) something happens in the clip, or -1.</summary>
            public float Event(string n) => events.TryGetValue(n, out var t) ? t : -1f;
        }

        public string name;
        public readonly Dictionary<string, Vector3> markers = new Dictionary<string, Vector3>();
        public readonly List<Part> parts = new List<Part>();
        public string[] boneNames;
        public short[] rest;
        public readonly Dictionary<string, Clip> clips = new Dictionary<string, Clip>();

        static readonly Dictionary<string, RigFile> cache = new Dictionary<string, RigFile>();

        public Clip Get(string n) => clips.TryGetValue(n, out var c) ? c : null;
        public Vector3 Marker(string n) => markers.TryGetValue(n, out var v) ? v : Vector3.zero;

        public static RigFile Load(string id)
        {
            if (cache.TryGetValue(id, out var f) && (f.parts.Count == 0 || f.parts[0].mesh != null)) return f;
            var ta = Resources.Load<TextAsset>("Rigs/" + id);
            if (ta == null) { Debug.LogError("[Aronex] Missing model Resources/Rigs/" + id); return null; }
            f = new RigFile { name = id };
            f.Read(ta.bytes);
            Resources.UnloadAsset(ta);
            cache[id] = f;
            return f;
        }

        // ---------------- reading ----------------

        byte[] d;
        int o;
        int Int() { int v = BitConverter.ToInt32(d, o); o += 4; return v; }
        float Float() { float v = BitConverter.ToSingle(d, o); o += 4; return v; }
        Vector3 Vec() => new Vector3(Float(), Float(), Float());
        string Str() { int n = BitConverter.ToUInt16(d, o); o += 2 + n; return Encoding.UTF8.GetString(d, o - n, n); }
        T[] Arr<T>(int n, int size) { var a = new T[n]; Buffer.BlockCopy(d, o, a, 0, n * size); o += n * size; return a; }

        void Read(byte[] bytes)
        {
            d = bytes;
            if (Encoding.ASCII.GetString(d, 0, 4) != "ARIG") throw new Exception("Not a rig file: " + name);
            o = 4;
            Int();   // version
            for (int i = Int(); i > 0; i--) { var k = Str(); markers[k] = Vec(); }
            int nm = Int();
            for (int i = 0; i < nm; i++) parts.Add(ReadMesh());
            boneNames = new string[Int()];
            for (int i = 0; i < boneNames.Length; i++) boneNames[i] = Str();
            if (boneNames.Length > 0)
            {
                rest = Arr<short>(boneNames.Length * 7, 2);
                var bind = new Matrix4x4[boneNames.Length];
                for (int i = 0; i < bind.Length; i++) bind[i] = Matrix4x4.TRS(Pos(rest, i * 7), Rot(rest, i * 7), Vector3.one).inverse;
                foreach (var p in parts) if (p.skinned) p.mesh.bindposes = bind;
            }
            foreach (var p in parts) p.mesh.UploadMeshData(true);
            for (int i = Int(); i > 0; i--)
            {
                var c = new Clip { name = Str(), dur = Float(), move = Float(), frames = Int(), bones = Int() };
                for (int e = Int(); e > 0; e--) { var k = Str(); c.events[k] = Float(); }
                c.boneKeys = Arr<short>(c.frames * c.bones * 7, 2);
                c.rootKeys = Arr<short>(c.frames * 7, 2);
                for (int e = Int(); e > 0; e--) { var k = Str(); c.parts[k] = Arr<short>(c.frames * 7, 2); }
                clips[c.name] = c;
            }
            d = null;
        }

        Part ReadMesh()
        {
            var p = new Part { name = Str(), pivot = Vec() };
            int n = Int();
            var v = Arr<float>(n * 3, 4);
            var nr = Arr<short>(n * 3, 2);
            var u = Arr<float>(n * 2, 4);
            var u2 = Arr<float>(n * 2, 4);
            var pos = new Vector3[n]; var nor = new Vector3[n]; var uv = new Vector2[n]; var uv2 = new Vector2[n];
            for (int i = 0; i < n; i++)
            {
                pos[i] = new Vector3(v[i * 3], v[i * 3 + 1], v[i * 3 + 2]);
                nor[i] = new Vector3(nr[i * 3], nr[i * 3 + 1], nr[i * 3 + 2]) / 32767f;
                uv[i] = new Vector2(u[i * 2], u[i * 2 + 1]);
                uv2[i] = new Vector2(u2[i * 2], u2[i * 2 + 1]);
            }
            var m = new Mesh { name = name + "_" + p.name, indexFormat = n > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            m.vertices = pos; m.normals = nor; m.uv = uv; m.uv2 = uv2;
            p.skinned = Int() == 1;
            if (p.skinned)
            {
                var ix = Arr<byte>(n * 4, 1);
                var w = Arr<float>(n * 4, 4);
                var bw = new BoneWeight[n];
                for (int i = 0; i < n; i++)
                    bw[i] = new BoneWeight
                    {
                        boneIndex0 = ix[i * 4], boneIndex1 = ix[i * 4 + 1], boneIndex2 = ix[i * 4 + 2], boneIndex3 = ix[i * 4 + 3],
                        weight0 = w[i * 4], weight1 = w[i * 4 + 1], weight2 = w[i * 4 + 2], weight3 = w[i * 4 + 3]
                    };
                m.boneWeights = bw;
            }
            int ns = Int();
            p.mats = new string[ns];
            m.subMeshCount = ns;
            for (int s = 0; s < ns; s++)
            {
                p.mats[s] = Str();
                int c = Int();
                m.SetTriangles(Arr<int>(c, 4), s, false);
            }
            m.RecalculateBounds();
            m.RecalculateTangents();
            p.mesh = m;
            return p;
        }

        // ---------------- keys (position in 0.1 mm, rotation in 1/32767) ----------------

        public static Vector3 Pos(short[] k, int i) => new Vector3(k[i] * 1e-4f, k[i + 1] * 1e-4f, k[i + 2] * 1e-4f);
        public static Quaternion Rot(short[] k, int i)
        {
            float x = k[i + 3], y = k[i + 4], z = k[i + 5], w = k[i + 6];
            float l = 1f / Mathf.Sqrt(x * x + y * y + z * z + w * w);
            return new Quaternion(x * l, y * l, z * l, w * l);
        }
    }

    /// <summary>Remembers which material each slot wants, so skins can be swapped at any time.</summary>
    public class MatSlots : MonoBehaviour { public string[] names; }

    /// <summary>
    /// A model in the scene, posed directly from a RigFile's clips. Guns are made of rigid parts (magazine, slide,
    /// bolt...); arms and zombies are skinned. Everything hangs under "Rig", which carries the whole-gun motion.
    /// </summary>
    public class RigModel : MonoBehaviour
    {
        public RigFile File { get; private set; }
        public Transform Rig { get; private set; }
        public readonly Dictionary<string, Transform> Parts = new Dictionary<string, Transform>();
        public readonly Dictionary<string, Vector3> Base = new Dictionary<string, Vector3>();
        public readonly List<Renderer> Renderers = new List<Renderer>();
        /// <summary>Bones of this model, or of the arms attached to it.</summary>
        public Transform[] Bones = new Transform[0];
        public string[] BoneNames = new string[0];
        public RigFile.Clip Clip { get; private set; }
        public float Time01 { get; private set; }

        struct Pose { public Vector3 p; public Quaternion r; }
        Pose[] fromBones;
        Pose fromRoot;
        readonly Dictionary<string, Pose> fromParts = new Dictionary<string, Pose>();
        float fade = 1f, fadeDur = 0.1f;

        public static RigModel Create(string id, Transform parent, string name = null)
        {
            var f = RigFile.Load(id);
            if (f == null) return null;
            var go = new GameObject(name ?? id);
            go.transform.SetParent(parent, false);
            var m = go.AddComponent<RigModel>();
            m.File = f;
            m.Rig = new GameObject("Rig").transform;
            m.Rig.SetParent(go.transform, false);
            if (f.boneNames.Length > 0) m.MakeBones(f);
            foreach (var p in f.parts) m.AddPart(f, p);
            return m;
        }

        void MakeBones(RigFile f)
        {
            BoneNames = f.boneNames;
            Bones = new Transform[f.boneNames.Length];
            for (int i = 0; i < Bones.Length; i++)
            {
                var t = new GameObject(f.boneNames[i]).transform;
                t.SetParent(Rig, false);
                t.localPosition = RigFile.Pos(f.rest, i * 7);
                t.localRotation = RigFile.Rot(f.rest, i * 7);
                Bones[i] = t;
            }
        }

        Renderer AddPart(RigFile f, RigFile.Part p)
        {
            var go = new GameObject(p.name);
            go.transform.SetParent(Rig, false);
            go.transform.localPosition = p.pivot;
            Renderer r;
            if (p.skinned)
            {
                var s = go.AddComponent<SkinnedMeshRenderer>();
                s.sharedMesh = p.mesh;
                s.bones = Bones;
                s.rootBone = Rig;
                s.quality = SkinQuality.Bone4;
                s.localBounds = new Bounds(new Vector3(0f, 0.9f, 0f), Vector3.one * 5f);
                r = s;
            }
            else
            {
                go.AddComponent<MeshFilter>().sharedMesh = p.mesh;
                r = go.AddComponent<MeshRenderer>();
            }
            r.sharedMaterials = new Material[p.mats.Length];
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            go.AddComponent<MatSlots>().names = p.mats;
            Parts[p.name] = go.transform;
            Base[p.name] = p.pivot;
            Renderers.Add(r);
            return r;
        }

        /// <summary>Adds the first-person arms; gun clips carry their bones.</summary>
        public void AddArms()
        {
            var f = RigFile.Load("arms");
            if (f == null) return;
            MakeBones(f);
            foreach (var p in f.parts) AddPart(f, p);
        }

        public Transform Part(string n) => Parts.TryGetValue(n, out var t) ? t : null;

        public int BoneIndex(string n) => Array.IndexOf(BoneNames, n);

        // ---------------- playing ----------------

        /// <summary>Switches to a clip, easing from the current pose over a moment.</summary>
        public void Play(string clip, float fadeTime = 0.1f)
        {
            var c = File.Get(clip);
            if (c == null || c == Clip) return;
            if (Clip != null && fadeTime > 0f)
            {
                if (fromBones == null || fromBones.Length != Bones.Length) fromBones = new Pose[Bones.Length];
                for (int i = 0; i < Bones.Length; i++) fromBones[i] = new Pose { p = Bones[i].localPosition, r = Bones[i].localRotation };
                fromRoot = new Pose { p = Rig.localPosition, r = Rig.localRotation };
                fromParts.Clear();
                foreach (var kv in Parts) fromParts[kv.Key] = new Pose { p = kv.Value.localPosition, r = kv.Value.localRotation };
                fade = 0f;
                fadeDur = fadeTime;
            }
            Clip = c;
        }

        /// <summary>Poses the model at t (0..1) of the current clip.</summary>
        public void Sample(float t, float dt)
        {
            if (Clip == null) return;
            Time01 = Mathf.Clamp01(t);
            if (fade < 1f) fade = Mathf.Min(1f, fade + dt / fadeDur);
            float w = fade * fade * (3f - 2f * fade);
            float ff = Time01 * (Clip.frames - 1);
            int a = Mathf.Min((int)ff, Clip.frames - 1), b = Mathf.Min(a + 1, Clip.frames - 1);
            float k = ff - a;
            int n = Mathf.Min(Clip.bones, Bones.Length);
            for (int i = 0; i < n; i++)
            {
                Key(Clip.boneKeys, (a * Clip.bones + i) * 7, (b * Clip.bones + i) * 7, k, out var p, out var r);
                if (w < 1f) { p = Vector3.Lerp(fromBones[i].p, p, w); r = Quaternion.Slerp(fromBones[i].r, r, w); }
                Bones[i].localPosition = p;
                Bones[i].localRotation = r;
            }
            {
                Key(Clip.rootKeys, a * 7, b * 7, k, out var p, out var r);
                if (w < 1f) { p = Vector3.Lerp(fromRoot.p, p, w); r = Quaternion.Slerp(fromRoot.r, r, w); }
                Rig.localPosition = p;
                Rig.localRotation = r;
            }
            foreach (var kv in Parts)
            {
                Vector3 p = Base[kv.Key];
                var r = Quaternion.identity;
                if (Clip.parts.TryGetValue(kv.Key, out var keys)) Key(keys, a * 7, b * 7, k, out p, out r);
                if (w < 1f && fromParts.TryGetValue(kv.Key, out var fp)) { p = Vector3.Lerp(fp.p, p, w); r = Quaternion.Slerp(fp.r, r, w); }
                kv.Value.localPosition = p;
                kv.Value.localRotation = r;
            }
        }

        static void Key(short[] k, int a, int b, float t, out Vector3 p, out Quaternion r)
        {
            p = Vector3.Lerp(RigFile.Pos(k, a), RigFile.Pos(k, b), t);
            r = Quaternion.Slerp(RigFile.Rot(k, a), RigFile.Rot(k, b), t);
        }

        /// <summary>First-frame offset of a part in a clip (e.g. how far a locked-back slide sits), metres along the barrel.</summary>
        public float Travel(string part, string clip)
        {
            var c = File.Get(clip);
            if (c == null || !c.parts.TryGetValue(part, out var k) || !Base.ContainsKey(part)) return 0f;
            return Mathf.Max(0f, Base[part].z - RigFile.Pos(k, 0).z);
        }
    }

    /// <summary>Materials for textured models: colour, metal / smoothness / shadow and normal maps from Resources/GunTex.</summary>
    public static class RigMats
    {
        static readonly Dictionary<string, Material> cache = new Dictionary<string, Material>();
        static Texture2D plainMask;

        public static Material Get(string tex, GunSkin skin = null, bool cut = false)
        {
            bool skinned = skin != null && skin.id != "standard" && skin.model == null && tex != "arms";
            string key = tex + (skinned ? "|" + skin.id : "") + (cut ? "|cut" : "");
            if (cache.TryGetValue(key, out var m) && m != null) return m;
            var src = Resources.Load<Material>(cut ? "AronexMaterials/PBRCut" : "AronexMaterials/PBR");
            var col = Resources.Load<Texture2D>("GunTex/" + tex);
            if (src == null || col == null) { Debug.LogError("[Aronex] Missing texture or material for " + tex); return Mats.Lit(Color.grey); }
            m = new Material(src) { name = key, mainTexture = col };
            var mask = Resources.Load<Texture2D>("GunTex/" + tex + "_m");
            if (mask == null)
            {
                if (plainMask == null)
                {
                    plainMask = new Texture2D(1, 1, TextureFormat.RGBA32, false, true) { name = "PlainMask" };
                    plainMask.SetPixel(0, 0, new Color(0.45f, 0.5f, 1f, 1f));
                    plainMask.Apply();
                }
                mask = plainMask;
            }
            m.SetTexture("_MaskTex", mask);
            var nor = Resources.Load<Texture2D>("GunTex/" + tex + "_n");
            if (nor != null) m.SetTexture("_BumpMap", nor);
            if (skinned) PlayerWeapon.SkinOnto(m, skin);
            cache[key] = m;
            return m;
        }
    }
}
