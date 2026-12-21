using System.Collections.Generic;
using UnityEngine;

namespace Tapzy.GameKit
{
    /// <summary>
    /// The Blender models of one game (Assets/Tapzy/Models/&lt;Game&gt;), so a 3D game can build its
    /// scene in code. Tapzy > Setup Project writes one per model folder to
    /// Resources/Models/&lt;Game&gt;.asset, listing every mesh in its FBX files and every texture by name,
    /// plus the lit material that models are drawn with.
    /// </summary>
    public sealed class ModelSet : ScriptableObject
    {
        public const string ResourceFolder = "Models/";

        [System.Serializable]
        public struct Entry
        {
            public string name;
            public Object asset;
            /// <summary>Meshes: the Blender material name on each submesh, in order ("Juice_Apple_Skin", ...).</summary>
            public string[] slots;
        }

        public List<Entry> meshes = new List<Entry>();
        public List<Entry> textures = new List<Entry>();

        /// <summary>URP Lit, the template every model material is copied from.</summary>
        public Material lit;

        Dictionary<string, Object> index;

        /// <summary>The set for a model folder ("Carrom", "Pool", "JuiceSlash"), or null if setup has not made it.</summary>
        public static ModelSet Load(string folder) => Resources.Load<ModelSet>(ResourceFolder + folder);

        public Mesh Mesh(string name) => Find(name, meshes) as Mesh;

        /// <summary>The Blender material names on a mesh's submeshes, in order (empty if unknown).</summary>
        public string[] Slots(string mesh)
        {
            foreach (var e in meshes)
                if (e.name == mesh)
                    return e.slots ?? new string[0];
            return new string[0];
        }

        public Texture2D Texture(string name) => Find(name, textures) as Texture2D;

        /// <summary>A new material from the lit template with this texture (or a plain colour if it is null).</summary>
        public Material Material(Texture2D texture, float smoothness = 0.5f, float metallic = 0f, Color? tint = null)
        {
            var m = new Material(lit);
            if (texture != null) m.SetTexture("_BaseMap", texture);
            m.SetColor("_BaseColor", tint ?? Color.white);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", metallic);
            return m;
        }

        /// <summary>
        /// A wide floor under a table (look pass, Dec 2026): dark at the edges with a soft pool of light in
        /// the middle, stretched <paramref name="stretch"/> times along z. Lit like the table, so it takes its shadow.
        /// </summary>
        public GameObject Spotlight(Transform parent, Color inner, Color outer, float size, float y, float stretch = 1f)
        {
            const int px = 128;
            var tex = new Texture2D(px, px, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var colours = new Color[px * px];
            for (var j = 0; j < px; j++)
            for (var i = 0; i < px; i++)
            {
                var d = new Vector2((i - px * 0.5f) / (px * 0.5f), (j - px * 0.5f) / (px * 0.38f)).magnitude;
                colours[j * px + i] = Color.Lerp(inner, outer, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(d)));
            }
            tex.SetPixels(colours);
            tex.Apply();
            var floor = GameObject.CreatePrimitive(PrimitiveType.Quad);
            floor.name = "Spotlight";
            Destroy(floor.GetComponent<Collider>());
            floor.transform.SetParent(parent, false);
            floor.transform.localPosition = new Vector3(0f, y, 0f);
            floor.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            floor.transform.localScale = new Vector3(size, size * stretch, 1f);
            var renderer = floor.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = Material(tex, 0f);
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return floor;
        }

        /// <summary>A game object showing one mesh of the set.</summary>
        public GameObject Spawn(string mesh, Material material, Transform parent, string name = null) =>
            Spawn(mesh, new[] { material }, parent, name);

        /// <summary>A game object showing a mesh with one material per submesh (see <see cref="Slots"/>).</summary>
        public GameObject Spawn(string mesh, Material[] materials, Transform parent, string name = null)
        {
            var go = new GameObject(name ?? mesh);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = Mesh(mesh);
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = materials;
            return go;
        }

        Object Find(string name, List<Entry> list)
        {
            if (index == null)
            {
                index = new Dictionary<string, Object>();
                foreach (var e in meshes) index["m:" + e.name] = e.asset;
                foreach (var e in textures) index["t:" + e.name] = e.asset;
            }
            var key = (list == meshes ? "m:" : "t:") + name;
            if (index.TryGetValue(key, out var asset)) return asset;
            Debug.LogError("ModelSet " + this.name + ": no " + (list == meshes ? "mesh" : "texture") + " named " + name);
            return null;
        }
    }
}
