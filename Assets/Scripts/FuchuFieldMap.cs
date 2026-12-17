using System;
using UnityEngine;

/// <summary>Top-down projection of the playable road mesh and confirmed claims.</summary>
internal sealed class FuchuFieldMap : IDisposable
{
    private const int Size = 512;
    private const float Radius = 1000f;
    private static readonly Color32 Ground = new Color32(24, 38, 45, 255);
    private static readonly Color32 Road = new Color32(155, 174, 178, 255);
    private readonly Color32[] roads = new Color32[Size * Size];
    private readonly Color32[] pixels = new Color32[Size * Size];
    private readonly Texture2D texture;
    private readonly Vector2 center;
    private bool online;
    private int revision = -1;
    private FuchuOnlineTerritoryState onlineState;

    internal FuchuFieldMap(FuchuWalkController player)
    {
        var playableCenter = player.BuildingEffects.PlayableCenter;
        center = new Vector2(playableCenter.x, playableCenter.z);
        texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false)
        {
            name = "Playable field map",
            wrapMode = TextureWrapMode.Clamp
        };
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
                if (new Vector2(x + 0.5f - Size * 0.5f, y + 0.5f - Size * 0.5f).sqrMagnitude <= Size * Size * 0.25f)
                    roads[y * Size + x] = Ground;

        Transform root = player.transform.parent;
        Transform road = root != null ? root.Find("FuchuLocalRoads_1000m") : null;
        if (road == null || !road.TryGetComponent(out MeshFilter filter) ||
            filter.sharedMesh == null || !filter.sharedMesh.isReadable) return;
        Mesh mesh = filter.sharedMesh;
        var vertices = mesh.vertices;
        var projected = new Vector2[vertices.Length];
        Matrix4x4 toField = root.worldToLocalMatrix * road.localToWorldMatrix;
        for (int i = 0; i < vertices.Length; i++)
        {
            Vector3 point = toField.MultiplyPoint3x4(vertices[i]);
            projected[i] = Project(new Vector2(point.x, point.z));
        }
        int[] indices = mesh.triangles;
        for (int i = 0; i < indices.Length; i += 3)
            Paint(roads, projected[indices[i]], projected[indices[i + 1]], projected[indices[i + 2]], Road, false);
    }

    internal Texture2D UpdateImage(FuchuWalkController player)
    {
        bool isOnline = player.IsOnlineExploration;
        var state = isOnline ? player.Online.DisplayState : null;
        int version = isOnline ? state?.Revision ?? -1 : player.Battle.Version;
        if (online == isOnline && revision == version && onlineState == state) return texture;
        online = isOnline;
        onlineState = state;
        revision = version;
        Array.Copy(roads, pixels, roads.Length);
        if (state != null)
        {
            for (int slot = 0; slot < state.Players.Length; slot++)
                PaintClaim(state.Players[slot].Shape, FuchuOnlineConnection.DisplayColor(slot));
        }
        else if (!isOnline)
        {
            foreach (var participant in player.Battle.Players)
                PaintClaim(participant.Territory.Shape, participant.Color);
        }
        texture.SetPixels32(pixels);
        texture.Apply(false);
        return texture;
    }

    internal Vector2 Marker(Vector3 localPosition)
    {
        Vector2 point = Project(new Vector2(localPosition.x, localPosition.z)) / Size;
        return new Vector2(point.x, 1f - point.y);
    }

    private Vector2 Project(Vector2 point) =>
        ((point - center) / (2f * Radius) + new Vector2(0.5f, 0.5f)) * Size;

    private void PaintClaim(FuchuTerritoryShape shape, Color32 color)
    {
        foreach (var triangle in shape.Triangles())
            Paint(pixels, Project(FuchuTerritoryShape.ToVector(triangle[0])),
                Project(FuchuTerritoryShape.ToVector(triangle[1])),
                Project(FuchuTerritoryShape.ToVector(triangle[2])), color, true);
    }

    private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

    private void Paint(Color32[] destination, Vector2 a, Vector2 b, Vector2 c, Color32 color, bool claim)
    {
        float signedArea = Cross(b - a, c - a);
        if (Mathf.Abs(signedArea) < 0.00001f) return;
        float winding = signedArea > 0 ? 1f : -1f;
        int minX = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x))));
        int maxX = Mathf.Min(Size - 1, Mathf.CeilToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x))));
        int minY = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, Mathf.Min(b.y, c.y))));
        int maxY = Mathf.Min(Size - 1, Mathf.CeilToInt(Mathf.Max(a.y, Mathf.Max(b.y, c.y))));
        for (int y = minY; y <= maxY; y++)
            for (int x = minX; x <= maxX; x++)
            {
                int index = y * Size + x;
                if (roads[index].a == 0) continue;
                var sample = new Vector2(x + 0.5f, y + 0.5f);
                if (winding * Cross(b - a, sample - a) < 0 ||
                    winding * Cross(c - b, sample - b) < 0 ||
                    winding * Cross(a - c, sample - c) < 0) continue;
                destination[index] = claim ? Color32.Lerp(roads[index], color, 0.72f) : color;
            }
    }

    public void Dispose() => UnityEngine.Object.Destroy(texture);
}
