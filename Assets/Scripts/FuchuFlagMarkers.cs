using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

/// <summary>One flag per owner. Only the local owner's material ignores scene depth.</summary>
[DefaultExecutionOrder(150)]
public sealed class FuchuFlagMarkers : MonoBehaviour
{
    private FuchuWalkController player;
    private Camera view;
    private Transform worldRoot;
    private readonly List<Collider> ground = new List<Collider>();
    private readonly GameObject[] flags = new GameObject[5];
    private readonly Material[] materials = new Material[5];
    private Mesh cloth;
    private bool soloActive, previousOnline;
    private Vector3 soloPosition;
    private GUIStyle distanceStyle;
    private LineRenderer beacon;
    private Material beaconMaterial;

    internal void Initialize(FuchuWalkController owner, Camera camera)
    {
        player = owner; view = camera; worldRoot = owner.transform.parent;
        foreach (string surface in new[] { "FuchuLocalDEMTerrain_1000m", "FuchuLocalRoads_1000m", "TemporaryWalkGround" })
        {
            GameObject obj = GameObject.Find(surface);
            if (obj != null && obj.TryGetComponent(out Collider collider)) ground.Add(collider);
        }
        cloth = new Mesh { name = "Flag cloth" };
        cloth.vertices = new[] { new Vector3(0,2.5f,0), new Vector3(1.1f,2.2f,0), new Vector3(0,1.8f,0) };
        cloth.triangles = new[] { 0,1,2 };
        cloth.RecalculateBounds();
    }

    internal void Place(Vector3 localPosition)
    {
        if (player == null || !player.IsPlaying || player.MenuOpen || player.RunFinished) return;
        if (player.IsOnlineExploration) player.Online.Markers?.Request(localPosition);
        else { soloActive = true; soloPosition = localPosition; }
        player.GetComponent<FuchuGameFeedback>()?.Play(FuchuGameFeedback.Cue.Marker);
    }

    internal bool TryGet(int slot, out Vector3 point)
    {
        point = default;
        if (player == null || !player.IsPlaying || player.RunFinished) return false;
        if (player.IsOnlineExploration)
            return player.Online.MatchPlaying && player.Online.Markers != null && player.Online.Markers.TryGet(slot, out point);
        if (slot != 0 || !soloActive) return false;
        point = soloPosition; return true;
    }

    private int LocalSlot => player.IsOnlineExploration ? player.Online.LocalSlot : 0;
    private Vector3 World(Vector3 point) => worldRoot != null ? worldRoot.TransformPoint(point) : point;
    private Vector3 Up => worldRoot != null ? worldRoot.up : Vector3.up;

    private void LateUpdate()
    {
        if (player == null) return;
        if (beacon != null) beacon.enabled = false;
        if (previousOnline != player.IsOnlineExploration) { soloActive = false; previousOnline = player.IsOnlineExploration; }
        Mouse mouse = Mouse.current;
        if (view != null && mouse != null && mouse.rightButton.wasPressedThisFrame &&
            player.IsPlaying && !player.MenuOpen && !player.RunFinished && Cursor.lockState == CursorLockMode.Locked &&
            (!player.IsOnlineExploration || player.Online.MatchPlaying) && TryAimGround(out Vector3 point)) Place(point);
        for (int slot = 0; slot < 5; slot++)
        {
            bool visible = TryGet(slot, out Vector3 position);
            if (!visible) { if (flags[slot] != null) flags[slot].SetActive(false); continue; }
            if (flags[slot] == null) CreateFlag(slot);
            if (flags[slot] == null) continue;
            flags[slot].SetActive(true); flags[slot].transform.localPosition = position;
            if (view != null)
            {
                Vector3 forward = Vector3.ProjectOnPlane(view.transform.forward, Up);
                if (forward.sqrMagnitude > 0.001f) flags[slot].transform.rotation = Quaternion.LookRotation(forward, Up);
            }
            Color color = player.IsOnlineExploration ? FuchuOnlineConnection.DisplayColor(slot) : player.Battle.Players[slot].Color;
            materials[slot].color = color;
            materials[slot].SetFloat("_ZTest", (float)(slot == LocalSlot ? CompareFunction.Always : CompareFunction.LessEqual));
            if (slot == LocalSlot) UpdateBeacon(position, color);
        }
    }

    private void UpdateBeacon(Vector3 position, Color color)
    {
        if (beacon == null)
        {
            Shader shader = Resources.Load<Shader>("FuchuFlagBeacon");
            if (shader == null) return;
            var obj = new GameObject("Own flag light pillar"); obj.transform.SetParent(worldRoot, false);
            beacon = obj.AddComponent<LineRenderer>();
            beacon.useWorldSpace = false; beacon.alignment = LineAlignment.View;
            beacon.positionCount = 2; beacon.shadowCastingMode = ShadowCastingMode.Off;
            beaconMaterial = new Material(shader); beacon.sharedMaterial = beaconMaterial;
        }
        beacon.enabled = true;
        beaconMaterial.color = color;
        beacon.widthMultiplier = Mathf.Max(0.16f, Vector3.Distance(player.transform.position, World(position)) * 0.0012f);
        beacon.SetPosition(0, position); beacon.SetPosition(1, position + Vector3.up * 160f);
    }

    private bool TryAimGround(out Vector3 point)
    {
        point = default;
        Ray ray = view.ViewportPointToRay(new Vector3(0.5f,0.5f,0));
        float distance = float.PositiveInfinity;
        Vector3 target = default;
        foreach (var hit in Physics.RaycastAll(ray, 2000f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            if (hit.collider.transform.IsChildOf(player.transform) || hit.distance >= distance) continue;
            distance = hit.distance; target = hit.point;
        }
        if (float.IsPositiveInfinity(distance)) return false;
        Vector3 local = worldRoot != null ? worldRoot.InverseTransformPoint(target) : target;
        Vector3 center = player.BuildingEffects.PlayableCenter;
        if (new Vector2(local.x-center.x, local.z-center.z).sqrMagnitude > 1000000f) return false;
        Vector3 origin = World(new Vector3(local.x, Mathf.Max(local.y, player.transform.localPosition.y) + 200f, local.z));
        var down = new Ray(origin, -Up);
        float nearest = 1200f;
        bool found = false;
        foreach (var surface in ground)
        {
            if (surface == null || !surface.enabled || !surface.gameObject.activeInHierarchy || !surface.Raycast(down, out var hit, nearest)) continue;
            nearest = hit.distance;
            point = (worldRoot != null ? worldRoot.InverseTransformPoint(hit.point) : hit.point) + Vector3.up * 0.05f;
            found = true;
        }
        return found;
    }

    private void CreateFlag(int slot)
    {
        Shader shader = Resources.Load<Shader>("FuchuFlag");
        if (shader == null) return;
        materials[slot] = new Material(shader);
        flags[slot] = new GameObject("Player flag " + slot);
        flags[slot].transform.SetParent(worldRoot, false);
        var pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        pole.name = "Pole"; pole.transform.SetParent(flags[slot].transform, false);
        pole.transform.localPosition = Vector3.up * 1.25f; pole.transform.localScale = new Vector3(0.05f, 1.25f, 0.05f);
        var collider = pole.GetComponent<Collider>(); collider.enabled = false; Destroy(collider);
        var poleRenderer = pole.GetComponent<MeshRenderer>(); poleRenderer.sharedMaterial = materials[slot]; poleRenderer.shadowCastingMode = ShadowCastingMode.Off;
        var flag = new GameObject("Cloth", typeof(MeshFilter), typeof(MeshRenderer));
        flag.transform.SetParent(flags[slot].transform, false);
        flag.GetComponent<MeshFilter>().sharedMesh = cloth;
        var renderer = flag.GetComponent<MeshRenderer>(); renderer.sharedMaterial = materials[slot]; renderer.shadowCastingMode = ShadowCastingMode.Off;
    }

    internal float DistanceToOwn => TryGet(LocalSlot, out Vector3 point) ? Vector3.Distance(player.transform.position, World(point)) : 0f;

    private void OnGUI()
    {
        if (view == null || player == null || player.MenuOpen || !TryGet(LocalSlot, out Vector3 position)) return;
        Vector3 screen = view.WorldToScreenPoint(World(position) + Up * 2.9f);
        if (screen.z <= 0 || screen.x < 0 || screen.x > Screen.width || screen.y < 0 || screen.y > Screen.height) return;
        distanceStyle ??= new GUIStyle(GUI.skin.box) { fontSize = 18, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        distanceStyle.normal.textColor = Color.white;
        GUI.Box(new Rect(screen.x-65, Screen.height-screen.y-24, 130, 28), $"{DistanceToOwn:N0} m", distanceStyle);
    }

    private void OnDestroy()
    {
        foreach (var flag in flags) if (flag != null) Destroy(flag);
        foreach (var material in materials) if (material != null) Destroy(material);
        if (cloth != null) Destroy(cloth);
        if (beacon != null) Destroy(beacon.gameObject);
        if (beaconMaterial != null) Destroy(beaconMaterial);
    }
}
