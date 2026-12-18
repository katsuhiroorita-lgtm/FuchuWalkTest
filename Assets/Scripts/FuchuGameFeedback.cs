using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Local visual/audio feedback only. Does not change collision or match authority.</summary>
public sealed class FuchuGameFeedback : MonoBehaviour
{
    public enum Cue { Start, Claim, Pickup, Marker, Hit, Finish }
    private FuchuWalkController player;
    private AudioSource audioSource;
    private readonly AudioClip[] clips=new AudioClip[6];
    private readonly float[] lastPlayed={-10,-10,-10,-10,-10,-10};
    private GameObject wall;
    private Material wallMaterial;
    private Mesh wallMesh;
    private bool wasPlaying;
    private double coverage;
    public int PlayedCount { get; private set; }
    private void Awake()
    {
        player=GetComponent<FuchuWalkController>();
        audioSource=gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake=false;audioSource.spatialBlend=0;audioSource.volume=.35f;
        float[] starts={660,523,1046,880,150,784};
        float[] ends={880,1046,1568,660,70,392};
        for(int i=0;i<clips.Length;i++)clips[i]=CreateTone((Cue)i,starts[i],ends[i],i==5?.42f:.2f);
        BuildWall();
    }
    private static AudioClip CreateTone(Cue cue,float from,float to,float duration)
    {
        const int rate=22050;
        var samples=new float[Mathf.CeilToInt(rate*duration)];
        double phase=0;
        for(int i=0;i<samples.Length;i++)
        {
            float t=(float)i/rate;
            phase+=2*System.Math.PI*Mathf.Lerp(from,to,t/duration)/rate;
            float envelope=Mathf.Min(1,t/.01f)*Mathf.Pow(1-t/duration,2);
            samples[i]=(float)(System.Math.Sin(phase)+.15*System.Math.Sin(phase*2))*.18f*envelope;
        }
        var clip=AudioClip.Create("Fuchu SE "+cue,samples.Length,1,rate,false);clip.SetData(samples,0);return clip;
    }
    public void Play(Cue cue)
    {
        int index=(int)cue;
        if(audioSource==null || Time.unscaledTime-lastPlayed[index]<.12f)return;
        lastPlayed[index]=Time.unscaledTime;
        audioSource.PlayOneShot(clips[index]);PlayedCount++;
    }
    private void LateUpdate()
    {
        if(player==null)return;
        bool playing=player.IsPlaying;
        if(playing && !wasPlaying)Play(Cue.Start);
        else if(!playing && wasPlaying && player.RunFinished)Play(Cue.Finish);
        else if(playing && wasPlaying)
        {
            if(player.TerritoryCoverage>coverage+1e-10)Play(Cue.Claim);
        }
        coverage=player.TerritoryCoverage;wasPlaying=playing;
    }
    private void BuildWall()
    {
        Transform root=transform.parent;
        Transform boundary=root!=null?root.Find("FuchuWalkCircularBoundary_1km"):null;
        Shader shader=Resources.Load<Shader>("FuchuBoundaryLight");
        if(boundary==null || shader==null)return;
        var vertices=new System.Collections.Generic.List<Vector3>();
        var triangles=new System.Collections.Generic.List<int>();
        foreach(Transform segment in boundary)
        {
            if(!segment.TryGetComponent(out BoxCollider box))continue;
            int offset=vertices.Count;
            float x=box.size.x*.5f,y=box.size.y*.5f,z=-box.size.z*.5f;
            foreach(Vector3 point in new[]{new Vector3(-x,-y,z),new Vector3(x,-y,z),new Vector3(x,y,z),new Vector3(-x,y,z)})
                vertices.Add(root.InverseTransformPoint(segment.TransformPoint(box.center+point)));
            foreach(int index in new[]{0,1,2,0,2,3})triangles.Add(offset+index);
        }
        wallMesh=new Mesh{name="Playable boundary light"};wallMesh.SetVertices(vertices);wallMesh.SetTriangles(triangles,0);wallMesh.RecalculateBounds();
        wall=new GameObject("Playable Boundary Light Wall");wall.transform.SetParent(root,false);
        wall.AddComponent<MeshFilter>().sharedMesh=wallMesh;
        var renderer=wall.AddComponent<MeshRenderer>();wallMaterial=new Material(shader);renderer.sharedMaterial=wallMaterial;
        renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;
    }
    private void OnDestroy(){if(wall!=null)Destroy(wall);if(wallMesh!=null)Destroy(wallMesh);if(wallMaterial!=null)Destroy(wallMaterial);if(audioSource!=null)Destroy(audioSource);foreach(var clip in clips)if(clip!=null)Destroy(clip);}
}
