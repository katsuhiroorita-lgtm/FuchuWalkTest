using System;
using System.Collections.Generic;
using System.Reflection;
using Clipper2Lib;
using UnityEditor;
using UnityEngine;

/// <summary>Deterministic geometry regressions; opt-in, independent of scene and input sampling.</summary>
public static class FuchuTerritoryRegression
{
    private static readonly Type ShapeType = typeof(FuchuWalkingTerritory).Assembly.GetType("FuchuTerritoryShape");
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static object Call(object shape, string name, params object[] args) => ShapeType.GetMethod(name, Flags).Invoke(shape, args);
    private static double Area(object shape) => (double)ShapeType.GetProperty("ClaimedSquareMeters").GetValue(shape);
    private static List<Vector2> Rectangle(float x, float y, float width, float height) => new List<Vector2>
    { new Vector2(x,y), new Vector2(x+width,y), new Vector2(x+width,y+height), new Vector2(x,y+height) };

    private static bool Walk(object shape, List<Vector2> trail, Vector2 point, float tolerance = 0.35f)
    {
        object[] args = { trail, point, tolerance, null, Vector2.zero };
        bool claimed = false;
        for (int count = 0; count < 16 && (bool)Call(shape, "TryClaimWalkStep", args); count++)
        {
            claimed = true;
            Vector2 closure = (Vector2)args[4];
            Call(shape, "RetainTrailAfterClaim", trail, closure);
            Call(shape, "TrackAfterClaim", trail, point, tolerance);
            if ((closure - point).sqrMagnitude < 0.000001f) return true;
            args = new object[] { trail, point, tolerance, null, Vector2.zero };
        }
        trail.Add(point);
        return claimed;
    }

    private static List<Vector2> LargeLoopWithSmallBranch() => new List<Vector2>
    {
        new Vector2(0,0),new Vector2(500,0),new Vector2(500,500),new Vector2(0,500),
        new Vector2(0,1),new Vector2(0.2f,1),new Vector2(0.2f,0.5f),new Vector2(-0.1f,0.5f)
    };

    [MenuItem("Fuchu Walk/Validate territory geometry")]
    public static void Run()
    {
        int failures = 0;
        foreach (float offset in new[] { 0f, 596f })
        foreach (float tolerance in new[] { 0.35f, 0.6f })
        foreach (float step in new[] { 0.3f, 0.9f })
        foreach (float width in new[] { 0.12f, 0.3f, 0.45f, 0.8f })
        {
            object shape = Activator.CreateInstance(ShapeType, true);
            object[] claim = { Rectangle(offset-10, offset-10, 20, 20), null };
            Call(shape, "TryClaimLoop", claim);
            // A narrow unowned pocket surrounded by the player's existing territory.
            long origin = (long)(offset * 1000), right = origin + (long)Math.Round(width * 1000);
            var hole = new Path64 { new Point64(origin,origin), new Point64(right,origin),
                new Point64(right,origin+1500), new Point64(origin,origin+1500) };
            Call(shape, "Remove", new Paths64 { hole });
            double before = Area(shape);
            var trail = new List<Vector2>();
            for (float x = -0.6f; x < width + step + 0.6f; x += step) Walk(shape, trail, new Vector2(offset+x, offset+0.75f), tolerance);
            bool passed = Area(shape) > before + 0.001;
            if (!passed) failures++;
            Debug.Log($"TERRITORY REGRESSION: pocket width={width}, step={step}, snap={tolerance}, offset={offset}, added={Area(shape)-before:F6}, pass={passed}");
        }
        object filled = Activator.CreateInstance(ShapeType, true);
        Call(filled, "TryClaimLoop", new object[] { Rectangle(-10, -10, 20, 20), null });
        double filledBefore = Area(filled);
        var insideTrail = new List<Vector2>();
        foreach (var point in Rectangle(-1, -1, 2, 2)) Walk(filled, insideTrail, point);
        Walk(filled, insideTrail, new Vector2(-1, -1));
        if (Math.Abs(Area(filled) - filledBefore) > 0.000001) throw new Exception("Walking inside owned ground changed area");
        object open = Activator.CreateInstance(ShapeType, true);
        var openTrail = new List<Vector2>();
        for (int i = 0; i < 20; i++) Walk(open, openTrail, new Vector2(i * 0.3f, 0));
        if (Area(open) != 0) throw new Exception("Open straight trail claimed ground");
        object small = Activator.CreateInstance(ShapeType, true);
        var smallTrail = new List<Vector2>();
        foreach (var point in Rectangle(0, 0, 0.4f, 0.8f)) Walk(small, smallTrail, point);
        Walk(small, smallTrail, Vector2.zero);
        if (Area(small) <= 0) throw new Exception("Small self-closing trail was lost");
        Debug.Log("TERRITORY REGRESSION: owned ground unchanged, open line unclaimed, small self-loop claimed");
        foreach (float tolerance in new[] { 0.35f, 0.6f })
        {
            object outer = Activator.CreateInstance(ShapeType, true);
            var branch = LargeLoopWithSmallBranch();
            for (int i = 4; i < branch.Count; i++) branch[i] += Vector2.up * 4.5f;
            Walk(outer, branch, new Vector2(-0.05f,4.6f), tolerance);
            if (Area(outer) <= 0 || !branch.Contains(new Vector2(500,500)))
                throw new Exception("Small claim erased the outer trail");
            Walk(outer, branch, Vector2.zero, tolerance);
            if (Area(outer) < 249999) throw new Exception("Outer loop could not close after the small claim");
            object sameStep = Activator.CreateInstance(ShapeType, true);
            Walk(sameStep, LargeLoopWithSmallBranch(), Vector2.zero, tolerance);
            if (Area(sameStep) < 249999) throw new Exception("Second closure in one movement was lost");
            Debug.Log($"TERRITORY REGRESSION: small branch retained outer trail; outer area={Area(outer):F3}m2; same-step area={Area(sameStep):F3}m2; snap={tolerance}");
        }
        object boundary = Activator.CreateInstance(ShapeType, true);
        Call(boundary, "TryClaimLoop", new object[] { Rectangle(0,0,10,10), null });
        var earlier = new List<Vector2>();
        foreach (var point in new[] { new Vector2(-50,0),new Vector2(-50,50),new Vector2(5,50),
            new Vector2(5,5),new Vector2(12,5),new Vector2(12,6),new Vector2(9,6) }) Walk(boundary,earlier,point);
        if (Area(boundary) <= 100 || !earlier.Contains(new Vector2(-50,50)))
            throw new Exception("Boundary claim erased an older outside trail");
        Debug.Log("TERRITORY REGRESSION: boundary claim preserves earlier unclaimed route");
        ValidateConnectedBoundaries();
        ValidateOnlineRetention();
        if (failures > 0) throw new Exception("Territory regression failures: " + failures);
        Debug.Log("TERRITORY REGRESSION: all checks passed");
    }

    private static void WalkRoute(object shape, List<Vector2> route, float tolerance)
    {
        var trail = new List<Vector2>();
        Walk(shape, trail, route[0], tolerance);
        for (int edge = 0; edge < route.Count - 1; edge++)
        {
            int steps = Mathf.CeilToInt(Vector2.Distance(route[edge], route[edge+1]) / 0.3f);
            for (int i = 1; i <= steps; i++) Walk(shape, trail, Vector2.Lerp(route[edge],route[edge+1],(float)i/steps),tolerance);
        }
    }

    private static void ValidateConnectedBoundaries()
    {
        foreach (float tolerance in new[] { 0.35f, 0.6f })
        foreach (int count in new[] { 3, 7 })
        foreach (bool reverse in new[] { false, true })
        {
            object shape = Activator.CreateInstance(ShapeType,true);
            for (int i = count-1; i >= 0; i--)
                Call(shape,"TryClaimLoop",new object[] { new List<Vector2> { new Vector2(i*10,0),new Vector2((i+1)*10,0),new Vector2(i*10+5,-5) },null });
            double before = Area(shape);
            Call(shape,"EnsureBoundaryContours");
            if (Area(shape) != before) throw new Exception("Boundary connections changed ownership without walking");
            float right = (count-1)*10+5;
            var route = new List<Vector2> { new Vector2(5,-1),new Vector2(5,20),new Vector2(right,20),new Vector2(right,-1) };
            if (reverse) route.Reverse();
            WalkRoute(shape,route,tolerance);
            double added = Area(shape)-before, expected = (count-1)*10*20;
            if (Math.Abs(added-expected)>0.1) throw new Exception($"Connected {count} contours failed: added {added}, expected {expected}");
            Debug.Log($"TERRITORY REGRESSION: {count} point-connected regions, snap={tolerance}, reverse={reverse}, added={added:F3}m2");
        }
        foreach (float gap in new[] { 0.002f,0.01f,0.05f,1f })
        {
            object separated = Activator.CreateInstance(ShapeType,true);
            for (int i = 0; i < 3; i++)
            {
                float x = i*(10+gap);
                Call(separated,"TryClaimLoop",new object[] { new List<Vector2> { new Vector2(x,0),new Vector2(x+10,0),new Vector2(x+5,-5) },null });
            }
            double before = Area(separated);
            float end = 2*(10+gap)+5;
            WalkRoute(separated,new List<Vector2>{new Vector2(5,-1),new Vector2(5,20),new Vector2(end,20),new Vector2(end,-1)},0.35f);
            if (Area(separated) != before) throw new Exception("Boundary jumped an unowned gap of " + gap);
        }
        object edgeTouch = Activator.CreateInstance(ShapeType,true);
        Call(edgeTouch,"TryClaimLoop",new object[]{Rectangle(0,-5,10,5),null});
        Call(edgeTouch,"TryClaimLoop",new object[]{new List<Vector2>{new Vector2(5,0),new Vector2(7,5),new Vector2(3,5)},null});
        double edgeBefore=Area(edgeTouch);
        WalkRoute(edgeTouch,new List<Vector2>{new Vector2(2,-1),new Vector2(2,10),new Vector2(6,10),new Vector2(6,4)},0.35f);
        if (Area(edgeTouch)<=edgeBefore+1 || !(bool)Call(edgeTouch,"Contains",new Vector2(2.5f,7)))
            throw new Exception("Vertex touching middle of another boundary edge did not connect");
        object removed = Activator.CreateInstance(ShapeType,true);
        for (int i=0;i<3;i++) Call(removed,"TryClaimLoop",new object[]{new List<Vector2>{new Vector2(i*10,0),new Vector2((i+1)*10,0),new Vector2(i*10+5,-5)},null});
        Call(removed,"EnsureBoundaryContours");
        Call(removed,"Remove",new Paths64{new Path64{new Point64(9900,-10000),new Point64(10100,-10000),new Point64(10100,10000),new Point64(9900,10000)}});
        double removedBefore=Area(removed);
        WalkRoute(removed,new List<Vector2>{new Vector2(5,-1),new Vector2(5,20),new Vector2(25,20),new Vector2(25,-1)},0.35f);
        if (Area(removed)!=removedBefore) throw new Exception("Removed junction remained connected in cached boundaries");
        object branch = Activator.CreateInstance(ShapeType,true);
        Call(branch,"TryClaimLoop",new object[]{Rectangle(-10,0,10,10),null});
        Call(branch,"TryClaimLoop",new object[]{Rectangle(0,-10,10,10),null});
        Call(branch,"TryClaimLoop",new object[]{new List<Vector2>{Vector2.zero,new Vector2(-5,-1),new Vector2(-1,-5)},null});
        double branchBefore=Area(branch);
        WalkRoute(branch,new List<Vector2>{new Vector2(-5,5),new Vector2(-5,15),new Vector2(15,15),new Vector2(15,-5),new Vector2(5,-5)},0.35f);
        // The lower-left 5x5 pocket is outside the walked enclosure and must stay unclaimed.
        if (Math.Abs(Area(branch)-branchBefore-275)>0.1)
            throw new Exception("Three-way junction produced wrong claim: " + (Area(branch)-branchBefore));
        Debug.Log("TERRITORY REGRESSION: vertex-edge junction connects; 2mm to 1m gaps remain disconnected");
        Debug.Log("TERRITORY REGRESSION: removing a junction invalidates cache; three-way junction closes correctly");
    }

    private static void ValidateOnlineRetention()
    {
        Type catalogType = ShapeType.Assembly.GetType("FuchuOnlineBuildingCatalog");
        Type stateType = ShapeType.Assembly.GetType("FuchuOnlineTerritoryState");
        object catalog = Activator.CreateInstance(catalogType, Flags, null, new object[] { Vector2.zero }, null);
        object state = Activator.CreateInstance(stateType, Flags, null, new object[] { catalog, Vector2.zero, (uint)1 }, null);
        object Invoke(object value, string name, params object[] args) => stateType.GetMethod(name, Flags).Invoke(value, args);
        Invoke(state,"Bind",0,(ulong)11,false);
        Invoke(state,"StartMatch",0.0); Invoke(state,"TickMatch",3.0);
        Array players = (Array)stateType.GetField("Players",Flags).GetValue(state);
        object owner = players.GetValue(0);
        var trail = (List<Vector2>)owner.GetType().GetField("Trail",Flags).GetValue(owner);
        trail.AddRange(LargeLoopWithSmallBranch());
        Invoke(state,"Record",0,Vector2.zero,false,true);
        object shape = owner.GetType().GetField("Shape",Flags).GetValue(owner);
        if (Area(shape) < 249999) throw new Exception("Online state lost the large closure");
        object client = Activator.CreateInstance(stateType, Flags, null, new object[] { catalog, Vector2.zero, (uint)1 }, null);
        var events = (System.Collections.IEnumerable)stateType.GetField("TrailEvents",Flags).GetValue(state);
        foreach (object step in events) Invoke(client,"ApplyTrail",step);
        object clientOwner = ((Array)stateType.GetField("Players",Flags).GetValue(client)).GetValue(0);
        var clientTrail = (List<Vector2>)clientOwner.GetType().GetField("Trail",Flags).GetValue(clientOwner);
        if (trail.Count != clientTrail.Count) throw new Exception("Replicated retained trail length differs");
        for (int i=0;i<trail.Count;i++) if (trail[i]!=clientTrail[i]) throw new Exception("Replicated retained trail differs");
        Invoke(state,"InitializeRecoveryItems",new List<Vector3>{new Vector3(900,0,900)});
        byte[] data=(byte[])Invoke(state,"Serialize");
        object restored=stateType.GetMethod("Deserialize",Flags|BindingFlags.Static).Invoke(null,new object[]{data,catalog,Vector2.zero});
        object restoredOwner=((Array)stateType.GetField("Players",Flags).GetValue(restored)).GetValue(0);
        if (Math.Abs(Area(restoredOwner.GetType().GetField("Shape",Flags).GetValue(restoredOwner))-Area(shape))>0.001)
            throw new Exception("Snapshot lost retained claim");
        Debug.Log("TERRITORY REGRESSION: online state, retained trail events and snapshot roundtrip passed");
    }
}
