using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Animates a struck resident or car, then removes it using gameplay time.</summary>
public sealed class FuchuKnockback : MonoBehaviour
{
    internal const double StaminaCost = 10;
    internal const float AttackRange = 5f;
    internal const float StopDistance = 1f;
    internal const float FlightSeconds = 1.2f;

    internal sealed class Strike
    {
        private readonly Vector3 origin, direction;
        private readonly List<Action> hits = new List<Action>();
        private Vector3 nearestOffset;
        private float nearestDistance = float.PositiveInfinity;

        internal Strike(Vector3 origin, Vector3 direction)
        {
            this.origin = origin;
            this.direction = direction;
        }

        // Use the oriented footprint so a bus can be struck at either end.
        internal void AddVehicle(Transform visual, Vector3 size, Action hit)
        {
            if ((visual.position - origin).sqrMagnitude > (AttackRange + size.z) * (AttackRange + size.z)) return;
            Vector3 local = visual.InverseTransformPoint(origin);
            local.y = 0;
            var body = new Bounds(Vector3.zero, new Vector3(size.x, 1, size.z));
            Vector3 point = visual.TransformPoint(body.ClosestPoint(local));
            if (!InReach(origin, direction, point))
            {
                Vector3 forward = visual.InverseTransformDirection(direction);
                forward.y = 0;
                var ray = new Ray(local, forward.normalized);
                if (!body.IntersectRay(ray, out float distance)) return;
                point = visual.TransformPoint(ray.GetPoint(distance));
            }
            AddTarget(point, hit);
        }

        internal void AddTarget(Vector3 position, Action hit)
        {
            if (!InReach(origin, direction, position)) return;
            Vector3 offset = position - origin;
            offset.y = 0;
            float distance = offset.magnitude;
            float approach = Mathf.Max(0, distance - StopDistance);
            if (approach > 0 && AllowedDistance(origin, offset.normalized, approach) < approach) return;
            hits.Add(hit);
            if (distance >= nearestDistance) return;
            nearestDistance = distance;
            nearestOffset = offset;
        }

        internal Vector3 Approach => nearestDistance > StopDistance && hits.Count > 0
            ? nearestOffset.normalized * (nearestDistance - StopDistance) : Vector3.zero;

        internal void Apply()
        {
            foreach (var hit in hits) hit();
        }
    }

    internal static bool InReach(Vector3 origin, Vector3 direction, Vector3 target)
    {
        Vector3 offset = target - origin;
        if (Mathf.Abs(offset.y) > 1.5f) return false;
        offset.y = 0;
        return offset.sqrMagnitude <= AttackRange * AttackRange &&
            (offset.sqrMagnitude < 0.01f || Vector3.Dot(offset.normalized, direction) >= 0.5f);
    }

    internal static Vector3 Push(Vector3 position, Vector3 direction) =>
        position + direction * AllowedDistance(position, direction, 2f);

    private static float AllowedDistance(Vector3 position, Vector3 direction, float distance)
    {
        if (Physics.SphereCast(position + Vector3.up * 0.8f, 0.3f, direction, out RaycastHit hit,
            distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            return Mathf.Max(0, hit.distance - 0.05f);
        return distance;
    }
    private Vector3 velocity;
    private Vector3 spin;
    private Vector3 up;
    private float elapsed;

    internal static void Launch(Transform target, Transform player)
    {
        LaunchAlong(target, player.up, Vector3.ProjectOnPlane(target.position - player.position, player.up), player.forward);
    }

    internal static void LaunchAlong(Transform target, Vector3 up, Vector3 direction, Vector3 fallback)
    {
        var motion = target.gameObject.AddComponent<FuchuKnockback>();
        motion.up = up;

        if (direction.sqrMagnitude < 0.01f) direction = fallback;
        motion.velocity = direction.normalized * 12f + motion.up * 9f;
        motion.spin = new Vector3(220f, 130f, 170f);
    }

    private void Update()
    {
        float deltaTime = Time.deltaTime;
        if (deltaTime <= 0f) return;
        velocity -= up * (14f * deltaTime);
        transform.position += velocity * deltaTime;
        transform.Rotate(spin * deltaTime, Space.Self);
        elapsed += deltaTime;
        if (elapsed >= FlightSeconds) Destroy(gameObject);
    }
}
