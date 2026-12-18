using System;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Opt-in, bounded local diagnostics. Never records Relay codes or auth configuration.</summary>
public sealed class FuchuDiagnostics : MonoBehaviour
{
    public static bool IsEnabled { get; private set; }
    public static bool IsRecording => IsEnabled && writer!=null;
    public static string LogPath { get; private set; } = "";
    public static string Status { get; private set; } = "OFF";
    public static string LogDirectory => Path.Combine(Application.persistentDataPath,"Diagnostics");
    private static StreamWriter writer;
    private static long bytes;
    private static FuchuDiagnostics instance;
    private FuchuWalkController player;
    private float nextSample;
    private float markedUntil;
    [Serializable] private sealed class Entry
    {
        public string utc, kind, detail;
        public int frame;
        public float delta;
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Initialize()
    {
        if(instance!=null)return;
        instance=new GameObject("Fuchu Diagnostics").AddComponent<FuchuDiagnostics>();
        DontDestroyOnLoad(instance.gameObject);
        bool requested=Array.IndexOf(Environment.GetCommandLineArgs(),"-fuchu-debug")>=0;
        SetEnabled(requested || PlayerPrefs.GetInt("Fuchu.DebugLogs",0)!=0,false);
    }
    public static void SetEnabled(bool value,bool persist=true)
    {
        if(value==IsEnabled && (!value || writer!=null))return;
        if(writer!=null){Record("session-stop","");CloseWriter();}
        Application.logMessageReceived-=OnMessage;
        IsEnabled=value;
        if(persist){PlayerPrefs.SetInt("Fuchu.DebugLogs",value?1:0);PlayerPrefs.Save();}
        if(!value){Status="OFF";return;}
        try
        {
            Directory.CreateDirectory(LogDirectory);
            LogPath=Path.Combine(LogDirectory,"fuchu-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff")+"-"+Guid.NewGuid().ToString("N").Substring(0,6)+".jsonl");
            writer=new StreamWriter(LogPath,false,new UTF8Encoding(false),16384);bytes=0;Status="記録中";
            Application.logMessageReceived+=OnMessage;
            Record("session-start","Unity="+Application.unityVersion+" app="+Application.version+" platform="+Application.platform);
            writer.Flush();
        }
        catch(Exception e){Status="記録失敗: "+e.GetType().Name;CloseWriter();}
    }
    public static void Record(string kind,string detail)
    {
        if(!IsEnabled || writer==null)return;
        try
        {
            if(detail!=null && detail.Length>6000)detail=detail.Substring(0,6000);
            string line=JsonUtility.ToJson(new Entry{utc=DateTime.UtcNow.ToString("O"),kind=kind,detail=detail,frame=Time.frameCount,delta=Time.unscaledDeltaTime});
            bytes+=Encoding.UTF8.GetByteCount(line)+1;
            if(bytes>8*1024*1024){writer.WriteLine("{\"kind\":\"size-limit\"}");CloseWriter();Status="8MB上限で記録停止";return;}
            writer.WriteLine(line);
        }
        catch(Exception e){Status="記録失敗: "+e.GetType().Name;CloseWriter();}
    }
    private static void OnMessage(string message,string stack,LogType type)
    {
        if(type==LogType.Log)return;
        Record("unity-"+type,message+"\n"+stack);
    }
    public static void MarkIncident()
    {
        if(!IsRecording)return;
        Record("incident","F8 / manual marker");
        if(instance!=null)instance.markedUntil=Time.unscaledTime+2;
        if(instance!=null)instance.Sample();
        Flush();
    }
    private static void CloseWriter(){var closing=writer;writer=null;try{closing?.Dispose();}catch{} }
    public static void Flush(){try{writer?.Flush();}catch(IOException){Status="ログの保存に失敗";CloseWriter();}}
    private void Update()
    {
        if(!IsEnabled || writer==null)return;
        if(Keyboard.current!=null && Keyboard.current.f8Key.wasPressedThisFrame)MarkIncident();
        if(Time.unscaledDeltaTime>=.1f)Record("frame-spike","unscaledDelta="+Time.unscaledDeltaTime.ToString("F4",System.Globalization.CultureInfo.InvariantCulture));
        if(Time.unscaledTime<nextSample)return;
        nextSample=Time.unscaledTime+1;Sample();Flush();
    }
    private void Sample()
    {
        if(player==null)player=FindFirstObjectByType<FuchuWalkController>();
        var network=Unity.Netcode.NetworkManager.Singleton;
        string role=network==null?"none":network.IsServer?"server":network.IsClient?"client":"offline";
        Record("heartbeat","role="+role+" allocated="+UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong()+
            (player==null?"":" slot="+(player.Online!=null?player.Online.LocalSlot:-1)+" playing="+player.IsPlaying+" position="+player.transform.localPosition.ToString("F3")+" coverage="+player.TerritoryCoverage.ToString("R",System.Globalization.CultureInfo.InvariantCulture)));
        var state=player!=null?player.Online?.DisplayState:null;
        if(state!=null)RecordState("state",state);
    }
    private void OnGUI()
    {
        if(!IsEnabled)return;
        GUI.Box(new Rect(Screen.width*.5f-180,4,360,25),Time.unscaledTime<markedUntil?"不具合地点をログに記録しました":"DEBUG: "+Status+(IsRecording?" / F8で不具合地点を記録":""));
    }
    internal static void RecordState(string kind,FuchuOnlineTerritoryState state)
    {
        if(!IsEnabled || writer==null)return;
        for(int i=0;i<state.Players.Length;i++)
        {
            var p=state.Players[i];
            Record(kind,"slot="+i+" active="+p.Active+" rev="+state.Revision+" generation="+p.TrailGeneration+" points="+p.Trail.Count+
                " area="+p.Shape.ClaimedSquareMeters.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+
                (p.Trail.Count==0?"":" first="+p.Trail[0].ToString("F3")+" last="+p.Trail[p.Trail.Count-1].ToString("F3")));
        }
    }
    private void OnApplicationQuit(){if(IsEnabled){Record("quit","");Flush();}CloseWriter();Application.logMessageReceived-=OnMessage;}
}
