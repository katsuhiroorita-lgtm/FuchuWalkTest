using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>North-up, 50 metre local map. Static roads are indexed once; claims cache by version.</summary>
internal sealed class FuchuMinimap : IDisposable
{
    internal const float Radius = 50f;
    private const int Size = 192;
    private readonly Texture2D texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
    private readonly Texture2D arrow = new Texture2D(32, 32, TextureFormat.RGBA32, false);
    private readonly Color32[] pixels = new Color32[Size * Size];
    private readonly Color32[] basePixels = new Color32[Size * Size];
    private readonly Dictionary<Vector2Int, List<int>> roadCells = new Dictionary<Vector2Int, List<int>>();
    private readonly HashSet<int> visibleRoads = new HashSet<int>();
    private Vector2[] roadVertices = Array.Empty<Vector2>();
    private int[] roadIndices = Array.Empty<int>();
    private readonly FuchuTerritoryShape[] cachedShapes = new FuchuTerritoryShape[5];
    private readonly int[] versions = { -1,-1,-1,-1,-1 };
    private readonly List<Vector2[]>[] triangles = new List<Vector2[]>[5];
    private Vector2 center;
    private Vector2 roadCenter;
    private bool haveRoadImage;
    private Vector2 playableCenter;
    private float nextUpdate;
    private GUIStyle caption;

    internal FuchuMinimap(FuchuWalkController player)
    {
        texture.name = "50m circular minimap"; texture.wrapMode = TextureWrapMode.Clamp;
        arrow.name = "Minimap heading arrow";
        var arrowPixels = new Color32[32 * 32];
        for (int y = 0; y < 32; y++) for (int x = 0; x < 32; x++)
            if (y >= 4 && y <= 29 && Mathf.Abs(x-15.5f) <= (29-y)*0.48f && (y >= 10 || Mathf.Abs(x-15.5f) >= (10-y)*0.7f))
                arrowPixels[y*32+x] = Color.white;
        arrow.SetPixels32(arrowPixels); arrow.Apply(false);
        var origin = player.BuildingEffects.PlayableCenter; playableCenter = new Vector2(origin.x, origin.z);
        Transform root = player.transform.parent, road = root != null ? root.Find("FuchuLocalRoads_1000m") : null;
        if (road == null || !road.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null || !filter.sharedMesh.isReadable) return;
        var mesh = filter.sharedMesh; var vertices = mesh.vertices;
        roadVertices = new Vector2[vertices.Length]; roadIndices = mesh.triangles;
        Matrix4x4 matrix = root.worldToLocalMatrix * road.localToWorldMatrix;
        for (int i = 0; i < vertices.Length; i++) { Vector3 p = matrix.MultiplyPoint3x4(vertices[i]); roadVertices[i] = new Vector2(p.x,p.z); }
        for (int i = 0; i < roadIndices.Length; i += 3)
        {
            Vector2 a = roadVertices[roadIndices[i]], b = roadVertices[roadIndices[i+1]], c = roadVertices[roadIndices[i+2]];
            Vector2 min = Vector2.Min(a,Vector2.Min(b,c)), max = Vector2.Max(a,Vector2.Max(b,c));
            for (int y = Mathf.FloorToInt(min.y/Radius); y <= Mathf.FloorToInt(max.y/Radius); y++)
                for (int x = Mathf.FloorToInt(min.x/Radius); x <= Mathf.FloorToInt(max.x/Radius); x++)
                {
                    var cell = new Vector2Int(x,y);
                    if (!roadCells.TryGetValue(cell, out var list)) roadCells[cell] = list = new List<int>();
                    list.Add(i);
                }
        }
    }

    internal Texture2D UpdateImage(FuchuWalkController player, bool force = false)
    {
        if (!force && Time.unscaledTime < nextUpdate) return texture;
        nextUpdate = Time.unscaledTime + 0.1f;
        Vector3 position = player.transform.localPosition; center = new Vector2(position.x,position.z);
        if (!haveRoadImage || (center-roadCenter).sqrMagnitude > 0.0001f)
        {
            for (int y = 0; y < Size; y++) for (int x = 0; x < Size; x++)
            {
                Vector2 delta = new Vector2(x+0.5f-Size/2f,y+0.5f-Size/2f);
                float radius = delta.magnitude;
                pixels[y*Size+x] = radius > Size/2f ? new Color32(0,0,0,0) : radius > Size/2f-2 ? new Color32(204,222,230,255) :
                    (center + delta*(2*Radius/Size)-playableCenter).sqrMagnitude > 1000000 ? new Color32(10,16,22,255) : new Color32(28,42,48,255);
            }
            visibleRoads.Clear();
            for (int y = Mathf.FloorToInt((center.y-Radius)/Radius); y <= Mathf.FloorToInt((center.y+Radius)/Radius); y++)
                for (int x = Mathf.FloorToInt((center.x-Radius)/Radius); x <= Mathf.FloorToInt((center.x+Radius)/Radius); x++)
                    if (roadCells.TryGetValue(new Vector2Int(x,y), out var list)) foreach (int i in list) visibleRoads.Add(i);
            foreach (int i in visibleRoads) Paint(roadVertices[roadIndices[i]],roadVertices[roadIndices[i+1]],roadVertices[roadIndices[i+2]],new Color32(146,164,170,255),false);
            Array.Copy(pixels, basePixels, pixels.Length);
            roadCenter = center; haveRoadImage = true;
        }
        else Array.Copy(basePixels, pixels, pixels.Length);
        var state = player.IsOnlineExploration ? player.Online.DisplayState : null;
        for (int slot = 0; slot < 5; slot++)
        {
            FuchuTerritoryShape shape = state != null ? state.Players[slot].Shape : !player.IsOnlineExploration && player.Battle != null ? player.Battle.Players[slot].Territory.Shape : null;
            if (shape == null) continue;
            if (cachedShapes[slot] != shape || versions[slot] != shape.Version)
            {
                cachedShapes[slot] = shape; versions[slot] = shape.Version;
                var cache = triangles[slot] ??= new List<Vector2[]>(); cache.Clear();
                foreach (var triangle in shape.Triangles()) cache.Add(new[] { FuchuTerritoryShape.ToVector(triangle[0]), FuchuTerritoryShape.ToVector(triangle[1]), FuchuTerritoryShape.ToVector(triangle[2]) });
            }
            Color color = state != null ? FuchuOnlineConnection.DisplayColor(slot) : player.Battle.Players[slot].Color;
            foreach (var triangle in triangles[slot]) Paint(triangle[0],triangle[1],triangle[2],color,true);
        }
        IReadOnlyList<Vector2> trail = null;
        if (state != null && player.Online.LocalSlot >= 0) trail = state.Players[player.Online.LocalSlot].Trail;
        else if (!player.IsOnlineExploration && player.Battle != null) trail = player.Battle.Players[0].Territory.OpenTrail;
        if (trail != null)
        {
            for (int i = 1; i < trail.Count; i++) Line(Project(trail[i-1]),Project(trail[i]));
            if (trail.Count > 0) Line(Project(trail[trail.Count-1]),new Vector2(Size/2f,Size/2f));
        }
        texture.SetPixels32(pixels); texture.Apply(false); return texture;
    }

    private Vector2 Project(Vector2 p) => (p-center)*(Size/(2*Radius)) + Vector2.one*(Size/2f);
    private static float Cross(Vector2 a, Vector2 b) => a.x*b.y-a.y*b.x;
    private void Paint(Vector2 a, Vector2 b, Vector2 c, Color32 color, bool blend)
    {
        a=Project(a); b=Project(b); c=Project(c);
        float area=Cross(b-a,c-a); if (Mathf.Abs(area)<0.0001f) return; float winding=area>0?1:-1;
        int minX=Mathf.Max(0,Mathf.FloorToInt(Mathf.Min(a.x,Mathf.Min(b.x,c.x)))), maxX=Mathf.Min(Size-1,Mathf.CeilToInt(Mathf.Max(a.x,Mathf.Max(b.x,c.x))));
        int minY=Mathf.Max(0,Mathf.FloorToInt(Mathf.Min(a.y,Mathf.Min(b.y,c.y)))), maxY=Mathf.Min(Size-1,Mathf.CeilToInt(Mathf.Max(a.y,Mathf.Max(b.y,c.y))));
        for(int y=minY;y<=maxY;y++) for(int x=minX;x<=maxX;x++)
        {
            if (!Inside(x,y)) continue; var p=new Vector2(x+0.5f,y+0.5f);
            if (winding*Cross(b-a,p-a)<0||winding*Cross(c-b,p-b)<0||winding*Cross(a-c,p-c)<0) continue;
            int index=y*Size+x; pixels[index]=blend?Color32.Lerp(pixels[index],color,0.72f):color;
        }
    }
    private static bool Inside(int x,int y) => x>=0&&y>=0&&x<Size&&y<Size&&new Vector2(x+0.5f-Size/2f,y+0.5f-Size/2f).sqrMagnitude < (Size/2f-2)*(Size/2f-2);
    private void Line(Vector2 a,Vector2 b)
    {
        Vector2 delta=b-a; float lo=0,hi=1;
        if(!Clip(-delta.x,a.x)||!Clip(delta.x,Size-1-a.x)||!Clip(-delta.y,a.y)||!Clip(delta.y,Size-1-a.y))return;
        b=a+delta*hi; a+=delta*lo;
        int steps=Mathf.Max(1,Mathf.CeilToInt(Mathf.Max(Mathf.Abs(b.x-a.x),Mathf.Abs(b.y-a.y))));
        for(int i=0;i<=steps;i++)
        {
            Vector2 p=Vector2.Lerp(a,b,(float)i/steps);int x=Mathf.RoundToInt(p.x),y=Mathf.RoundToInt(p.y);
            for(int dy=-1;dy<=1;dy++) for(int dx=-1;dx<=1;dx++) if(Inside(x+dx,y+dy))pixels[(y+dy)*Size+x+dx]=Color.white;
        }
        bool Clip(float p,float q)
        {
            if(Mathf.Abs(p)<0.000001f)return q>=0;
            float t=q/p;if(p<0){if(t>hi)return false;lo=Mathf.Max(lo,t);}else{if(t<lo)return false;hi=Mathf.Min(hi,t);}return true;
        }
    }

    internal Vector2 MarkerDirection(FuchuWalkController player)
    {
        int slot=player.IsOnlineExploration?player.Online.LocalSlot:0;
        if(player.FlagMarkers==null||!player.FlagMarkers.TryGet(slot,out Vector3 point))return Vector2.zero;
        Vector3 delta=point-player.transform.localPosition;return new Vector2(delta.x,delta.z).normalized;
    }
    internal void Draw(FuchuWalkController player, FuchuLandmarks landmarks)
    {
        if(Event.current.type!=EventType.Repaint)return;
        float size=Mathf.Clamp(Screen.height*0.24f,120,220);var frame=new Rect(16,16,size,size);
        GUI.DrawTexture(frame,UpdateImage(player));
        caption??=new GUIStyle(GUI.skin.label){fontSize=13,alignment=TextAnchor.MiddleCenter};
        Vector2 direction=MarkerDirection(player);
        landmarks.Begin();
        landmarks.Reserve(frame.center, 20);
        if(direction.sqrMagnitude>0)
            landmarks.Reserve(frame.center+new Vector2(direction.x,-direction.y)*(size*0.42f),24);
        landmarks.Draw(frame,center,Radius,true);
        DrawArrow(frame.center,player.transform.localEulerAngles.y,Color.white,18);
        if(direction.sqrMagnitude>0)
            DrawArrow(frame.center+new Vector2(direction.x,-direction.y)*(size*0.42f),Mathf.Atan2(direction.x,direction.y)*Mathf.Rad2Deg,new Color(1,0.85f,0.16f),24);
        GUI.Label(new Rect(frame.x,frame.yMax+2,frame.width,20),"北↑　半径50m",caption);
    }
    private void DrawArrow(Vector2 point,float angle,Color color,float size)
    {
        Matrix4x4 previous=GUI.matrix;Color tint=GUI.color;
        GUIUtility.RotateAroundPivot(angle,point);GUI.color=color;
        GUI.DrawTexture(new Rect(point.x-size/2,point.y-size/2,size,size),arrow);
        GUI.matrix=previous;GUI.color=tint;
    }
    public void Dispose(){UnityEngine.Object.Destroy(texture);UnityEngine.Object.Destroy(arrow);}
}
