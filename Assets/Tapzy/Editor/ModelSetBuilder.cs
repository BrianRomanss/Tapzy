using System.IO;
using System.Linq;
using Tapzy.GameKit;
using UnityEditor;
using UnityEngine;

namespace Tapzy.Editor
{
    /// <summary>
    /// Writes a <see cref="ModelSet"/> for each folder under Assets/Tapzy/Models, so the 3D games can
    /// load the Blender meshes and textures at runtime. Run by Tapzy > Setup Project.
    /// </summary>
    public static class ModelSetBuilder
    {
        const string ModelsDir = "Assets/Tapzy/Models";
        const string OutDir = "Assets/Tapzy/Resources/Models";
        const string LitPath = OutDir + "/ModelLit.mat";

        public static void Run()
        {
            if (!AssetDatabase.IsValidFolder(ModelsDir)) return;
            if (!AssetDatabase.IsValidFolder(OutDir)) AssetDatabase.CreateFolder("Assets/Tapzy/Resources", "Models");
            var lit = LitTemplate();

            foreach (var folder in AssetDatabase.GetSubFolders(ModelsDir))
            {
                var name = Path.GetFileName(folder);
                var path = OutDir + "/" + name + ".asset";
                var set = AssetDatabase.LoadAssetAtPath<ModelSet>(path);
                if (set == null)
                {
                    set = ScriptableObject.CreateInstance<ModelSet>();
                    AssetDatabase.CreateAsset(set, path);
                }
                set.lit = lit;
                set.meshes.Clear();
                set.textures.Clear();

                foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { folder }))
                {
                    var file = AssetDatabase.GUIDToAssetPath(guid);
                    // which imported material sits on each submesh, read from the model's own renderers
                    var slots = new System.Collections.Generic.Dictionary<Mesh, string[]>();
                    var root = AssetDatabase.LoadAssetAtPath<GameObject>(file);
                    if (root != null)
                        foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
                        {
                            var mf = r.GetComponent<MeshFilter>();
                            if (mf != null && mf.sharedMesh != null)
                                slots[mf.sharedMesh] = r.sharedMaterials.Select(m => m != null ? m.name : "").ToArray();
                        }
                    foreach (var mesh in AssetDatabase.LoadAllAssetsAtPath(file).OfType<Mesh>())
                    {
                        slots.TryGetValue(mesh, out var names);
                        set.meshes.Add(new ModelSet.Entry { name = mesh.name, asset = mesh, slots = names });
                        var b = mesh.bounds;
                        Debug.Log("Tapzy models: " + name + "/" + mesh.name + " size " + b.size.ToString("F3") + " centre " + b.center.ToString("F3") +
                                  " submeshes " + mesh.subMeshCount + " [" + string.Join(", ", names ?? new string[0]) + "]");
                    }
                }
                foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { folder }))
                {
                    var file = AssetDatabase.GUIDToAssetPath(guid);
                    set.textures.Add(new ModelSet.Entry
                    {
                        name = Path.GetFileNameWithoutExtension(file),
                        asset = AssetDatabase.LoadAssetAtPath<Texture2D>(file)
                    });
                }
                EditorUtility.SetDirty(set);
            }
            AssetDatabase.SaveAssets();
        }

        static Material LitTemplate()
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(LitPath);
            if (mat != null) return mat;
            mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(mat, LitPath);
            return mat;
        }
    }
}
