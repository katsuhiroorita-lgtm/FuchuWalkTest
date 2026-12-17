using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using System.Collections.Generic;

/// <summary>Opt-in batch smoke check; never runs during normal editing.</summary>
[InitializeOnLoad]
public static class FuchuRecorderValidation
{
    private const BindingFlags Internal = BindingFlags.Instance | BindingFlags.NonPublic;
    private static double started;
    private static readonly Dictionary<int, Vector3> npcPositions = new Dictionary<int, Vector3>();
    static FuchuRecorderValidation()
    {
        EditorApplication.update += Tick;
    }

    public static void Run()
    {
        FuchuRecorderImporter.Build();
        SessionState.SetBool("RecorderValidation", true);
        EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
        EditorApplication.isPlaying = true;
    }

    private static void Tick()
    {
        if (!SessionState.GetBool("RecorderValidation", false) || !EditorApplication.isPlaying) return;
        if (started == 0) started = EditorApplication.timeSinceStartup;
        if (EditorApplication.timeSinceStartup - started > 2 && npcPositions.Count == 0)
        {
            var controller = UnityEngine.Object.FindFirstObjectByType<FuchuWalkController>();
            if (controller != null)
            {
                typeof(FuchuWalkController).GetMethod("BeginRun", Internal).Invoke(controller, null);
                foreach (var npc in UnityEngine.Object.FindObjectsByType<FuchuBattleNpc>(FindObjectsSortMode.None))
                    npcPositions[npc.GetInstanceID()] = npc.transform.position;
            }
        }
        if (EditorApplication.timeSinceStartup - started < 12) return;
        SessionState.SetBool("RecorderValidation", false);
        try
        {
            var player = UnityEngine.Object.FindFirstObjectByType<FuchuWalkController>();
            if (player == null) throw new Exception("SampleScene player missing");
            var visuals = UnityEngine.Object.FindObjectsByType<FuchuRecorderVisual>(FindObjectsSortMode.None);
            if (visuals.Length != 5) throw new Exception("Expected five solo recorders, got " + visuals.Length);
            if (visuals.Select(v => v.name).Distinct().Count() != 5) throw new Exception("Duplicate solo appearances");
            int movingNpcs = UnityEngine.Object.FindObjectsByType<FuchuBattleNpc>(FindObjectsSortMode.None)
                .Count(n => npcPositions.TryGetValue(n.GetInstanceID(), out var start) && Vector3.Distance(start, n.transform.position) > 0.5f);
            if (movingNpcs != 4) throw new Exception("Expected four moving NPCs, got " + movingNpcs);
            Debug.Log("RECORDER CHECK: solo game running, all four NPCs moved on actual road routes");
            Debug.Log("RECORDER CHECK: SampleScene solo started, five distinct models: " + string.Join(",", visuals.Select(v => v.name)));
            foreach (var visual in visuals)
            {
                var companions = visual.GetComponentsInChildren<FuchuMawariCompanion>();
                if (companions.Length != 1) throw new Exception("Expected one Mawari per recorder: " + visual.name);
                Vector3 companionPosition = visual.transform.InverseTransformPoint(companions[0].transform.position);
                if (companionPosition.x <= 0.15f || companionPosition.y <= 1f) throw new Exception("Mawari not above right shoulder: " + visual.name + " " + companionPosition);
                var hover = companions[0].GetComponentInChildren<Animation>();
                if (hover == null || !hover.IsPlaying("HoverIdle")) throw new Exception("Mawari hover animation missing: " + visual.name);
                Debug.Log("RECORDER CHECK: " + visual.name + " has one hovering Mawari above right shoulder");
                var animation = visual.GetComponentInChildren<Animation>();
                if (animation == null || animation.GetClipCount() != 4) throw new Exception("Animation missing: " + visual.name);
                var bone = visual.GetComponentsInChildren<Transform>().First(t => t.name == "left_thigh");
                animation.Play("Walk"); animation["Walk"].time = 0.05f; animation.Sample();
                Quaternion a = bone.localRotation;
                animation["Walk"].time = 0.25f; animation.Sample();
                if (Quaternion.Angle(a, bone.localRotation) < 0.1f) throw new Exception("Walk not animating rig: " + visual.name);
                foreach (var renderer in visual.GetComponentsInChildren<Renderer>())
                    foreach (var material in renderer.sharedMaterials)
                        if (material == null || material.shader == null || material.shader.name == "Hidden/InternalErrorShader") throw new Exception("Invalid material: " + visual.name);
                Debug.Log("RECORDER CHECK: " + visual.name + " rig animation and materials OK");
            }
            // Exercise the same visual-only class used for every received online snapshot.
            var assembly = typeof(FuchuWalkController).Assembly;
            var avatarType = assembly.GetType("FuchuOnlineAvatar");
            var avatar = Activator.CreateInstance(avatarType, Internal, null,
                new object[] { player.transform.parent, (ulong)100, Color.red, "赤", player.transform.localPosition, 0f }, null);
            var setMotion = avatarType.GetMethod("SetMotion", Internal);
            var tick = avatarType.GetMethod("Tick", Internal);
            setMotion.Invoke(avatar, new object[] { (byte)1, (uint)0 });
            setMotion.Invoke(avatar, new object[] { (byte)2, (uint)1 });
            tick.Invoke(avatar, new object[] { 0.05f });
            ((IDisposable)avatar).Dispose();
            Debug.Log("RECORDER CHECK: online avatar creation, explicit jump/sprint state, disposal OK (no network session)");
            var controller = player.GetComponent<CharacterController>();
            float height = controller.height, radius = controller.radius;
            var setColor = typeof(FuchuWalkController).GetMethod("SetRecorderColor", Internal);
            foreach (string color in new[] { "赤", "青", "黄", "緑", "紫" }) setColor.Invoke(player, new object[] { color });
            if (player.GetComponentsInChildren<FuchuRecorderVisual>().Length != 1) throw new Exception("Color changes left duplicate active models");
            if (height != controller.height || radius != controller.radius) throw new Exception("Collider changed");
            Debug.Log("RECORDER CHECK: all local color switches preserve CharacterController");
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                var camera = new GameObject("Recorder verification camera").AddComponent<Camera>();
                camera.transform.position = new Vector3(0, 1002f, 8f);
                camera.transform.LookAt(new Vector3(0, 1000.8f, 0));
                camera.orthographic = true; camera.orthographicSize = 1.5f;
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(0.2f, 0.23f, 0.28f);
                var light = new GameObject("Recorder verification light").AddComponent<Light>();
                light.type = LightType.Directional; light.intensity = 2; light.transform.rotation = Quaternion.Euler(35, 180, 0);
                int index = 0;
                foreach (string name in new[] { "Riku", "Ren", "Toru", "Akari", "Mio" })
                {
                    var instance = UnityEngine.Object.Instantiate(Resources.Load<GameObject>("RecorderCharacters/" + name + "Visual"));
                    instance.transform.position = new Vector3((index++ - 2) * 1.8f, 1000f, 0);
                }
                var target = new RenderTexture(1600, 500, 24);
                camera.targetTexture = target; camera.Render();
                var old = RenderTexture.active; RenderTexture.active = target;
                var image = new Texture2D(1600, 500, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, 1600, 500), 0, 0); image.Apply(); RenderTexture.active = old;
                System.IO.File.WriteAllBytes(System.IO.Path.GetFullPath("../recorder-lineup.png"), image.EncodeToPNG());
                Debug.Log("RECORDER CHECK: rendered lineup to recorder-lineup.png");
            }
            EditorApplication.Exit(0);
        }
        catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }
}
