using System;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

/// <summary>Small, independent marker snapshots. Ownership always comes from the sending peer.</summary>
internal sealed class FuchuOnlineMarkers : IDisposable
{
    private const string RequestMessage = "Fuchu.Marker.Request.v1";
    private const string StateMessage = "Fuchu.Marker.State.v1";
    private readonly NetworkManager network;
    private readonly FuchuOnlineConnection connection;
    private readonly Vector3 center;
    private readonly Vector3[] positions = new Vector3[5];
    private readonly bool[] active = new bool[5];
    private readonly double[] lastRequest = new double[5];
    private double round = -1;
    private uint sequence, received;
    private float nextSnapshot;
    private bool registered;

    internal FuchuOnlineMarkers(NetworkManager manager, FuchuOnlineConnection owner, Vector3 playableCenter)
    { network = manager; connection = owner; center = playableCenter; }

    internal void Register()
    {
        if (registered) return;
        network.CustomMessagingManager.RegisterNamedMessageHandler(RequestMessage, ReceiveRequest);
        network.CustomMessagingManager.RegisterNamedMessageHandler(StateMessage, ReceiveState);
        registered = true;
    }

    internal bool TryGet(int slot, out Vector3 point)
    {
        point = default;
        if (slot < 0 || slot >= 5 || !active[slot] || connection.DisplayState == null ||
            round != connection.DisplayState.MatchStartAt || !connection.DisplayState.Players[slot].Active) return false;
        point = positions[slot]; return true;
    }

    internal void Request(Vector3 point)
    {
        if (!connection.MatchPlaying) return;
        if (network.IsServer) { Apply(network.LocalClientId, point, connection.DisplayState.MatchStartAt); return; }
        using (var writer = new FastBufferWriter(20, Allocator.Temp))
        {
            writer.WriteValueSafe(connection.DisplayState.MatchStartAt); writer.WriteValueSafe(point);
            network.CustomMessagingManager.SendNamedMessage(RequestMessage, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced);
        }
    }

    private void ReceiveRequest(ulong sender, FastBufferReader reader)
    {
        if (!network.IsServer || reader.Length - reader.Position != 20) return;
        reader.ReadValueSafe(out double expectedRound); reader.ReadValueSafe(out Vector3 point);
        Apply(sender, point, expectedRound);
    }

    private void Apply(ulong sender, Vector3 point, double expectedRound)
    {
        var state = connection.DisplayState;
        if (!connection.MatchPlaying || state == null || expectedRound != state.MatchStartAt) return;
        int slot = state.SlotOf(sender);
        if (slot < 0 || !Finite(point.x) || !Finite(point.y) || !Finite(point.z) || Mathf.Abs(point.y) > 1000f ||
            new Vector2(point.x-center.x, point.z-center.z).sqrMagnitude > 1000000f) return;
        EnsureRound();
        double now = Time.realtimeSinceStartupAsDouble;
        positions[slot] = point; active[slot] = true;
        if (now - lastRequest[slot] >= 0.1) { lastRequest[slot] = now; Broadcast(); }
        else nextSnapshot = Mathf.Min(nextSnapshot, Time.unscaledTime + 0.1f);
    }

    internal void Clear(int slot)
    {
        if (slot < 0 || slot >= 5) return;
        active[slot] = false; lastRequest[slot] = 0;
        if (network.IsServer && network.IsListening) Broadcast();
    }

    private void EnsureRound()
    {
        double current = connection.DisplayState?.MatchStartAt ?? 0;
        if (round == current) return;
        Array.Clear(active, 0, 5); Array.Clear(lastRequest, 0, 5); round = current;
        nextSnapshot = 0;
    }

    internal void Tick()
    {
        if (!network.IsServer) return;
        EnsureRound();
        if (Time.unscaledTime < nextSnapshot) return;
        nextSnapshot = Time.unscaledTime + 1f;
        Broadcast(); // Also catches late joiners and state/marker snapshot ordering.
    }

    private void Broadcast()
    {
        using (var writer = new FastBufferWriter(73, Allocator.Temp))
        {
            byte mask = 0;
            for (int i = 0; i < 5; i++) if (active[i]) mask |= (byte)(1 << i);
            writer.WriteValueSafe(round); writer.WriteValueSafe(++sequence); writer.WriteValueSafe(mask);
            for (int i = 0; i < 5; i++) writer.WriteValueSafe(positions[i]);
            foreach (ulong id in network.ConnectedClientsIds)
                if (id != network.LocalClientId) network.CustomMessagingManager.SendNamedMessage(StateMessage, id, writer, NetworkDelivery.ReliableSequenced);
        }
    }

    private void ReceiveState(ulong sender, FastBufferReader reader)
    {
        if (network.IsServer || sender != NetworkManager.ServerClientId || reader.Length - reader.Position != 73) return;
        reader.ReadValueSafe(out double markerRound); reader.ReadValueSafe(out uint revision); reader.ReadValueSafe(out byte mask);
        if (revision <= received || mask > 31 || connection.DisplayState == null || markerRound != connection.DisplayState.MatchStartAt) return;
        var incoming = new Vector3[5];
        for (int i = 0; i < 5; i++)
        {
            reader.ReadValueSafe(out incoming[i]);
            if (!Finite(incoming[i].x) || !Finite(incoming[i].y) || !Finite(incoming[i].z)) return;
        }
        received = revision; round = markerRound;
        for (int i = 0; i < 5; i++) { active[i] = (mask & (1 << i)) != 0; positions[i] = incoming[i]; }
    }

    private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    public void Dispose()
    {
        if (!registered || network.CustomMessagingManager == null) return;
        network.CustomMessagingManager.UnregisterNamedMessageHandler(RequestMessage);
        network.CustomMessagingManager.UnregisterNamedMessageHandler(StateMessage);
    }
}
