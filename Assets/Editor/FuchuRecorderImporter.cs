using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using System.Collections.Generic;
using System.IO;
using System.Text;

public static class FuchuRecorderImporter
{
    [Serializable] private class Gltf { public GltfMaterial[] materials; }
    [Serializable] private class GltfMaterial { public string name; public Pbr pbrMetallicRoughness; }
    [Serializable] private class Pbr { public float[] baseColorFactor; public float metallicFactor; public float roughnessFactor; }

    private static Dictionary<string, Material> Materials(string path)
    {
        byte[] bytes = File.ReadAllBytes(path + ".glb");
        var gltf = JsonUtility.FromJson<Gltf>(Encoding.UTF8.GetString(bytes, 20, BitConverter.ToInt32(bytes, 12)));
        var result = new Dictionary<string, Material>(StringComparer.Ordinal);
        foreach (var source in gltf.materials)
        {
            string assetPath = path + "_" + source.name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, assetPath);
            }
            float[] c = source.pbrMetallicRoughness.baseColorFactor;
            // glTF factors are linear; Unity stores the color property in sRGB.
            material.SetColor("_BaseColor", new Color(c[0], c[1], c[2], c[3]).gamma);
            material.SetFloat("_Metallic", source.pbrMetallicRoughness.metallicFactor);
            material.SetFloat("_Smoothness", 1f - source.pbrMetallicRoughness.roughnessFactor);
            EditorUtility.SetDirty(material);
            result.Add(source.name, material);
        }
        return result;
    }
    [MenuItem("Fuchu Walk/Characters/Build recorder prefabs")]
    public static void Build()
    {
        BuildMawari();
        foreach (string name in new[] { "Riku", "Ren", "Toru", "Akari", "Mio" })
        {
            string path = "Assets/Resources/RecorderCharacters/" + name;
            if (!System.IO.File.Exists(path + ".glb")) continue;
            AssetDatabase.ImportAsset(path + ".glb", ImportAssetOptions.ForceSynchronousImport);
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(path + ".glb");
            if (source == null) throw new Exception("GLB import failed: " + name);
            var clips = AssetDatabase.LoadAllAssetsAtPath(path + ".glb").OfType<AnimationClip>().ToArray();
            if (clips.Length != 4 || source.GetComponentInChildren<SkinnedMeshRenderer>() == null)
                throw new Exception("Expected rig and four clips: " + name);
            var root = new GameObject(name);
            try
            {
                var model = UnityEngine.Object.Instantiate(source, root.transform);
                var materials = Materials(path);
                foreach (var renderer in model.GetComponentsInChildren<Renderer>())
                    renderer.sharedMaterials = renderer.sharedMaterials.Select(m => materials[m.name]).ToArray();
                var visual = root.AddComponent<FuchuRecorderVisual>();
                visual.clips = new AnimationClip[4];
                string[] states = { "Idle", "Walk", "Run", "Jump" };
                for (int i = 0; i < states.Length; i++)
                {
                    var original = clips.Single(c => c.name == states[i]);
                    string clipPath = path + states[i] + ".anim";
                    var copy = UnityEngine.Object.Instantiate(original);
                    copy.name = states[i]; copy.legacy = true;
                    copy.wrapMode = i == 3 ? WrapMode.ClampForever : WrapMode.Loop;
                    var saved = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath);
                    if (saved == null) { AssetDatabase.CreateAsset(copy, clipPath); saved = copy; }
                    else { EditorUtility.CopySerialized(copy, saved); UnityEngine.Object.DestroyImmediate(copy); }
                    visual.clips[i] = saved;
                }
                // All five files share metre units. One common scale preserves their relative heights.
                model.transform.localScale = Vector3.one * 1.15f;
                var renderers = model.GetComponentsInChildren<Renderer>();
                Bounds bounds = renderers[0].bounds;
                foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
                model.transform.localPosition -= Vector3.up * bounds.min.y;
                PrefabUtility.SaveAsPrefabAsset(root, path + "Visual.prefab");
                Debug.Log($"Recorder imported: {name}, bones={source.GetComponentInChildren<SkinnedMeshRenderer>().bones.Length}, clips={string.Join(",", clips.Select(c => c.name))}, height={bounds.size.y:F2}");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }
        AssetDatabase.SaveAssets();
    }

    private static void BuildMawari()
    {
        const string path = "Assets/Resources/RecorderCharacters/Mawari";
        AssetDatabase.ImportAsset(path + ".glb", ImportAssetOptions.ForceSynchronousImport);
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(path + ".glb");
        if (source == null) throw new Exception("Mawari GLB import failed");
        var root = new GameObject("Mawari");
        try
        {
            var model = UnityEngine.Object.Instantiate(source, root.transform);
            var materials = Materials(path);
            var renderers = model.GetComponentsInChildren<Renderer>();
            foreach (var renderer in renderers)
                renderer.sharedMaterials = renderer.sharedMaterials.Select(m => materials[m.name]).ToArray();
            Bounds bounds = renderers[0].bounds;
            foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
            float scale = 0.36f / Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));
            model.transform.localScale = Vector3.one * scale;
            model.transform.localPosition = -bounds.center * scale;
            var hover = AssetDatabase.LoadAllAssetsAtPath(path + ".glb").OfType<AnimationClip>().Single(c => c.name == "HoverIdle");
            string clipPath = path + "HoverIdle.anim";
            var copy = UnityEngine.Object.Instantiate(hover);
            copy.name = "HoverIdle"; copy.legacy = true; copy.wrapMode = WrapMode.Loop;
            var saved = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath);
            if (saved == null) { AssetDatabase.CreateAsset(copy, clipPath); saved = copy; }
            else { EditorUtility.CopySerialized(copy, saved); UnityEngine.Object.DestroyImmediate(copy); }
            root.AddComponent<FuchuMawariCompanion>().hoverClip = saved;
            PrefabUtility.SaveAsPrefabAsset(root, path + "Visual.prefab");
            Debug.Log("Mawari imported: HoverIdle, companion size 0.36m");
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }
}
