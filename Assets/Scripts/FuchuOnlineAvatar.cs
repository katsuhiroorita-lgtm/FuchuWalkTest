using System;
using UnityEngine;

/// <summary>A visual-only peer or NPC. The host decides territory, growth and road actor contacts.</summary>
internal sealed class FuchuOnlineAvatar : IDisposable
{
    private readonly GameObject root;
    private readonly FuchuRecorderVisual recorderVisual;
    private readonly Mesh mesh;
    private readonly Material[] materials;
    private Vector3 destination;
    private Quaternion rotation;
    private float phase;
    private bool grounded = true, sprinting, hasMotion, pendingJump;
    private uint jumpSequence;
    internal void SetMotion(byte flags, uint sequence)
    {
        pendingJump |= hasMotion && sequence != jumpSequence;
        hasMotion = true; jumpSequence = sequence;
        grounded = (flags & 1) != 0; sprinting = (flags & 2) != 0;
    }
    internal Transform Character => root.transform;
    internal int SeenInSnapshot;

    internal FuchuOnlineAvatar(Transform worldRoot, ulong id, Color color, string colorName, Vector3 position, float yaw)
    {
        root = new GameObject("Online Player " + id);
        root.transform.SetParent(worldRoot, false);
        var visual = new GameObject("Visual", typeof(MeshFilter), typeof(MeshRenderer));
        visual.transform.SetParent(root.transform, false);
        var filter = visual.GetComponent<MeshFilter>();
        var renderer = visual.GetComponent<MeshRenderer>();
        FuchuResidentSpawner.BuildPlayerVisual(filter, renderer);
        FuchuBattleMatch.Tint(renderer, color);
        recorderVisual = FuchuRecorderVisual.Attach(root.transform, renderer, colorName);
        mesh = filter.sharedMesh;
        materials = renderer.sharedMaterials;
        SetTarget(position, yaw, true);
    }

    internal void SetTarget(Vector3 position, float yaw, bool teleport = false)
    {
        destination = position;
        rotation = Quaternion.Euler(0f, yaw, 0f);
        if (teleport || (root.transform.localPosition - position).sqrMagnitude > 900f)
            root.transform.SetLocalPositionAndRotation(destination, rotation);
    }

    internal void Tick(float deltaTime)
    {
        Vector3 previous = root.transform.localPosition;
        float blend = 1f - Mathf.Exp(-18f * deltaTime);
        root.transform.localPosition = Vector3.Lerp(previous, destination, blend);
        root.transform.localRotation = Quaternion.Slerp(root.transform.localRotation, rotation, blend);
        phase += Vector3.Distance(previous, root.transform.localPosition) * 3f;
        if (recorderVisual != null)
        {
            float speed = Vector3.ProjectOnPlane(root.transform.localPosition - previous, Vector3.up).magnitude / Mathf.Max(deltaTime, 0.0001f);
            recorderVisual.Animate(speed, hasMotion ? sprinting : speed > 6.75f, pendingJump, grounded);
            pendingJump = false;
        }
        else root.transform.GetChild(0).localPosition = Vector3.up * Mathf.Abs(Mathf.Sin(phase)) * 0.025f;
    }

    public void Dispose()
    {
        UnityEngine.Object.Destroy(root);
        UnityEngine.Object.Destroy(mesh);
        foreach (Material material in materials) UnityEngine.Object.Destroy(material);
    }
}
