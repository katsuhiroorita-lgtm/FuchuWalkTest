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
        bool claimed = (bool)Call(shape, "TryClaimWalkStep", args);
        if (claimed)
        {
            Vector2 closure = (Vector2)args[4];
            trail.Clear(); Call(shape, "ClearOpenTrail"); trail.Add(closure);
            Call(shape, "TrackAfterClaim", trail, point, tolerance);
            if ((closure - point).sqrMagnitude < 0.000001f) return true;
        }
        trail.Add(point);
        return claimed;
    }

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
        if (failures > 0) throw new Exception("Territory regression failures: " + failures);
        Debug.Log("TERRITORY REGRESSION: all checks passed");
    }
}
