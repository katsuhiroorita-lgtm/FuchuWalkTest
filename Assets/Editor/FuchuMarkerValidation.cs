using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Collections;

/// <summary>Opt-in marker ownership, replacement, snapshot and depth-rendering regression.</summary>
[InitializeOnLoad]
public static class FuchuMarkerValidation
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static double started;
    private static object Get(object value, string name) => value.GetType().GetField(name, Flags).GetValue(value);
    private static object Property(object value, string name) => value.GetType().GetProperty(name, Flags).GetValue(value);
    private static object Call(object value, string name, params object[] args) => value.GetType().GetMethod(name, Flags).Invoke(value, args);
    private static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
    static FuchuMarkerValidation() { EditorApplication.update += Tick; }
    public static void Run()
    {
        SessionState.SetBool("FuchuMarkerValidation", true);
        EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity"); EditorApplication.isPlaying = true;
    }
    private static bool Point(object markers, int slot, out Vector3 position)
    {
        object[] args = { slot, Vector3.zero };
        bool found = (bool)Call(markers, "TryGet", args); position = (Vector3)args[1]; return found;
    }
    private static void Tick()
    {
        if (!SessionState.GetBool("FuchuMarkerValidation", false) || !EditorApplication.isPlaying) return;
        if (started == 0) started = EditorApplication.timeSinceStartup;
        if (EditorApplication.timeSinceStartup - started < 4) return;
        SessionState.SetBool("FuchuMarkerValidation", false);
        try
        {
            var player = UnityEngine.Object.FindFirstObjectByType<FuchuWalkController>();
            Call(player, "BeginRun");
            object visuals = Property(player, "FlagMarkers");
            Vector3 initial = player.transform.localPosition;
            Call(visuals, "Place", initial + Vector3.right * 10);
            Call(visuals, "Place", initial + Vector3.right * 20);
            Call(visuals, "LateUpdate");
            Require(Point(visuals, 0, out var solo) && Vector3.Distance(solo, initial + Vector3.right * 20) < 0.001f, "Solo marker replacement failed");
            var roots = (GameObject[])Get(visuals, "flags");
            Require(roots.Count(g => g != null && g.activeSelf) == 1, "Duplicate solo flags");
            float before = (float)Property(visuals, "DistanceToOwn");
            player.transform.localPosition += Vector3.right * 5;
            float after = (float)Property(visuals, "DistanceToOwn");
            Require(before > after + 4.9f, "Marker distance not live");
            player.transform.localPosition = initial;
            Debug.Log("MARKER CHECK: solo replacement leaves one flag; distance updates with player movement");

            var connection = player.GetComponent<FuchuOnlineConnection>();
            Call(connection, "CreateNetworkManager", new object[] { null });
            var network = (NetworkManager)Get(connection, "network");
            network.GetComponent<UnityTransport>().SetConnectionData("127.0.0.1", 30780, "127.0.0.1");
            Require(network.StartHost(), "Marker test host failed");
            typeof(FuchuOnlineConnection).GetProperty("Exploring", Flags).SetValue(connection, true);
            Call(player, "EnterOnlineExploration");
            object sync = Get(connection, "territorySync"); Call(sync, "StartView");
            object simulation = Get(connection, "simulation");
            object palette = typeof(FuchuOnlineConnection).GetField("Colors", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            var matchType = typeof(FuchuWalkController).Assembly.GetType("FuchuOnlineMatch");
            object match = Activator.CreateInstance(matchType, Flags, null, new[] { simulation, network, sync, palette }, null);
            typeof(FuchuOnlineConnection).GetField("match", Flags).SetValue(connection, match);
            Call(connection, "RequestMatchStart");
            object state = Property(sync, "State");
            double round = (double)Get(state, "MatchStartAt");
            Call(state, "TickMatch", round); Call(player, "ContinueRun");
            object markers = Property(connection, "Markers");
            Call(markers, "Request", initial + Vector3.right * 12);
            Call(markers, "Request", initial + Vector3.right * 24);
            Require(Point(markers, 0, out var latest) && latest == initial + Vector3.right * 24, "Rapid host replacement failed");
            Call(state, "Bind", 1, (ulong)7, false);
            using (var writer = new FastBufferWriter(20, Allocator.Temp))
            {
                writer.WriteValueSafe(round); writer.WriteValueSafe(initial + Vector3.left * 20);
                using (var reader = new FastBufferReader(writer, Allocator.Temp)) Call(markers, "ReceiveRequest", (ulong)7, reader);
            }
            Require(Point(markers, 1, out var enemy) && enemy == initial + Vector3.left * 20, "Remote request ownership failed");
            Call(markers, "Apply", (ulong)99, initial, round);
            Call(markers, "Apply", network.LocalClientId, initial, round - 1);
            Call(markers, "Apply", network.LocalClientId, new Vector3(float.NaN, 0, 0), round);
            Require(Point(markers, 0, out latest) && latest == initial + Vector3.right * 24, "Invalid request changed marker");
            Debug.Log("MARKER CHECK: online per-peer ownership and latest replacement; invalid peer/round/NaN rejected");

            var receiverObject = new GameObject("Marker snapshot receiver");
            var receiver = receiverObject.AddComponent<NetworkManager>();
            receiver.NetworkConfig = new NetworkConfig();
            object clientMarkers = Activator.CreateInstance(markers.GetType(), Flags, null,
                new[] { receiver, connection, Get(simulation, "Center") }, null);
            using (var writer = new FastBufferWriter(73, Allocator.Temp))
            {
                writer.WriteValueSafe(round); writer.WriteValueSafe((uint)100); writer.WriteValueSafe((byte)3);
                for (int i = 0; i < 5; i++) writer.WriteValueSafe(i == 0 ? latest : i == 1 ? enemy : Vector3.zero);
                using (var reader = new FastBufferReader(writer, Allocator.Temp)) Call(clientMarkers, "ReceiveState", NetworkManager.ServerClientId, reader);
            }
            Require(Point(clientMarkers, 1, out var copied) && copied == enemy, "Late-join snapshot did not reproduce enemy flag");
            UnityEngine.Object.Destroy(receiverObject);
            Call(visuals, "LateUpdate");
            var materials = (Material[])Get(visuals, "materials");
            Require(materials[0].GetFloat("_ZTest") == 8 && materials[1].GetFloat("_ZTest") == 4, "Marker depth modes incorrect");
            RenderDepth(roots);
            Call(markers, "Clear", 1);
            Require(!Point(markers, 1, out _), "Disconnected owner flag remained");
            Call(state, "TickMatch", (double)Get(state, "MatchDeadline"));
            Call(connection, "RequestRematch"); Call(markers, "Tick");
            Require(!Point(markers, 0, out _), "Rematch retained previous flags");
            Debug.Log("MARKER CHECK: snapshot restoration, depth modes, disconnect clear and round reset passed");
            Debug.Log("MARKER CHECK: all checks passed (local host + message codecs; no Relay/cloud session)");
            EditorApplication.Exit(0);
        }
        catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }

    private static void RenderDepth(GameObject[] flags)
    {
        Require(SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null, "Graphics required for marker depth regression");
        var camera = new GameObject("Flag regression camera").AddComponent<Camera>();
        camera.transform.position = new Vector3(0,1002,0); camera.transform.rotation = Quaternion.identity;
        camera.orthographic = true; camera.orthographicSize = 3; camera.nearClipPlane = 0.1f; camera.farClipPlane = 30;
        camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.black; camera.cullingMask = 1 << 30;
        for (int i = 0; i < 2; i++)
        {
            flags[i].transform.SetPositionAndRotation(new Vector3(i == 0 ? -2 : 2,1000,8), Quaternion.identity);
            foreach (var child in flags[i].GetComponentsInChildren<Transform>()) child.gameObject.layer = 30;
        }
        var wall = GameObject.CreatePrimitive(PrimitiveType.Cube); wall.layer = 30;
        wall.transform.position = new Vector3(0,1002,4); wall.transform.localScale = new Vector3(12,10,1);
        wall.GetComponent<MeshRenderer>().sharedMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { color = Color.gray };
        var target = new RenderTexture(600,300,24); camera.targetTexture = target;
        int[] Render(string filename)
        {
            camera.Render(); var previous = RenderTexture.active; RenderTexture.active = target;
            var image = new Texture2D(600,300,TextureFormat.RGB24,false);
            image.ReadPixels(new Rect(0,0,600,300),0,0); image.Apply(); RenderTexture.active = previous;
            var pixels = image.GetPixels32();
            int blue = pixels.Count(c => c.b > 150 && c.b > c.r * 2), red = pixels.Count(c => c.r > 150 && c.r > c.b * 2);
            System.IO.File.WriteAllBytes(System.IO.Path.GetFullPath("../" + filename), image.EncodeToPNG());
            UnityEngine.Object.Destroy(image); return new[] { blue, red };
        }
        int[] hidden = Render("flags-behind-wall.png");
        wall.SetActive(false); int[] visible = Render("flags-visible.png");
        Require(hidden[0] > 10 && hidden[1] == 0 && visible[1] > 10,
            $"Flag occlusion incorrect: hidden blue/red={hidden[0]}/{hidden[1]}, clear={visible[0]}/{visible[1]}");
        Debug.Log($"MARKER CHECK: wall render own blue={hidden[0]}, enemy red={hidden[1]}; without wall enemy red={visible[1]}");
    }
}
