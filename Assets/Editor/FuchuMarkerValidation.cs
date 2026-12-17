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
            ValidateMinimap(player, visuals, initial);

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
            var beacon = (LineRenderer)Get(visuals, "beacon");
            Require(beacon != null && beacon.enabled && beacon.GetPosition(0) == latest, "Online beacon did not use only the local owner's marker");
            var materials = (Material[])Get(visuals, "materials");
            Require(materials[0].GetFloat("_ZTest") == 8 && materials[1].GetFloat("_ZTest") == 4, "Marker depth modes incorrect");
            RenderDepth(roots, beacon);
            Call(markers, "Clear", 1);
            Require(!Point(markers, 1, out _), "Disconnected owner flag remained");
            Call(state, "TickMatch", (double)Get(state, "MatchDeadline"));
            Call(connection, "RequestRematch"); Call(markers, "Tick");
            Call(visuals, "LateUpdate");
            Require(!Point(markers, 0, out _), "Rematch retained previous flags");
            Require(!beacon.enabled, "Rematch left beacon visible");
            Debug.Log("MARKER CHECK: snapshot restoration, depth modes, disconnect clear and round reset passed");
            Debug.Log("MARKER CHECK: all checks passed (local host + message codecs; no Relay/cloud session)");
            EditorApplication.Exit(0);
        }
        catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }

    private static void ValidateMinimap(FuchuWalkController player, object flags, Vector3 initial)
    {
        var assembly = typeof(FuchuWalkController).Assembly;
        var type = assembly.GetType("FuchuMinimap");
        object map = Activator.CreateInstance(type, Flags, null, new object[] { player }, null);
        try
        {
            var image = (Texture2D)Call(map, "UpdateImage", player, true);
            Require(image.GetPixel(0,0).a == 0 && image.GetPixel(96,96).a > 0.9f, "Minimap not circular/transparent outside circle");
            Require(image.GetPixels32().Any(c => c.r == 146 && c.g == 164 && c.b == 170), "Minimap roads missing at actual spawn");
            object battle = Property(player, "Battle");
            var participants = (System.Collections.IEnumerable)Property(battle, "Players");
            int slot = 0;
            object localTerritory = null;
            foreach (object participant in participants)
            {
                object territory = Get(participant,"Territory"); if (slot == 0) localTerritory = territory;
                object shape = Property(territory,"Shape");
                float x = initial.x + (slot++ - 2)*16;
                object[] args = { new System.Collections.Generic.List<Vector2> {
                    new Vector2(x-4,initial.z-14),new Vector2(x+4,initial.z-14),new Vector2(x+4,initial.z-6),new Vector2(x-4,initial.z-6)}, null };
                Require((bool)Call(shape,"TryClaimLoop",args),"Minimap fixture claim failed");
            }
            var trail = (System.Collections.Generic.List<Vector2>)Get(localTerritory,"trail");
            trail.Clear(); trail.Add(new Vector2(initial.x+5,initial.z+5)); trail.Add(new Vector2(initial.x+5,initial.z+25));
            image = (Texture2D)Call(map,"UpdateImage",player,true);
            Color stroke = image.GetPixel(106,125);
            Require(stroke.r > 0.95f && stroke.g > 0.95f && stroke.b > 0.95f,"Own open trail missing from minimap");
            var claimColors = new System.Collections.Generic.HashSet<Color32>();
            for (int i = 0; i < 5; i++) claimColors.Add((Color32)image.GetPixel(Mathf.RoundToInt(96+(i-2)*16*1.92f),77));
            Require(claimColors.Count == 5,"Five claim colors missing from minimap");
            System.IO.File.WriteAllBytes(System.IO.Path.GetFullPath("../minimap-preview.png"),image.EncodeToPNG());
            player.transform.localPosition = initial + Vector3.right*10;
            Call(map,"UpdateImage",player,true);
            Require(Vector2.Distance((Vector2)Get(map,"center"),new Vector2(initial.x+10,initial.z))<0.001f,"Minimap did not recenter on movement");
            player.transform.localPosition = initial;
            Call(flags,"Place",initial+Vector3.right*100); Call(flags,"LateUpdate");
            var direction = (Vector2)Call(map,"MarkerDirection",player);
            Require(direction.x>0.99f&&Mathf.Abs(direction.y)<0.01f,"Minimap marker direction incorrect");
            var beacon = (LineRenderer)Get(flags,"beacon");
            Require(beacon != null && beacon.enabled && beacon.GetPosition(0)==initial+Vector3.right*100 && beacon.GetPosition(1).y-beacon.GetPosition(0).y>=100,"Own marker light pillar missing");
            var timer = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 10; i++) Call(map,"UpdateImage",player,true);
            timer.Stop(); double stationary = timer.Elapsed.TotalMilliseconds/10;
            timer.Restart();
            for (int i = 0; i < 10; i++) { player.transform.localPosition=initial+Vector3.right*(i*0.3f); Call(map,"UpdateImage",player,true); }
            timer.Stop();
            Debug.Log($"MINIMAP CHECK: circular 50m map, roads, five claims, own trail, movement recenter, marker arrow, own beacon passed; mean CPU refresh stationary={stationary:F2}ms moving={timer.Elapsed.TotalMilliseconds/10:F2}ms");
        }
        finally { player.transform.localPosition=initial; ((IDisposable)map).Dispose(); }
    }

    private static void RenderDepth(GameObject[] flags, LineRenderer beacon)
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
            int blueLight = pixels.Count(c => c.b > c.r + 12 && c.b > c.g + 12);
            System.IO.File.WriteAllBytes(System.IO.Path.GetFullPath("../" + filename), image.EncodeToPNG());
            UnityEngine.Object.Destroy(image); return new[] { blue, red, blueLight };
        }
        int[] hidden = Render("flags-behind-wall.png");
        beacon.transform.SetParent(null, false); beacon.useWorldSpace = true; beacon.gameObject.layer = 30;
        beacon.SetPosition(0,new Vector3(-2,1000,8)); beacon.SetPosition(1,new Vector3(-2,1010,8));
        int[] lit = Render("beacon-behind-wall.png");
        Require(lit[2] > hidden[2] + 30 && lit[1] == 0,"Own light pillar not visible through wall, or enemy beacon leaked");
        Debug.Log($"BEACON CHECK: own light adds {lit[2]-hidden[2]} visible pixels through wall; enemy light absent");
        beacon.gameObject.layer = 0;
        wall.SetActive(false); int[] visible = Render("flags-visible.png");
        Require(hidden[0] > 10 && hidden[1] == 0 && visible[1] > 10,
            $"Flag occlusion incorrect: hidden blue/red={hidden[0]}/{hidden[1]}, clear={visible[0]}/{visible[1]}");
        Debug.Log($"MARKER CHECK: wall render own blue={hidden[0]}, enemy red={hidden[1]}; without wall enemy red={visible[1]}");
    }
}
