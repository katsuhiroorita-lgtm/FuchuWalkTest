using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Explicitly invoked visual QA; makes no scene or game-data changes on disk.</summary>
[InitializeOnLoad]
public static class FuchuStationSurfaceValidation
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static double started;
    private static int phase;
    private static Camera camera;
    private static readonly List<Vector2> usedPoints=new List<Vector2>();
    private static object Get(object o, string n) => o.GetType().GetField(n,Flags).GetValue(o);
    private static object Prop(object o, string n) => o.GetType().GetProperty(n,Flags).GetValue(o);
    private static object Call(object o, string n, params object[] args) => o.GetType().GetMethod(n,Flags).Invoke(o,args);
    static FuchuStationSurfaceValidation() { EditorApplication.update += Tick; }

    [MenuItem("Fuchu Walk/Validate Station Surfaces (Play Mode)")]
    public static void Run()
    {
        phase=0; started=0; usedPoints.Clear();
        SessionState.SetBool("StationPreviousAsync",ShaderUtil.allowAsyncCompilation);
        ShaderUtil.allowAsyncCompilation=false;
        SessionState.SetBool("StationSurfaceQA",true);
        EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
        EditorApplication.isPlaying=true;
    }

    private static void Tick()
    {
        // The isolated QA copy can request this after its initial asset import.
        string request = Path.Combine(Application.dataPath,"../station-validation.request");
        if (File.Exists(request) && !EditorApplication.isCompiling && !EditorApplication.isUpdating)
        {
            File.Delete(request);
            Run();
        }
        if (!SessionState.GetBool("StationSurfaceQA",false) || !EditorApplication.isPlaying) return;
        if (started==0) started=EditorApplication.timeSinceStartup;
        double elapsed=EditorApplication.timeSinceStartup-started;
        try
        {
            var player=UnityEngine.Object.FindFirstObjectByType<FuchuWalkController>();
            if (player==null) return;
            Transform root=player.transform.parent;
            if (phase==0 && elapsed>4)
            {
                Call(player,"BeginRun");
                player.GetComponent<CharacterController>().enabled=false;
                player.transform.localPosition=new Vector3(179.578f,42f,-133.355f);
                var go=new GameObject("Station QA camera");
                camera=go.AddComponent<Camera>();
                camera.CopyFrom(Camera.main);
                camera.enabled=false;
                camera.transform.position=root.TransformPoint(new Vector3(180,100,-340));
                camera.transform.LookAt(root.TransformPoint(new Vector3(180,0,-205)));
                camera.farClipPlane=1500;
                phase=1;
            }
            if (phase!=1 || elapsed<35) return;
            var shader=Resources.Load<Shader>("FuchuStationSurface");
            foreach (var message in ShaderUtil.GetShaderMessages(shader))
                if (message.severity==UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error)
                    throw new Exception(message.message);
            var trial=root.GetComponent<FuchuStationSurfaces>();
            if (trial==null || trial.WallCount==0) throw new Exception("No station facade walls received materials.");
            string folder=Path.GetFullPath(Path.Combine(Application.dataPath,"../StationSurfaceQA"));
            Directory.CreateDirectory(folder);
            var hud=player.GetComponent<FuchuWalkHud>();
            SetTime(hud,12); Capture(folder,"day-context");
            SetTime(hud,23); Capture(folder,"night-context");
            // Exercise actual claim and open-trail renderers in all five assigned colors.
            foreach (object participant in (IEnumerable)Prop(Prop(player,"Battle"),"Players"))
            {
                int id=(int)Get(participant,"Id");
                var territory=Get(participant,"Territory");
                Vector2 point=NearestRoad(root,new Vector2(140+id*18,-200));
                var polygon=new List<Vector2> {point+new Vector2(-4,-4),point+new Vector2(4,-4),point+new Vector2(4,4),point+new Vector2(-4,4),point+new Vector2(-4,-4)};
                Call(territory,"CompleteNpcLoop",polygon);
                Call(territory,"RecordGroundStep",root.TransformPoint(new Vector3(point.x,42,point.y+7)),true);
                Call(territory,"RecordGroundStep",root.TransformPoint(new Vector3(point.x+6,42,point.y+7)),true);
            }
            foreach (object participant in (IEnumerable)Prop(Prop(player,"Battle"),"Players"))
                Call(Get(participant,"Territory"),"LateUpdate");
            camera.orthographic=true;
            camera.orthographicSize=100;
            camera.transform.position=root.TransformPoint(new Vector3(180,160,-210));
            camera.transform.rotation=root.rotation*Quaternion.Euler(90,0,0);
            SetTime(hud,12); Capture(folder,"day-claims");
            SetTime(hud,23); Capture(folder,"night-claims");
            camera.orthographic=false;
            camera.transform.position=root.TransformPoint(new Vector3(180,8,-230));
            camera.transform.LookAt(root.TransformPoint(new Vector3(180,0,-175)));
            SetTime(hud,12); Capture(folder,"day-street");
            SetTime(hud,23); Capture(folder,"night-street");
            var first=((IEnumerable)Prop(Prop(player,"Battle"),"Players")).GetEnumerator();
            first.MoveNext();
            var firstTerritory=Get(first.Current,"Territory");
            var ownedPolygon=new List<Vector2> {new Vector2(115,-270),new Vector2(245,-270),new Vector2(245,-150),new Vector2(115,-150),new Vector2(115,-270)};
            Call(firstTerritory,"CompleteNpcLoop",ownedPolygon);
            Call(firstTerritory,"RefreshBuildingOwnership");
            foreach (object participant in (IEnumerable)Prop(Prop(player,"Battle"),"Players"))
                Call(Get(participant,"Territory"),"LateUpdate");
            int ownedWalls=0;
            foreach(var wall in root.Find("FuchuFacadePreview_Radius1000m").GetComponentsInChildren<MeshRenderer>())
                if(wall.name=="外壁" && wall.sharedMaterial.shader==Resources.Load<Shader>("FuchuTerritoryColor")) ownedWalls++;
            Debug.Log("STATION QA owned facade walls: "+ownedWalls);
            if(ownedWalls==0) throw new Exception("Claim did not color a facade.");
            SetTime(hud,12); Capture(folder,"day-owned");
            SetTime(hud,23); Capture(folder,"night-owned");
            foreach(var site in new [] {new Vector2(-300,-260),new Vector2(590,-120),new Vector2(-280,-790)})
            {
                camera.transform.position=root.TransformPoint(new Vector3(site.x,90,site.y-100));
                camera.transform.LookAt(root.TransformPoint(new Vector3(site.x,0,site.y)));
                SetTime(hud,12); Capture(folder,$"field-{site.x}-day");
                SetTime(hud,23); Capture(folder,$"field-{site.x}-night");
            }
            SetTime(hud,12);
            string performance="30 synchronous Camera.Render + 1px GPU readback samples, same camera/daytime; all assets resident in both states. Not interactive FPS.\n";
            foreach(bool enabled in new[]{false,true})
            {
                trial.SetAppearanceEnabled(enabled);
                var rt=new RenderTexture(800,500,24); camera.targetTexture=rt;
                var pixel=new Texture2D(1,1,TextureFormat.RGB24,false);
                for(int i=0;i<5;i++) camera.Render();
                var timer=System.Diagnostics.Stopwatch.StartNew();
                for(int i=0;i<30;i++)
                {
                    camera.Render(); RenderTexture.active=rt;
                    pixel.ReadPixels(new Rect(0,0,1,1),0,0); pixel.Apply();
                }
                timer.Stop();
                performance+=$"enabled={enabled}: {timer.Elapsed.TotalMilliseconds/30:F3} ms/sample; managed/native allocated={UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong()} bytes\n";
                camera.targetTexture=null; RenderTexture.active=null;
                UnityEngine.Object.DestroyImmediate(pixel); UnityEngine.Object.DestroyImmediate(rt);
            }
            File.WriteAllText(Path.Combine(folder,"Performance.txt"),performance);
            Debug.Log(performance);
            foreach (var message in ShaderUtil.GetShaderMessages(shader))
                if (message.severity==UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error)
                    throw new Exception(message.message);
            Debug.Log($"STATION QA PASS: {trial.WallCount} facade walls; real SampleScene play mode, day/night and five territory colors. Images: {folder}");
            SessionState.SetBool("StationSurfaceQA",false);
            ShaderUtil.allowAsyncCompilation=SessionState.GetBool("StationPreviousAsync",true);
            EditorApplication.isPlaying=false;
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }
        catch(Exception e)
        {
            Debug.LogException(e);
            SessionState.SetBool("StationSurfaceQA",false);
            ShaderUtil.allowAsyncCompilation=SessionState.GetBool("StationPreviousAsync",true);
            if(Application.isBatchMode) EditorApplication.Exit(1);
        }
    }

    private static Vector2 NearestRoad(Transform root, Vector2 desired)
    {
        var road=root.Find("FuchuLocalRoads_1000m").GetComponent<MeshFilter>();
        var vertices=road.sharedMesh.vertices; var indices=road.sharedMesh.triangles;
        Vector2 best=desired; float distance=float.MaxValue;
        var matrix=root.worldToLocalMatrix*road.transform.localToWorldMatrix;
        for(int t=0;t<indices.Length;t+=3)
        {
            Vector3 v=matrix.MultiplyPoint3x4((vertices[indices[t]]+vertices[indices[t+1]]+vertices[indices[t+2]])/3);
            Vector2 p=new Vector2(v.x,v.z);
            if(!FuchuStationSurfaces.Block.Contains(p) || usedPoints.Exists(q=>(p-q).sqrMagnitude<144)) continue;
            Vector3 world=root.TransformPoint(v);
            if(Physics.Raycast(world+root.up*200,-root.up,out var hit,210) && Vector3.Distance(hit.point,world)>1f) continue;
            if((p-desired).sqrMagnitude>=distance) continue;
            distance=(p-desired).sqrMagnitude; best=p;
        }
        if(distance==float.MaxValue) throw new Exception("No separate, visible road patch for a territory color.");
        usedPoints.Add(best);
        Debug.Log("STATION QA color patch: "+best);
        return best;
    }

    private static void SetTime(FuchuWalkHud hud,float hour)
    {
        typeof(FuchuWalkHud).GetField("gameMinutes",Flags).SetValue(hud,hour*60);
        typeof(FuchuWalkHud).GetField("timeSpeed",Flags).SetValue(hud,0f);
        Call(hud,"ApplyWorldLighting");
        var windows=UnityEngine.Object.FindFirstObjectByType<FuchuNightWindowLights>();
        if(windows!=null) Call(windows,"Update");
    }
    private static void Capture(string folder,string name)
    {
        var rt=new RenderTexture(1600,1000,24);
        var before=RenderTexture.active;
        camera.targetTexture=rt; camera.Render(); camera.Render(); RenderTexture.active=rt;
        var image=new Texture2D(1600,1000,TextureFormat.RGB24,false);
        image.ReadPixels(new Rect(0,0,1600,1000),0,0); image.Apply();
        File.WriteAllBytes(Path.Combine(folder,name+".png"),image.EncodeToPNG());
        camera.targetTexture=null; RenderTexture.active=before;
        UnityEngine.Object.DestroyImmediate(image); UnityEngine.Object.DestroyImmediate(rt);
    }
}

[InitializeOnLoad]
public static class FuchuStreamedSurfaceValidation
{
    private static double since;
    private static int siteIndex, trialIndex, frames;
    private static int lastFrame=-1;
    private static bool framesReady;
    private static Camera camera;
    private static FuchuWalkController player;
    private static readonly List<double> samples=new List<double>();
    private static readonly Vector2[] sites={new Vector2(180,-210),new Vector2(-300,-260),new Vector2(590,-120),new Vector2(-280,-790)};
    private static readonly BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
    private static string Folder=>Path.GetFullPath(Path.Combine(Application.dataPath,"../StreamedSurfaceQA"));
    static FuchuStreamedSurfaceValidation(){EditorApplication.update+=Tick;}
    public static void Run(){SessionState.SetBool("StreamedQA",true);EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");EditorApplication.isPlaying=true;}
    public static void RunFrames(){SessionState.SetBool("StreamedFramesOnly",true);Run();}
    private static void Tick()
    {
        if(!SessionState.GetBool("StreamedQA",false)||!EditorApplication.isPlaying)return;
        try
        {
            if(player==null)
            {
                player=UnityEngine.Object.FindFirstObjectByType<FuchuWalkController>();if(player==null)return;
                player.GetType().GetMethod("BeginRun",Flags).Invoke(player,null);
                camera=new GameObject("Streaming QA Camera").AddComponent<Camera>();camera.CopyFrom(Camera.main);camera.enabled=false;
                var manager=UnityEngine.Object.FindFirstObjectByType<CesiumForUnity.CesiumCameraManager>();
                if(manager==null) manager=player.transform.parent.gameObject.AddComponent<CesiumForUnity.CesiumCameraManager>();
                manager.additionalCameras.Add(camera);
                Directory.CreateDirectory(Folder);
                File.WriteAllText(Path.Combine(Folder,"Frames.txt"),$"Editor Play Mode / Screen={Screen.width}x{Screen.height}, vSync={QualitySettings.vSyncCount}, targetFPS={Application.targetFrameRate}, GPU={SystemInfo.graphicsDeviceName}; 60 warmup + 240 distinct game frames per trial; NPC simulation continues.\n");
                if(SessionState.GetBool("StreamedFramesOnly",false))siteIndex=3;
                PositionCamera();
                if(SessionState.GetBool("StreamedFramesOnly",false))siteIndex=4;
                return;
            }
            var tileset=UnityEngine.Object.FindFirstObjectByType<CesiumForUnity.Cesium3DTileset>();
            if(SessionState.GetBool("StreamedFramesOnly",false) && !framesReady)
            {
                if(EditorApplication.timeSinceStartup-since<20 || tileset.ComputeLoadProgress()<99.9f)return;
                framesReady=true;SetTime(12);StartTrial();return;
            }
            if(siteIndex<sites.Length)
            {
                double elapsed=EditorApplication.timeSinceStartup-since;
                if(elapsed<15 || (tileset.ComputeLoadProgress()<99.9f && elapsed<60))return;
                float progress=tileset.ComputeLoadProgress();
                foreach(int hour in new[]{12,23}){SetTime(hour);Capture($"site-{siteIndex}-{hour}");}
                var details=player.transform.parent.GetComponent(typeof(FuchuWalkController).Assembly.GetType("FuchuStreamedWallSurfaces"));
                int count=(int)details.GetType().GetProperty("AppliedPrimitives").GetValue(details);
                string result=$"site={siteIndex}, load={progress:F2}%, detailed primitives={count}, wait={elapsed:F1}s\n";
                File.AppendAllText(Path.Combine(Folder,"Loading.txt"),result);Debug.Log(result);
                siteIndex++;if(siteIndex<sites.Length){PositionCamera();return;}
                SetTime(12);StartTrial();return;
            }
            if(Time.frameCount==lastFrame)return;
            lastFrame=Time.frameCount;
            frames++;
            if(frames<=60)return;
            samples.Add(Time.unscaledDeltaTime*1000.0);
            if(samples.Count<240)return;
            samples.Sort();double sum=0;foreach(double value in samples)sum+=value;
            string line=$"trial={trialIndex}, enabled={trialIndex%2==1}, frames=240, mean={sum/240:F3}ms, median={samples[120]:F3}ms, p95={samples[228]:F3}ms, allocated={UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong()}\n";
            File.AppendAllText(Path.Combine(Folder,"Frames.txt"),line);Debug.Log(line);
            trialIndex++;if(trialIndex<6){StartTrial();return;}
            Debug.Log("STREAMED QA COMPLETE");SessionState.SetBool("StreamedQA",false);EditorApplication.Exit(0);
        }
        catch(Exception e){Debug.LogException(e);SessionState.SetBool("StreamedQA",false);EditorApplication.Exit(1);}
    }
    private static void StartTrial(){player.transform.parent.GetComponent<FuchuStationSurfaces>().SetAppearanceEnabled(trialIndex%2==1);frames=0;samples.Clear();}
    private static void PositionCamera(){var p=sites[siteIndex];camera.transform.position=player.transform.parent.TransformPoint(new Vector3(p.x,90,p.y-100));camera.transform.LookAt(player.transform.parent.TransformPoint(new Vector3(p.x,0,p.y)));since=EditorApplication.timeSinceStartup;}
    private static void SetTime(int hour){var hud=player.GetComponent<FuchuWalkHud>();hud.GetType().GetField("gameMinutes",Flags).SetValue(hud,hour*60f);hud.GetType().GetField("timeSpeed",Flags).SetValue(hud,0f);hud.GetType().GetMethod("ApplyWorldLighting",Flags).Invoke(hud,null);var windows=UnityEngine.Object.FindFirstObjectByType<FuchuNightWindowLights>();windows?.GetType().GetMethod("Update",Flags).Invoke(windows,null);}
    private static void Capture(string name){var rt=new RenderTexture(1600,1000,24);camera.targetTexture=rt;camera.Render();camera.Render();var previous=RenderTexture.active;RenderTexture.active=rt;var image=new Texture2D(1600,1000,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,1600,1000),0,0);image.Apply();File.WriteAllBytes(Path.Combine(Folder,name+".png"),image.EncodeToPNG());RenderTexture.active=previous;camera.targetTexture=null;UnityEngine.Object.DestroyImmediate(image);UnityEngine.Object.DestroyImmediate(rt);}
}

[InitializeOnLoad]
public static class FuchuOrbValidation
{
    private static double started, moved;
    private static int phase;
    private static FuchuWalkController player;
    private static object effects;
    private static readonly BindingFlags F=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
    static FuchuOrbValidation(){EditorApplication.update+=Tick;}
    public static void Run(){SessionState.SetBool("OrbQA",true);EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");EditorApplication.isPlaying=true;}
    private static object Call(object o,string n,params object[] args)=>o.GetType().GetMethod(n,F).Invoke(o,args);
    private static object Get(object o,string n)=>o.GetType().GetField(n,F).GetValue(o);
    private static bool Nearby(string id){foreach(object source in (IEnumerable)Get(effects,"nearby"))if((string)Get(source,"Id")==id)return true;return false;}
    private static void Require(bool value,string message){if(!value)throw new Exception(message);}
    private static void Tick()
    {
        if(!SessionState.GetBool("OrbQA",false)||!EditorApplication.isPlaying)return;
        if(started==0)started=EditorApplication.timeSinceStartup;
        try
        {
            if(phase==0 && EditorApplication.timeSinceStartup-started>8)
            {
                player=UnityEngine.Object.FindFirstObjectByType<FuchuWalkController>();Call(player,"BeginRun");
                effects=player.GetComponent<FuchuBuildingEffects>();player.GetComponent<CharacterController>().enabled=false;
                player.transform.localPosition=new Vector3(180,5,-210);
                Call(effects,"Register","QA-near",new Vector2(185,-215),new Vector2(195,-205),0f,10000.0);
                Call(effects,"Register","QA-far",new Vector2(705,-215),new Vector2(715,-205),0f,100.0);
                Call(effects,"Capture","QA-near");phase=1;moved=EditorApplication.timeSinceStartup;
            }
            if(phase==1 && EditorApplication.timeSinceStartup-moved>4)
            {
                Require(Nearby("QA-near"),"Captured nearby building excluded");Require(!Nearby("QA-far"),"Far building included");
                CheckParticles();
                var type=effects.GetType();var count=type.GetMethod("OrbCountFor",BindingFlags.Static|BindingFlags.NonPublic);
                Require((int)count.Invoke(null,new object[]{10000.0})>(int)count.Invoke(null,new object[]{100.0}),"Effect quantity does not increase");
                Debug.Log("ORB QA near/captured and effect-density PASS; registered="+type.GetProperty("RegisteredBuildingCount",F).GetValue(effects)+", nearby="+type.GetProperty("VisibleBuildingCount",F).GetValue(effects));
                player.transform.localPosition=new Vector3(700,5,-210);phase=2;moved=EditorApplication.timeSinceStartup;
            }
            if(phase==2 && EditorApplication.timeSinceStartup-moved>4)
            {
                Require(!Nearby("QA-near"),"Old building retained after move");Require(Nearby("QA-far"),"New nearby building not activated");CheckParticles();
                Debug.Log("ORB QA movement/radius PASS");SessionState.SetBool("OrbQA",false);EditorApplication.Exit(0);
            }
        }
        catch(Exception e){Debug.LogException(e);SessionState.SetBool("OrbQA",false);EditorApplication.Exit(1);}
    }
    private static void CheckParticles()
    {
        var ps=(ParticleSystem)Get(effects,"particles");var values=new ParticleSystem.Particle[24000];int count=ps.GetParticles(values);
        Require(count>0,"No particles emitted");
        Vector3 viewer=player.transform.localPosition;
        for(int i=0;i<count;i++)
        {
            if(values[i].remainingLifetime<=0)continue;
            Vector3 p=player.transform.parent.InverseTransformPoint(values[i].position);
            Require(new Vector2(p.x-viewer.x,p.z-viewer.z).sqrMagnitude<=300.1f*300.1f,"Particle outside radius");
        }
        Debug.Log("ORB QA live particles="+count);
    }
}

[InitializeOnLoad]
public static class FuchuFeedbackValidation
{
    private static double started, since;
    private static int phase, before;
    private static FuchuWalkController player;
    private static FuchuGameFeedback feedback;
    private static Camera camera;
    private static readonly BindingFlags F=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    private static string Folder=>Path.GetFullPath(Path.Combine(Application.dataPath,"../FeedbackQA"));
    static FuchuFeedbackValidation(){EditorApplication.update+=Tick;}
    public static void Run(){SessionState.SetBool("FeedbackQA",true);EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");EditorApplication.isPlaying=true;}
    private static object Call(object o,string n,params object[] args)=>o.GetType().GetMethod(n,F).Invoke(o,args);
    private static object Get(object o,string n)=>o.GetType().GetField(n,F).GetValue(o);
    private static void Require(bool value,string message){if(!value)throw new Exception(message);}
    private static void Tick()
    {
        if(!SessionState.GetBool("FeedbackQA",false)||!EditorApplication.isPlaying)return;
        if(started==0)started=EditorApplication.timeSinceStartup;
        try
        {
            if(phase==0 && EditorApplication.timeSinceStartup-started>5)
            {
                player=UnityEngine.Object.FindFirstObjectByType<FuchuWalkController>();feedback=player.GetComponent<FuchuGameFeedback>();Require(feedback!=null,"Missing feedback");
                Call(player,"BeginRun");player.GetComponent<CharacterController>().enabled=false;
                var boundary=player.transform.parent.Find("FuchuWalkCircularBoundary_1km");
                var wall=(GameObject)Get(feedback,"wall");var mesh=(Mesh)Get(feedback,"wallMesh");
                Require(wall!=null && wall.GetComponent<Collider>()==null,"Boundary visual changed collision");
                Require(boundary.GetComponentsInChildren<BoxCollider>().Length==64 && mesh.vertexCount==256,"Boundary segment mismatch");
                var segment=boundary.GetChild(0);var box=segment.GetComponent<BoxCollider>();
                Vector3 expected=segment.TransformPoint(box.center+new Vector3(-box.size.x*.5f,-box.size.y*.5f,-box.size.z*.5f));
                Require(Vector3.Distance(wall.transform.TransformPoint(mesh.vertices[0]),expected)<.01f,"Wall not aligned to collision");
                camera=new GameObject("Feedback QA camera").AddComponent<Camera>();camera.CopyFrom(Camera.main);camera.enabled=false;
                camera.transform.position=segment.TransformPoint(new Vector3(0,3,-12));camera.transform.rotation=Quaternion.LookRotation(segment.forward*.45f+segment.right*.89f,segment.up);
                player.transform.position=camera.transform.position-camera.transform.forward*8f;
                Directory.CreateDirectory(Folder);
                var clips=(AudioClip[])Get(feedback,"clips");
                foreach(var clip in clips)
                {
                    var values=new float[clip.samples];Require(clip.GetData(values,0),"Cannot read clip");float peak=0;foreach(float v in values)peak=Mathf.Max(peak,Mathf.Abs(v));
                    Require(peak>.01f && peak<1,"Invalid/empty sound clip");WriteWave(clip,values);
                }
                Debug.Log("FEEDBACK QA wall alignment/collision and 6 audio clips PASS");
                phase=1;since=EditorApplication.timeSinceStartup;
            }
            if(phase==1 && EditorApplication.timeSinceStartup-since>6)
            {
                SetTime(12);Capture("boundary-day");SetTime(23);Capture("boundary-night");
                var shader=Resources.Load<Shader>("FuchuBoundaryLight");foreach(var message in ShaderUtil.GetShaderMessages(shader))if(message.severity==UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error)throw new Exception(message.message);
                before=feedback.PlayedCount;
                var markers=player.GetType().GetProperty("FlagMarkers",F).GetValue(player);Call(markers,"Place",player.transform.localPosition);
                Call(player,"RecoverStamina",.1);Call(player,"HitResident");
                var battle=player.GetType().GetProperty("Battle",F).GetValue(player);var participants=((IEnumerable)battle.GetType().GetProperty("Players",F).GetValue(battle)).GetEnumerator();participants.MoveNext();
                object territory=Get(participants.Current,"Territory");
                Call(territory,"CompleteNpcLoop",new List<Vector2>{new Vector2(170,-220),new Vector2(190,-220),new Vector2(190,-200),new Vector2(170,-200),new Vector2(170,-220)});
                phase=2;since=EditorApplication.timeSinceStartup;
            }
            if(phase==2 && EditorApplication.timeSinceStartup-since>2)
            {
                Require(feedback.PlayedCount>=before+4,"Gameplay sound hooks did not fire");Debug.Log("FEEDBACK QA marker/pickup/hit/claim sound hooks PASS");
                before=feedback.PlayedCount;Call(player,"FinishRun");phase=3;since=EditorApplication.timeSinceStartup;
            }
            if(phase==3 && EditorApplication.timeSinceStartup-since>1)
            {
                Require(feedback.PlayedCount>before,"Finish sound missing");Debug.Log("FEEDBACK QA finish PASS; source calls="+feedback.PlayedCount+", listeners="+UnityEngine.Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Length);
                SessionState.SetBool("FeedbackQA",false);EditorApplication.Exit(0);
            }
        }
        catch(Exception e){Debug.LogException(e);SessionState.SetBool("FeedbackQA",false);EditorApplication.Exit(1);}
    }
    private static void SetTime(float hour){var hud=player.GetComponent<FuchuWalkHud>();hud.GetType().GetField("gameMinutes",F).SetValue(hud,hour*60);hud.GetType().GetField("timeSpeed",F).SetValue(hud,0f);Call(hud,"ApplyWorldLighting");}
    private static void Capture(string name){var rt=new RenderTexture(1280,800,24);camera.targetTexture=rt;camera.Render();camera.Render();var old=RenderTexture.active;RenderTexture.active=rt;var image=new Texture2D(1280,800,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,1280,800),0,0);image.Apply();File.WriteAllBytes(Path.Combine(Folder,name+".png"),image.EncodeToPNG());RenderTexture.active=old;camera.targetTexture=null;UnityEngine.Object.DestroyImmediate(image);UnityEngine.Object.DestroyImmediate(rt);}
    private static void WriteWave(AudioClip clip,float[] values)
    {
        using(var writer=new BinaryWriter(File.Create(Path.Combine(Folder,clip.name+".wav"))))
        {
            writer.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));writer.Write(36+values.Length*2);writer.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));writer.Write(16);writer.Write((short)1);writer.Write((short)1);writer.Write(clip.frequency);writer.Write(clip.frequency*2);writer.Write((short)2);writer.Write((short)16);writer.Write(System.Text.Encoding.ASCII.GetBytes("data"));writer.Write(values.Length*2);foreach(float value in values)writer.Write((short)(Mathf.Clamp(value,-1,1)*32767));
        }
    }
}

[InitializeOnLoad]
public static class FuchuDiagnosticsValidation
{
    private static double started, since;
    private static int phase;
    private static readonly BindingFlags F=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    private static string firstLog;
    static FuchuDiagnosticsValidation(){EditorApplication.update+=Tick;}
    public static void Run(){SessionState.SetBool("DiagnosticsQA",true);EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");EditorApplication.isPlaying=true;}
    private static object Call(object o,string n,params object[] args)=>o.GetType().GetMethod(n,F).Invoke(o,args);
    private static object Get(object o,string n)=>o.GetType().GetField(n,F).GetValue(o);
    private static void Set(object o,string n,object value)=>o.GetType().GetField(n,F).SetValue(o,value);
    private static void Require(bool ok,string message){if(!ok)throw new Exception(message);}
    private static void Tick()
    {
        if(!SessionState.GetBool("DiagnosticsQA",false)||!EditorApplication.isPlaying)return;
        if(started==0)started=EditorApplication.timeSinceStartup;
        try
        {
            if(phase==0 && EditorApplication.timeSinceStartup-started>7)
            {
                FuchuDiagnostics.SetEnabled(true,false);firstLog=FuchuDiagnostics.LogPath;
                var player=UnityEngine.Object.FindFirstObjectByType<FuchuWalkController>();Call(player,"BeginRun");
                var assembly=typeof(FuchuWalkController).Assembly;
                var catalogType=assembly.GetType("FuchuOnlineBuildingCatalog");var stateType=assembly.GetType("FuchuOnlineTerritoryState");
                Vector2 center=(Vector2)Get(player.GetComponent<FuchuBuildingEffects>(),"center");
                var catalog=Activator.CreateInstance(catalogType,F,null,new object[]{center},null);
                var state=Activator.CreateInstance(stateType,F,null,new object[]{catalog,center,(uint)123},null);
                Call(state,"Bind",0,(ulong)0,false);Set(state,"MatchStarted",true);
                var participants=(Array)Get(state,"Players");var owner=participants.GetValue(0);var trail=(List<Vector2>)Get(owner,"Trail");
                for(int i=0;i<2048;i++)Call(state,"Record",0,center+new Vector2(i%64*.5f,i/64*.5f),false,false);
                Require(trail.Count==2048,"Failed to reach trail cap");uint generation=(uint)Get(owner,"TrailGeneration");
                Call(state,"Record",0,center+new Vector2(40,20),false,false);
                Require(trail.Count==2049 && (uint)Get(owner,"TrailGeneration")==generation,"Former point limit lost trail");
                Debug.Log("DIAGNOSTICS QA: former 2048-point cap preserves trace (2048 -> 2049)");

                var connection=player.GetComponent<FuchuOnlineConnection>();Call(connection,"CreateNetworkManager",new object[]{null});
                var network=(Unity.Netcode.NetworkManager)Get(connection,"network");
                network.GetComponent<Unity.Netcode.Transports.UTP.UnityTransport>().SetConnectionData("127.0.0.1",30786,"127.0.0.1");
                Require(network.StartHost(),"Local test host failed");
                var sync=Get(connection,"territorySync");sync.GetType().GetProperty("State",F).SetValue(sync,state);
                trail.Clear();trail.Add(center);trail.Add(center+Vector2.right);
                var poseType=connection.GetType().GetNestedType("PeerPose",BindingFlags.NonPublic);var pose=Activator.CreateInstance(poseType,true);
                Set(pose,"Slot",(byte)0);Set(pose,"Sequence",(uint)1);Set(pose,"HasRecord",true);
                Set(pose,"LastRecord",Time.realtimeSinceStartupAsDouble-2.5);Set(pose,"LastPosition",new Vector3(center.x+1,0,center.y));
                Call(connection,"RecordHostPosition",pose,new Vector3(center.x+1,0,center.y),false);
                Require(trail.Count==2,"Stationary gap lost trail");
                Debug.Log("DIAGNOSTICS QA: actual host preserves trace across stationary 2.5s gap");
                FuchuDiagnostics.MarkIncident();Debug.LogWarning("DIAGNOSTICS QA warning capture sample");
                System.Threading.Thread.Sleep(250);phase=1;since=EditorApplication.timeSinceStartup;
            }
            if(phase==1 && EditorApplication.timeSinceStartup-since>2)
            {
                FuchuDiagnostics.SetEnabled(false,false);
                string text=File.ReadAllText(firstLog);
                Require(text.Contains("session-start") && text.Contains("incident") && text.Contains("unity-Warning"),"Required diagnostic evidence missing");
                string folder=Path.GetFullPath(Path.Combine(Application.dataPath,"../DiagnosticsQA"));Directory.CreateDirectory(folder);
                File.Copy(firstLog,Path.Combine(folder,"Reproduction.jsonl"),true);
                FuchuDiagnostics.SetEnabled(true,false);string capPath=FuchuDiagnostics.LogPath;
                string payload=new string('x',6000);for(int i=0;i<1500;i++)FuchuDiagnostics.Record("size-test",payload);
                Require(FuchuDiagnostics.Status.Contains("8MB") && new FileInfo(capPath).Length<=8*1024*1024+128,"Log size cap failed");
                FuchuDiagnostics.SetEnabled(false,false);
                Require(!FuchuDiagnostics.IsEnabled,"Debug mode did not disable");
                File.WriteAllText(Path.Combine(folder,"Verification.txt"),"PASS: trace retention across former cap and gap, incident marker, warning capture, JSONL saved, 8MiB per-session cap, enable/disable.\nframe-spike captured="+text.Contains("frame-spike")+"\n");
                Debug.Log("DIAGNOSTICS QA PASS: evidence file and bounded debug mode; frame-spike="+text.Contains("frame-spike"));
                SessionState.SetBool("DiagnosticsQA",false);EditorApplication.Exit(0);
            }
        }
        catch(Exception e){Debug.LogException(e);FuchuDiagnostics.SetEnabled(false,false);SessionState.SetBool("DiagnosticsQA",false);EditorApplication.Exit(1);}
    }
}

[InitializeOnLoad]
public static class FuchuTrailFixValidation
{
    private static double started;
    private static readonly BindingFlags F=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    private static readonly List<string> results=new List<string>();
    static FuchuTrailFixValidation(){EditorApplication.update+=Tick;}
    public static void Run(){SessionState.SetBool("TrailFixQA",true);EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");EditorApplication.isPlaying=true;}
    private static object Call(object o,string n,params object[] args)=>o.GetType().GetMethod(n,F).Invoke(o,args);
    private static object Get(object o,string n)=>o.GetType().GetField(n,F).GetValue(o);
    private static void Set(object o,string n,object v)=>o.GetType().GetField(n,F).SetValue(o,v);
    private static void Require(bool ok,string message){if(!ok)throw new Exception(message);}
    private static object Participant(object state,int slot=0)=>((Array)Get(state,"Players")).GetValue(slot);
    private static List<Vector2> Trail(object state,int slot=0)=>(List<Vector2>)Get(Participant(state,slot),"Trail");
    private static object NewState(Type type,object catalog,Vector2 center)
    {
        var state=Activator.CreateInstance(type,F,null,new object[]{catalog,center,(uint)123},null);
        Call(state,"Bind",0,(ulong)0,false);Call(state,"StartMatch",0.0);Call(state,"TickMatch",3.0);
        return state;
    }
    private static void Pass(string value){results.Add(value);Debug.Log("TRAIL FIX QA PASS: "+value);}
    private static void Tick()
    {
        if(!SessionState.GetBool("TrailFixQA",false)||!EditorApplication.isPlaying)return;
        if(started==0)started=EditorApplication.timeSinceStartup;
        if(EditorApplication.timeSinceStartup-started<7)return;
        SessionState.SetBool("TrailFixQA",false);
        try
        {
            FuchuDiagnostics.SetEnabled(true,false);
            var player=UnityEngine.Object.FindFirstObjectByType<FuchuWalkController>();Call(player,"BeginRun");
            Vector2 center=(Vector2)Get(player.GetComponent<FuchuBuildingEffects>(),"center");
            var assembly=typeof(FuchuWalkController).Assembly;var stateType=assembly.GetType("FuchuOnlineTerritoryState");
            var catalog=Activator.CreateInstance(assembly.GetType("FuchuOnlineBuildingCatalog"),F,null,new object[]{center},null);
            object state=NewState(stateType,catalog,center);
            uint generation=(uint)Get(Participant(state),"TrailGeneration");
            for(int i=0;i<3000;i++)Call(state,"Record",0,center+new Vector2(i%100*.5f,i/100*.5f),false,false);
            Require(Trail(state).Count==3000 && (uint)Get(Participant(state),"TrailGeneration")==generation,"Old cap still clears trail");
            var replica=NewState(stateType,catalog,center);
            foreach(object step in (IEnumerable)Get(state,"TrailEvents"))Call(replica,"ApplyTrail",step);
            Require(Trail(replica).Count==3000 && Trail(replica)[0]==Trail(state)[0] && Trail(replica)[2999]==Trail(state)[2999],"Long delta replication differs");
            Call(state,"InitializeRecoveryItems",new List<Vector3>{new Vector3(center.x+900,0,center.y+900)});
            Set(Participant(state),"CorrectionPreservesTrail",true);
            byte[] packed=(byte[])Call(state,"Serialize");
            var restored=stateType.GetMethod("Deserialize",F|BindingFlags.Static).Invoke(null,new object[]{packed,catalog,center});
            Require(Trail(restored).Count==3000 && (bool)Get(Participant(restored),"CorrectionPreservesTrail"),"Snapshot lost long trail or preserve flag");
            Pass("3000 points retained; delta replica and snapshot preserve endpoints and correction flag");

            object loop=NewState(stateType,catalog,center);int peak=0;
            Vector2[] corners={center+new Vector2(-200,-100),center+new Vector2(200,-100),center+new Vector2(200,100),center+new Vector2(-200,100),center+new Vector2(-200,-100)};
            Call(loop,"Record",0,corners[0],false,true);
            for(int edge=0;edge<4;edge++)
            {
                int steps=Mathf.RoundToInt(Vector2.Distance(corners[edge],corners[edge+1])/.5f);
                for(int i=1;i<=steps;i++){Call(loop,"Record",0,Vector2.Lerp(corners[edge],corners[edge+1],(float)i/steps),false,true);peak=Mathf.Max(peak,Trail(loop).Count);}
            }
            object shape=Get(Participant(loop),"Shape");double area=(double)shape.GetType().GetProperty("ClaimedSquareMeters").GetValue(shape);
            Require(peak>2048 && area>79900,"Long loop did not claim area after crossing old cap");
            Pass("2400-sample rectangle claims "+area+" square metres; peak open points="+peak);

            object full=NewState(stateType,catalog,center);int limit=(int)stateType.GetField("MaxTrailPoints",BindingFlags.Static|F).GetValue(null);
            for(int slot=0;slot<5;slot++)
            {
                if(slot>0)Call(full,"Bind",slot,(ulong)slot,false);
                for(int i=0;i<limit;i++)Trail(full,slot).Add(center+new Vector2(i%256*.3f,i/256*.3f));
            }
            uint g=(uint)Get(Participant(full),"TrailGeneration");Call(full,"Record",0,center+new Vector2(200,200),false,false);
            Require(Trail(full).Count==limit && (uint)Get(Participant(full),"TrailGeneration")==g,"Safety cap erased existing data");
            Call(full,"InitializeRecoveryItems",new List<Vector3>{new Vector3(center.x+900,0,center.y+900)});
            byte[] large=(byte[])Call(full,"Serialize");
            var fullReplica=stateType.GetMethod("Deserialize",F|BindingFlags.Static).Invoke(null,new object[]{large,catalog,center});
            for(int slot=0;slot<5;slot++)Require(Trail(fullReplica,slot).Count==limit,"Full snapshot truncated a player");
            Pass("Safety cap preserves all points; five-player "+limit+"-point snapshot roundtrip, bytes="+large.Length);

            var connection=player.GetComponent<FuchuOnlineConnection>();Call(connection,"CreateNetworkManager",new object[]{null});
            var network=(Unity.Netcode.NetworkManager)Get(connection,"network");network.GetComponent<Unity.Netcode.Transports.UTP.UnityTransport>().SetConnectionData("127.0.0.1",30787,"127.0.0.1");Require(network.StartHost(),"Local host failed");
            var sync=Get(connection,"territorySync");object live=NewState(stateType,catalog,center);sync.GetType().GetProperty("State",F).SetValue(sync,live);
            Trail(live).Add(center-Vector2.right);Trail(live).Add(center);
            var pose=Activator.CreateInstance(connection.GetType().GetNestedType("PeerPose",BindingFlags.NonPublic),true);
            Set(pose,"Slot",(byte)0);Set(pose,"Sequence",(uint)1);Set(pose,"HasRecord",true);Set(pose,"LastRecord",Time.realtimeSinceStartupAsDouble-.0241);Set(pose,"LastPosition",new Vector3(center.x,0,center.y));
            g=(uint)Get(Participant(live),"TrailGeneration");
            Vector3 reported=new Vector3(center.x+.403f,0,center.y+1.837f);
            Require((bool)Call(connection,"RecordHostPosition",pose,reported,false),"Recorded incident sample rejected");
            Require(Trail(live).Count==3 && (uint)Get(Participant(live),"TrailGeneration")==g,"Incident sample cleared trail");
            Pass("Actual host accepts incident-equivalent 1.88m / 24.1ms without clearing existing points");
            Require(!(bool)Call(connection,"RecordHostPosition",pose,reported+Vector3.right*500,false),"Implausible warp accepted");
            Require(Trail(live).Count==3 && (uint)Get(Participant(live),"TrailGeneration")==g,"Rejected warp erased trail");
            object growth=Participant(live);Require((bool)Get(growth,"CorrectionPreservesTrail"),"Correction not marked preserve");
            uint epoch=(uint)Get(connection,"localResetEpoch");Call(player,"ApplyOnlineGrowth",growth);
            Require((uint)Get(connection,"localResetEpoch")==epoch,"Client correction requested a trail reset");
            Set(pose,"LastRecord",Time.realtimeSinceStartupAsDouble-2.5);
            Call(connection,"RecordHostPosition",pose,reported,false);
            Require(Trail(live).Count==3 && (uint)Get(Participant(live),"TrailGeneration")==g,"Stationary gap erased trail");
            Require((bool)Call(connection,"RecordHostPosition",pose,reported+Vector3.right,false),"Valid movement failed after correction");
            Require(Trail(live).Count==4,"Trail did not resume after correction");
            Pass("500m warp rejected; position correction preserves client reset epoch and authority trail; 2.5s stationary gap and resumed movement retain history");
            Set(pose,"HasRecord",false);Call(connection,"RecordHostPosition",pose,reported+Vector3.right*100,false);
            Require(Trail(live).Count==1 && (uint)Get(Participant(live),"TrailGeneration")>g,"Explicit reset no longer starts a new trail");
            Pass("Explicit reset/teleport still starts a new trail");
            string folder=Path.GetFullPath(Path.Combine(Application.dataPath,"../TrailFixQA"));Directory.CreateDirectory(folder);
            FuchuDiagnostics.MarkIncident();FuchuDiagnostics.Flush();string log=FuchuDiagnostics.LogPath;FuchuDiagnostics.SetEnabled(false,false);
            File.Copy(log,Path.Combine(folder,"Validation.jsonl"),true);File.WriteAllLines(Path.Combine(folder,"Verification.txt"),results);
            EditorApplication.Exit(0);
        }
        catch(Exception e){Debug.LogException(e);FuchuDiagnostics.SetEnabled(false,false);EditorApplication.Exit(1);}
    }
}
