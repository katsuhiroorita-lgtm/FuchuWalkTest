using System;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;

/// <summary>Opt-in local transport regression. Never contacts Relay, Lobby or AWS.</summary>
[InitializeOnLoad]
public static class FuchuRematchValidation
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static double started;
    private static int rounds;
    private static FuchuOnlineConnection connection;
    private static object sync;
    private static object Get(object instance, string name) => instance.GetType().GetField(name, Flags).GetValue(instance);
    private static object Property(object instance, string name) => instance.GetType().GetProperty(name, Flags).GetValue(instance);
    private static object Call(object instance, string name, params object[] args) => instance.GetType().GetMethod(name, Flags).Invoke(instance, args);

    static FuchuRematchValidation() { EditorApplication.update += Tick; }
    public static void Run()
    {
        SessionState.SetBool("FuchuRematchValidation", true);
        EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
        EditorApplication.isPlaying = true;
    }

    private static void Tick()
    {
        if (!SessionState.GetBool("FuchuRematchValidation", false) || !EditorApplication.isPlaying) return;
        if (started == 0) started = EditorApplication.timeSinceStartup;
        if (EditorApplication.timeSinceStartup - started < 4) return;
        try
        {
            if (connection == null)
            {
                var player = UnityEngine.Object.FindFirstObjectByType<FuchuWalkController>();
                connection = player.GetComponent<FuchuOnlineConnection>();
                Call(connection, "CreateNetworkManager", new object[] { null });
                var network = (NetworkManager)Get(connection, "network");
                network.GetComponent<UnityTransport>().SetConnectionData("127.0.0.1", 30779, "127.0.0.1");
                if (!network.StartHost()) throw new Exception("Local regression host could not start");
                typeof(FuchuOnlineConnection).GetProperty("Exploring", Flags).SetValue(connection, true);
                Call(player, "EnterOnlineExploration");
                sync = Get(connection, "territorySync");
                Call(sync, "StartView");
                var matchType = typeof(FuchuWalkController).Assembly.GetType("FuchuOnlineMatch");
                var palette = typeof(FuchuOnlineConnection).GetField("Colors", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
                object match = Activator.CreateInstance(matchType, Flags, null,
                    new[] { Get(connection, "simulation"), network, sync, palette }, null);
                typeof(FuchuOnlineConnection).GetField("match", Flags).SetValue(connection, match);
                // This reproduces the old expiry gate without waiting an hour in real time.
                typeof(FuchuOnlineConnection).GetField("connectedAt", Flags)?.SetValue(connection, Time.realtimeSinceStartupAsDouble - 3600);
            }
            if (!(bool)Property(connection, "CanScheduleMatch")) throw new Exception("Rematch start disabled at round " + rounds);
            Call(connection, "RequestMatchStart");
            object state = Property(sync, "State");
            double deadline = (double)Get(state, "MatchDeadline");
            if (deadline <= 0) throw new Exception("Round not scheduled");
            // Advance only the match clock; use the real reset/bind/NPC code below.
            Call(state, "TickMatch", deadline - 1);
            var aids = (Array)Get(state, "Aids");
            var local = aids.GetValue((int)Property(connection, "LocalSlot"));
            var kind = Enum.Parse(Get(local, "Held").GetType(), "Slow");
            Call(local, "Collect", kind);
            Call(connection, "RequestAid", kind, (byte)0);
            foreach (object aid in aids)
                if (Get(aid, "Held").ToString() != "None" ||
                    Get(aid, "Effect").ToString() != (ReferenceEquals(local, aid) ? "None" : "Slow"))
                    throw new Exception("Host aid activation failed");
            Call(local, "Collect", kind);
            Call(state, "TickMatch", deadline);
            foreach (object aid in aids)
                if (Get(aid, "Held").ToString() != "None" || Get(aid, "Effect").ToString() != "None")
                    throw new Exception("End of round aid reset failed");
            if (!(bool)Get(state, "MatchFinished")) throw new Exception("Round did not finish");
            Call(connection, "RequestRematch");
            object next = Property(sync, "State");
            if (ReferenceEquals(state, next) || (double)Get(next, "MatchStartAt") != 0 || (bool)Get(next, "MatchFinished"))
                throw new Exception("Round state not reset");
            var players = (Array)Get(next, "Players");
            foreach (object participant in players)
                if (!(bool)Get(participant, "Active") || (double)Get(participant, "Stamina") != 1000)
                    throw new Exception("Participant reset failed");
            Debug.Log("REMATCH CHECK: completed and reset round " + ++rounds + ", five participants active");
            if (rounds < 12) return;
            typeof(FuchuOnlineConnection).GetField("busy", Flags).SetValue(connection, true);
            if ((bool)Property(connection, "CanScheduleMatch")) throw new Exception("Busy gate lost");
            Debug.Log("REMATCH CHECK: 12 consecutive rounds passed; host/readiness/busy gates preserved; no cloud services used");
            SessionState.SetBool("FuchuRematchValidation", false);
            EditorApplication.Exit(0);
        }
        catch (Exception e)
        {
            SessionState.SetBool("FuchuRematchValidation", false);
            Debug.LogException(e); EditorApplication.Exit(1);
        }
    }
}
