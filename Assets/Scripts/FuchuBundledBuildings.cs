using System;
using System.IO;
using CesiumForUnity;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
#endif

[ExecuteAlways, DefaultExecutionOrder(-1000)]
[RequireComponent(typeof(Cesium3DTileset))]
public sealed class FuchuBundledBuildings : MonoBehaviour
{
    private const string RelativePath = "FuchuBuildings/tileset.json";

    private void OnEnable()
    {
#if UNITY_EDITOR
        if (!gameObject.scene.IsValid()) return;
        EditorSceneManager.sceneSaving += BeforeSave;
        EditorSceneManager.sceneSaved += AfterSave;
#endif
        BindTileset();
    }

    private void BindTileset()
    {
        var tileset = GetComponent<Cesium3DTileset>();
        string path = Path.Combine(Application.streamingAssetsPath, RelativePath);
        if (!File.Exists(path))
        {
            Debug.LogError($"同梱の建物データが見つかりません: {path}", this);
            if (Application.IsPlaying(gameObject)) tileset.enabled = false;
            return;
        }

        // Cesium treats relative URLs as HTTP requests. Resolve the local file on this machine.
        string url = new Uri(path).AbsoluteUri;
        if (tileset.url != url) tileset.url = url;
    }

#if UNITY_EDITOR
    // Keep machine-specific paths out of serialized scenes.
    private void BeforeSave(Scene scene, string path)
    {
        if (scene == gameObject.scene)
            GetComponent<Cesium3DTileset>().url = "Assets/StreamingAssets/" + RelativePath;
    }

    private void AfterSave(Scene scene)
    {
        if (scene == gameObject.scene) BindTileset();
    }

    private void OnDisable()
    {
        EditorSceneManager.sceneSaving -= BeforeSave;
        EditorSceneManager.sceneSaved -= AfterSave;
    }
#endif
}
