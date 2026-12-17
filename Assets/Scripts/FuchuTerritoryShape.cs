using System;
using System.Collections.Generic;
using Clipper2Lib;
using UnityEngine;

/// <summary>Stores the union of all claimed ground and closes new trails against its contours.</summary>
internal sealed class FuchuTerritoryShape
{
    private const double UnitsPerMeter = 1000.0;
    private const double UnitsPerSquareMeter = UnitsPerMeter * UnitsPerMeter;
    private Paths64 paths = new Paths64();
    private readonly List<List<Vector2>> contours = new List<List<Vector2>>();
    private readonly List<Rect> bounds = new List<Rect>();
    private readonly List<(Contact Start, Contact End)> boundaryLinks = new List<(Contact, Contact)>();
    private Contact? departure;
    private bool walkedOutside;

    internal bool PathsMatch(Paths64 other)
    {
        if (paths.Count != other.Count) return false;
        for (int i = 0; i < paths.Count; i++)
        {
            if (paths[i].Count != other[i].Count) return false;
            for (int j = 0; j < paths[i].Count; j++)
                if (paths[i][j].X != other[i][j].X || paths[i][j].Y != other[i][j].Y) return false;
        }
        return true;
    }

    internal Paths64 CopyPaths() => new Paths64(paths.ConvertAll(path => new Path64(path)));
    internal void ReplaceFromAuthority(Paths64 authoritative) => SetPaths(authoritative);

    internal bool TryClaimWalkStep(List<Vector2> trail, Vector2 point, float closeDistance,
        out Paths64 triangles, out Vector2 closure)
    {
        if (TryClaimAgainstBoundary(trail, point, closeDistance, out triangles, out closure)) return true;
        if (trail.Count < 3) return false;
        Vector2 last = trail[trail.Count - 1];
        Vector2 step = point - last;
        var hits = new List<(float Along, int Segment, Vector2 Contact)>();
        for (int i = 0; i < trail.Count - 2; i++)
        {
            Vector2 a = trail[i], b = trail[i + 1];
            if (Mathf.Max(a.x, b.x) + closeDistance < Mathf.Min(last.x, point.x) ||
                Mathf.Min(a.x, b.x) - closeDistance > Mathf.Max(last.x, point.x) ||
                Mathf.Max(a.y, b.y) + closeDistance < Mathf.Min(last.y, point.y) ||
                Mathf.Min(a.y, b.y) - closeDistance > Mathf.Max(last.y, point.y)) continue;
            Vector2 edge = b - a;
            if (edge.sqrMagnitude < 0.000001f) continue;
            if (TryStepContact(last, step, a, edge, closeDistance, out float along, out Vector2 contact))
                hits.Add((along, i, contact));
        }
        hits.Sort((a, b) => a.Along.CompareTo(b.Along));
        foreach (var hit in hits)
        {
            var polygon = new List<Vector2>(trail.Count - hit.Segment) { hit.Contact };
            for (int j = hit.Segment + 1; j < trail.Count; j++) polygon.Add(trail[j]);
            Vector2 stepContact = last + step * hit.Along;
            if ((stepContact - hit.Contact).sqrMagnitude > 0.000001f) polygon.Add(stepContact);
            if (!TryClaimLoop(polygon, out triangles)) continue;
            closure = stepContact;
            return true;
        }
        triangles = null;
        return false;
    }

    internal Paths64 LastClaim { get; private set; }

    internal bool Remove(Paths64 claimed)
    {
        Paths64 remaining = Clipper.Difference(paths, claimed, FillRule.NonZero);
        if (Clipper.Area(remaining) >= Clipper.Area(paths)) return false;
        SetPaths(remaining);
        return true;
    }

    internal Paths64 Triangles()
    {
        if (paths.Count == 0) return new Paths64();
        return Clipper.Triangulate(paths, out Paths64 triangles, false) == TriangulateResult.success
            ? triangles : new Paths64();
    }

    public int Version { get; private set; }
    public double ClaimedSquareMeters { get; private set; }
    public IReadOnlyList<List<Vector2>> Contours => contours;

    public bool Overlaps(Rect rectangle)
    {
        foreach (Rect contourBounds in bounds)
            if (contourBounds.Overlaps(rectangle)) return true;
        return false;
    }

    public bool Contains(Vector2 point)
    {
        bool inside = false;
        Point64 sample = ToPoint(point);
        for (int i = 0; i < paths.Count; i++)
        {
            Rect rectangle = bounds[i];
            if (point.x < rectangle.xMin || point.x > rectangle.xMax ||
                point.y < rectangle.yMin || point.y > rectangle.yMax) continue;
            PointInPolygonResult result = Clipper.PointInPolygon(sample, paths[i]);
            if (result == PointInPolygonResult.IsOn) return true;
            if (result == PointInPolygonResult.IsInside) inside = !inside;
        }
        return inside;
    }

    public void ClearOpenTrail()
    {
        boundaryLinks.Clear();
        departure = null;
        walkedOutside = false;
    }

    internal double AdditionalSquareMeters(List<Vector2> polygon)
    {
        Paths64 candidate = Normalize(ToPath(polygon));
        return Math.Abs(Clipper.Area(Clipper.Difference(candidate, paths, FillRule.NonZero))) / UnitsPerSquareMeter;
    }

    public bool TryClaimLoop(List<Vector2> polygon, out Paths64 triangles)
    {
        return TryClaim(Normalize(ToPath(polygon)), out triangles);
    }

    private bool TryClaimAgainstBoundary(List<Vector2> trail, Vector2 point, float snapDistance,
        out Paths64 triangles, out Vector2 closure)
    {
        triangles = null;
        closure = point;
        if (contours.Count == 0) return false;
        Vector2 last = trail.Count > 0 ? trail[trail.Count - 1] : point;
        List<Contact> contacts = FindContacts(last, point, trail.Count, snapDistance);
        float previous = 0f;
        foreach (Contact contact in contacts)
        {
            RecordOutsideSegment(last, point, previous, contact.AlongStep);
            // A short crossing can enclose ground with the existing boundary even when both
            // contacts occur in one sampled step. Positive polygon area, not sample count,
            // determines whether that pocket is a valid claim.
            if (walkedOutside && departure is Contact start)
            {
                if (TryClaimFromBoundaryLink(trail, start, contact, out triangles))
                {
                    closure = Vector2.Lerp(last, point, contact.AlongStep);
                    return true;
                }
                if (start.Contour != contact.Contour) boundaryLinks.Add((start, contact));
            }
            departure = contact;
            walkedOutside = false;
            previous = contact.AlongStep;
        }
        RecordOutsideSegment(last, point, previous, 1f);
        return false;
    }

    private void RecordOutsideSegment(Vector2 from, Vector2 to, float start, float end)
    {
        if (departure.HasValue && end > start && !Contains(Vector2.Lerp(from, to, (start + end) * 0.5f)))
            walkedOutside = true;
    }

    private List<Contact> FindContacts(Vector2 last, Vector2 point, int trailIndex, float snapDistance)
    {
        var contacts = new List<Contact>();
        Contact? nearest = null;
        float nearestDistance = snapDistance * snapDistance;
        Vector2 step = point - last;
        Vector2 margin = Vector2.one * snapDistance;
        Vector2 min = Vector2.Min(last, point) - margin;
        Vector2 max = Vector2.Max(last, point) + margin;
        Rect search = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        for (int i = 0; i < contours.Count; i++)
        {
            if (!bounds[i].Overlaps(search)) continue;
            List<Vector2> contour = contours[i];
            for (int edgeIndex = 0; edgeIndex < contour.Count; edgeIndex++)
            {
                Vector2 a = contour[edgeIndex];
                Vector2 edge = contour[(edgeIndex + 1) % contour.Count] - a;
                if (TryIntersect(last, step, a, edge, out float along))
                    contacts.Add(new Contact(i, edgeIndex, trailIndex, last + step * along, along));
                else if (TryStepContact(last, step, a, edge, snapDistance, out along, out Vector2 swept))
                {
                    float gap = (last + step * along - swept).sqrMagnitude;
                    if (gap <= nearestDistance)
                    {
                        nearestDistance = gap;
                        nearest = new Contact(i, edgeIndex, trailIndex, swept, along);
                    }
                }

                if (edge.sqrMagnitude == 0f) continue;
                Vector2 closest = a + edge * Mathf.Clamp01(Vector2.Dot(point - a, edge) / edge.sqrMagnitude);
                float distance = (point - closest).sqrMagnitude;
                if (distance >= nearestDistance) continue;
                nearestDistance = distance;
                nearest = new Contact(i, edgeIndex, trailIndex, closest, 1f);
            }
        }
        if (contacts.Count == 0 && nearest.HasValue)
            contacts.Add(nearest.Value);
        contacts.Sort((a, b) => a.AlongStep.CompareTo(b.AlongStep));
        return contacts;
    }

    internal void TrackAfterClaim(List<Vector2> trail, Vector2 end, float closeDistance)
    {
        // Seed boundary tracking at the start of the retained movement segment.
        TryClaimAgainstBoundary(trail, trail[0], closeDistance, out _, out _);
        TryClaimAgainstBoundary(trail, end, closeDistance, out _, out _);
    }

    internal static bool TryStepContact(Vector2 start, Vector2 step, Vector2 a, Vector2 edge, float tolerance,
        out float along, out Vector2 contact)
    {
        if (TryIntersect(start, step, a, edge, out along))
        {
            contact = start + step * along;
            return true;
        }
        contact = default;
        if (step.sqrMagnitude < 0.000001f || edge.sqrMagnitude < 0.000001f) return false;
        Vector2 startOnEdge = a + edge * Mathf.Clamp01(Vector2.Dot(start - a, edge) / edge.sqrMagnitude);
        float startDistance = (startOnEdge - start).sqrMagnitude;
        float bestDistance = tolerance * tolerance;
        float bestAlong = 0f;
        Vector2 bestContact = default;
        Vector2 end = start + step;
        Consider(1f, a + edge * Mathf.Clamp01(Vector2.Dot(end - a, edge) / edge.sqrMagnitude));
        Consider(Mathf.Clamp01(Vector2.Dot(a - start, step) / step.sqrMagnitude), a);
        Vector2 b = a + edge;
        Consider(Mathf.Clamp01(Vector2.Dot(b - start, step) / step.sqrMagnitude), b);
        along = bestAlong;
        contact = bestContact;
        return along > 0f;

        void Consider(float t, Vector2 candidate)
        {
            float distance = (start + step * t - candidate).sqrMagnitude;
            if (t <= 0.0001f || distance >= startDistance || distance > bestDistance ||
                (distance == bestDistance && bestAlong > 0f && t >= bestAlong)) return;
            bestDistance = distance;
            bestAlong = t;
            bestContact = candidate;
        }
    }

    internal static bool TryIntersect(Vector2 last, Vector2 step, Vector2 a, Vector2 edge, out float along)
    {
        float determinant = Cross(step, edge);
        along = 0f;
        if (Mathf.Abs(determinant) < 0.000001f) return false;
        Vector2 separation = a - last;
        along = Cross(separation, edge) / determinant;
        float alongEdge = Cross(separation, step) / determinant;
        // Float positions (especially away from the origin) can put an endpoint a fraction
        // of a millimeter beyond 1. Keep that within the same precision as the stored paths.
        float stepTolerance = 0.001f / Mathf.Max(Mathf.Abs(step.x), Mathf.Abs(step.y));
        float edgeTolerance = 0.001f / Mathf.Max(Mathf.Abs(edge.x), Mathf.Abs(edge.y));
        bool intersects = along > 0.0001f && along <= 1f + stepTolerance &&
            alongEdge >= -edgeTolerance && alongEdge <= 1f + edgeTolerance;
        if (intersects) along = Mathf.Min(along, 1f);
        return intersects;
    }

    private bool TryClaimFromBoundaryLink(List<Vector2> trail, Contact start, Contact end, out Paths64 triangles)
    {
        Paths64 best = null;
        double bestArea = double.PositiveInfinity;
        if (start.Contour == end.Contour)
        {
            for (int direction = 1; direction >= -1; direction -= 2)
            {
                var polygon = new Path64();
                AppendTrail(polygon, trail, start, end, false);
                AppendBoundary(polygon, end, start, direction);
                Consider(polygon);
            }
        }
        else
        {
            // A second link can close a pocket using an arc from each of the two contours.
            foreach (var link in boundaryLinks)
            {
                bool sameDirection = link.Start.Contour == start.Contour && link.End.Contour == end.Contour;
                bool oppositeDirection = link.Start.Contour == end.Contour && link.End.Contour == start.Contour;
                if (!sameDirection && !oppositeDirection) continue;
                Contact nearStart = sameDirection ? link.Start : link.End;
                Contact nearEnd = sameDirection ? link.End : link.Start;

                for (int endDirection = 1; endDirection >= -1; endDirection -= 2)
                {
                    for (int startDirection = 1; startDirection >= -1; startDirection -= 2)
                    {
                        var polygon = new Path64();
                        AppendTrail(polygon, trail, start, end, false);
                        AppendBoundary(polygon, end, nearEnd, endDirection);
                        AppendTrail(polygon, trail, link.Start, link.End, sameDirection);
                        AppendBoundary(polygon, nearStart, start, startDirection);
                        Consider(polygon);
                    }
                }
            }
        }

        triangles = null;
        return best != null && TryClaim(best, out triangles);

        void Consider(Path64 polygon)
        {
            Paths64 candidate = Normalize(polygon);
            double area = Clipper.Area(Clipper.Difference(candidate, paths, FillRule.NonZero));
            if (area <= 0 || area >= bestArea) return;
            bestArea = area;
            best = candidate;
        }
    }

    private void AppendTrail(Path64 polygon, List<Vector2> trail, Contact start, Contact end, bool reverse)
    {
        Contact first = reverse ? end : start;
        Contact last = reverse ? start : end;
        polygon.Add(ToPoint(InsideEdge(contours[first.Contour], first)));
        for (int i = start.TrailIndex; i < end.TrailIndex; i++)
        {
            int index = reverse ? end.TrailIndex - 1 - (i - start.TrailIndex) : i;
            polygon.Add(ToPoint(trail[index]));
        }
        polygon.Add(ToPoint(InsideEdge(contours[last.Contour], last)));
    }

    private void AppendBoundary(Path64 polygon, Contact from, Contact to, int direction)
    {
        List<Vector2> contour = contours[from.Contour];
        int edge = from.Edge;
        Vector2 edgeDirection = contour[(edge + 1) % contour.Count] - contour[edge];
        if (edge == to.Edge && direction * Vector2.Dot(to.Point - from.Point, edgeDirection) >= 0f)
            return;
        do
        {
            polygon.Add(ToPoint(contour[direction > 0 ? (edge + 1) % contour.Count : edge]));
            edge = (edge + direction + contour.Count) % contour.Count;
        } while (edge != to.Edge);
    }

    private static Vector2 InsideEdge(List<Vector2> contour, Contact contact)
    {
        // Extend the join a few millimeters into the filled side so rounded coordinates overlap.
        Vector2 edge = contour[(contact.Edge + 1) % contour.Count] - contour[contact.Edge];
        return contact.Point + new Vector2(-edge.y, edge.x).normalized * 0.004f;
    }

    private static Paths64 Normalize(Path64 path) => Clipper.Union(new Paths64 { path }, FillRule.EvenOdd);

    private bool TryClaim(Paths64 candidate, out Paths64 triangles)
    {
        triangles = null;
        if (candidate.Count == 0) return false;
        Paths64 union = Clipper.Union(paths, candidate, FillRule.NonZero);
        // Keep the union for gameplay, but build geometry only for the newly claimed ground.
        Paths64 added = paths.Count == 0 ? union : Clipper.Difference(union, paths, FillRule.NonZero);
        if (Clipper.Area(added) <= 0) return false;
        if (Clipper.Triangulate(added, out triangles, false) != TriangulateResult.success)
            return false;
        LastClaim = candidate;
        SetPaths(union);
        return true;
    }

    private void SetPaths(Paths64 updated)
    {
        paths = updated;
        ClaimedSquareMeters = Clipper.Area(paths) / UnitsPerSquareMeter;
        contours.Clear();
        bounds.Clear();
        foreach (Path64 path in paths)
        {
            var contour = new List<Vector2>(path.Count);
            Vector2 min = Vector2.positiveInfinity, max = Vector2.negativeInfinity;
            foreach (Point64 vertex in path)
            {
                Vector2 point = ToVector(vertex);
                contour.Add(point);
                min = Vector2.Min(min, point);
                max = Vector2.Max(max, point);
            }
            contours.Add(contour);
            bounds.Add(Rect.MinMaxRect(min.x, min.y, max.x, max.y));
        }
        Version++;
        ClearOpenTrail();
    }

    private static Path64 ToPath(List<Vector2> points)
    {
        var path = new Path64(points.Count);
        foreach (Vector2 point in points) path.Add(ToPoint(point));
        return path;
    }

    private static Point64 ToPoint(Vector2 point) =>
        new Point64((long)Math.Round(point.x * UnitsPerMeter), (long)Math.Round(point.y * UnitsPerMeter));

    public static Vector2 ToVector(Point64 point) =>
        new Vector2((float)(point.X / UnitsPerMeter), (float)(point.Y / UnitsPerMeter));

    private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

    private readonly struct Contact
    {
        public readonly int Contour, Edge, TrailIndex;
        public readonly Vector2 Point;
        public readonly float AlongStep;

        public Contact(int contour, int edge, int trailIndex, Vector2 point, float alongStep)
        {
            Contour = contour;
            Edge = edge;
            TrailIndex = trailIndex;
            Point = point;
            AlongStep = alongStep;
        }
    }
}
