using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

internal sealed partial class FuchuTerritoryBuildings
{
    // One draw per streamed primitive, including all five ownership colours.
    private sealed class CyberPart
    {
        public MeshFilter SourceFilter, Detail;
        public Mesh Surface, Remainder;
        public MeshRenderer Renderer;
        public Color32[] Colors;
        public bool SourceHidden, DetailHidden;
    }

    private readonly Queue<Primitive> pendingCyber = new Queue<Primitive>();
    private Material cyberMaterial;
    private bool cyberActive;
    private static readonly int PlayerXZ = Shader.PropertyToID("_PlayerXZ");

    private void QueueCyber(LoadedModel model)
    {
        foreach (var building in model.Buildings)
            building.InField = effects.OverlapsPlayableArea(Rect.MinMaxRect(
                building.Min.x, building.Min.y, building.Max.x, building.Max.y));
        foreach (var part in model.Primitives) pendingCyber.Enqueue(part);
    }

    internal void UpdateCyber()
    {
        if (!cyberActive)
        {
            if (cyberMaterial == null)
            {
                var shader = Resources.Load<Shader>("FuchuCyberPreview");
                if (shader == null || !shader.isSupported) return;
                cyberMaterial = new Material(shader);
            }
            cyberActive = true;
            foreach (var model in models.Values) QueueCyber(model);
        }
        var pos = effects.transform.localPosition;
        cyberMaterial.SetVector(PlayerXZ, new Vector4(pos.x, pos.z, 0, 0));
        cyberMaterial.SetMatrix("_WorldToField", worldRoot.worldToLocalMatrix);

        // Finish the current primitive before yielding, even if it exceeds the soft budget.
        double until = Time.realtimeSinceStartupAsDouble + .002;
        while (pendingCyber.Count > 0)
        {
            var part = pendingCyber.Dequeue();
            if (part.Source != null && part.Mesh != null) BuildCyber(part);
            if (Time.realtimeSinceStartupAsDouble >= until) break;
        }
        foreach (var model in models.Values)
            foreach (var part in model.Primitives)
                if (part.Cyber != null && part.Source != null && part.Cyber.Renderer.enabled != part.Source.enabled)
                    part.Cyber.Renderer.enabled = part.Source.enabled;
    }

    private void SyncCyberColors(Primitive part)
    {
        var item = part.Cyber;
        int index = 0;
        bool changed = false;
        foreach (var b in part.Faces)
        {
            if (b == null || !b.InField) continue;
            int owner = b.Owner;
            Color32 tint = owner < 0 ? Color.clear :
                online != null ? FuchuOnlineConnection.DisplayColor(owner) : match.Players[owner].Color;
            var old = item.Colors[index];
            if (old.r != tint.r || old.g != tint.g || old.b != tint.b || old.a != tint.a)
            {
                changed = true;
                item.Colors[index] = item.Colors[index+1] = item.Colors[index+2] = tint;
            }
            index += 3;
        }
        if (changed) item.Surface.colors32 = item.Colors;
    }

    private void BuildCyber(Primitive part)
    {
        int count = 0;
        foreach (var b in part.Faces) if (b != null && b.InField) count += 3;
        if (count == 0) return;
        var source = part.Mesh.vertices;
        var vertices = new Vector3[count];
        var triangles = new int[count];
        var bary = new Vector2[count];
        int dst = 0;
        for (int face = 0; face < part.Faces.Length; face++)
        {
            if (part.Faces[face] == null || !part.Faces[face].InField) continue;
            bary[dst+1] = Vector2.right;
            bary[dst+2] = Vector2.up;
            for (int corner = 0; corner < 3; corner++, dst++)
            {
                vertices[dst] = source[part.Indices[face * 3 + corner]];
                triangles[dst] = dst;
            }
        }
        var item = new CyberPart { Colors = new Color32[count] };
        var mesh = new Mesh { name = "Cyber buildings", indexFormat = count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
        mesh.vertices = vertices;
        mesh.uv = bary;
        mesh.colors32 = item.Colors;
        mesh.triangles = triangles;
        item.Surface = mesh;
        item.SourceFilter = part.Source.GetComponent<MeshFilter>();
        item.Detail = part.Source.transform.Find(FuchuStreamedWallSurfaces.OverlayName)?.GetComponent<MeshFilter>();
        // Preserve the original collider, feature IDs and all geometry outside the circle.
        if (count == part.Indices.Length)
        {
            item.SourceHidden = part.Source.forceRenderingOff;
            part.Source.forceRenderingOff = true;
            if (item.Detail != null)
            {
                var detail = item.Detail.GetComponent<MeshRenderer>();
                item.DetailHidden = detail.forceRenderingOff;
                detail.forceRenderingOff = true;
            }
        }
        else
        {
            item.Remainder = Object.Instantiate(part.Mesh);
            int index = 0;
            for (int sub = 0; sub < part.Mesh.subMeshCount; sub++)
            {
                var keep = new List<int>();
                int end = index + (int)part.Mesh.GetIndexCount(sub);
                for (; index < end; index += 3)
                {
                    var b = part.Faces[index/3];
                    if (b != null && b.InField) continue;
                    for (int k = 0; k < 3; k++) keep.Add(part.Indices[index+k]);
                }
                item.Remainder.SetTriangles(keep, sub, false);
            }
            item.SourceFilter.sharedMesh = item.Remainder;
            if (item.Detail != null) item.Detail.sharedMesh = item.Remainder;
        }
        var go = new GameObject("FuchuCyberPreview") { layer = part.Source.gameObject.layer };
        go.transform.SetParent(part.Source.transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        item.Renderer = go.AddComponent<MeshRenderer>();
        item.Renderer.shadowCastingMode = ShadowCastingMode.Off;
        item.Renderer.sharedMaterial = cyberMaterial;
        item.Renderer.enabled = part.Source.enabled;
        part.Cyber = item;
        if (part.OverlayMesh != null) ApplyColor(part);
        else SyncCyberColors(part);
    }

    private static void ReleaseCyber(Primitive part)
    {
        var item = part.Cyber;
        if (item == null) return;
        if (item.Remainder != null)
        {
            if (item.SourceFilter != null) item.SourceFilter.sharedMesh = part.Mesh;
            if (item.Detail != null) item.Detail.sharedMesh = part.Mesh;
            Object.Destroy(item.Remainder);
        }
        else
        {
            if (part.Source != null) part.Source.forceRenderingOff = item.SourceHidden;
            if (item.Detail != null) item.Detail.GetComponent<MeshRenderer>().forceRenderingOff = item.DetailHidden;
        }
        if (item.Renderer != null)
        {
            item.Renderer.enabled = false;
            Object.Destroy(item.Renderer.gameObject);
        }
        Object.Destroy(item.Surface);
        part.Cyber = null;
    }

    internal void ClearCyber()
    {
        cyberActive = false;
        pendingCyber.Clear();
        foreach (var model in models.Values)
            foreach (var part in model.Primitives) ReleaseCyber(part);
    }
}
