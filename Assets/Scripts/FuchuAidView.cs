using UnityEngine;

public sealed class FuchuAidView : MonoBehaviour
{
    private FuchuWalkController player;
    private readonly MeshRenderer[] rings = new MeshRenderer[FuchuBattleMatch.PlayerCount];
    private readonly Material[] materials = new Material[FuchuAid.Names.Length];
    private Mesh mesh;
    private float warnUntil;
    private FuchuMawariCompanion companion;
    private GUIStyle title, caption, speech;

    internal void Initialize(FuchuWalkController owner) => player = owner;
    internal void Warn() => warnUntil = Time.unscaledTime + 2.5f;

    private void LateUpdate()
    {
        if (player == null) return;
        bool online = player.IsOnlineExploration;
        bool playing = player.IsPlaying && (!online || player.Online.MatchPlaying);
        int local = online ? player.Online.LocalSlot : 0;
        if (!playing) warnUntil = 0;
        for (int i=0;i<rings.Length;i++)
        {
            AidKind kind = !playing ? AidKind.None :
                online ? player.Online.DisplayState.Aids[i].Effect : player.Battle.Aids[i].Effect;
            Transform target = kind == AidKind.None ? null : i == local ? transform :
                online ? player.Online.MapCharacter(i) : player.Battle.Players[i].Character;
            if (target == null)
            {
                if (rings[i] != null) rings[i].enabled = false;
                continue;
            }
            if (rings[i] == null)
            {
                if (mesh == null) mesh = MakeRing();
                var go = new GameObject("Aid Aura");
                go.transform.SetParent(transform.parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                rings[i] = go.AddComponent<MeshRenderer>();
                rings[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            int index = (int)kind;
            if (materials[index] == null)
                materials[index] = new Material(Resources.Load<Shader>("FuchuAidAura")) { color=FuchuAid.Colors[index] };
            rings[i].sharedMaterial = materials[index];
            rings[i].enabled = true;
            rings[i].transform.position = target.position + target.up*.035f;
        }
    }

    private static Mesh MakeRing()
    {
        const int n=48;
        var vertices=new Vector3[(n+1)*2];
        var uv=new Vector2[vertices.Length];
        var indices=new int[n*6];
        for (int i=0;i<=n;i++)
        {
            float u=i/(float)n, a=u*Mathf.PI*2;
            int k=i*2;
            vertices[k]=new Vector3(Mathf.Sin(a)*.66f,0,Mathf.Cos(a)*.66f);
            vertices[k+1]=vertices[k]+Vector3.up*1.85f;
            uv[k]=new Vector2(u,0); uv[k+1]=new Vector2(u,1);
            if(i==n) break;
            int t=i*6;
            indices[t]=k; indices[t+1]=k+2; indices[t+2]=k+1;
            indices[t+3]=k+2; indices[t+4]=k+3; indices[t+5]=k+1;
        }
        return new Mesh {name="Rising aid aura",vertices=vertices,uv=uv,triangles=indices};
    }

    private static void Fill(Rect rect, Color tint)
    {
        GUI.color=tint; GUI.DrawTexture(rect,Texture2D.whiteTexture); GUI.color=Color.white;
    }
    internal void DrawSlot()
    {
        if (Event.current.type != EventType.Repaint || !player.IsPlaying ||
            (player.IsOnlineExploration && !player.Online.MatchPlaying)) return;
        var aid=player.LocalAid;
        if (aid == null) return;
        title ??= new GUIStyle(GUI.skin.label){fontSize=16,fontStyle=FontStyle.Bold,alignment=TextAnchor.MiddleCenter};
        caption ??= new GUIStyle(title){fontSize=12,fontStyle=FontStyle.Normal};
        title.normal.textColor=caption.normal.textColor=Color.white;
        Color previous=GUI.color;
        float x=Screen.width*.5f-106;
        Color panel=new Color(.025f,.065f,.105f,.92f);
        Color tint=FuchuAid.Colors[(int)aid.Held];
        Fill(new Rect(x,14,212,54),panel);
        Fill(new Rect(x,14,212,3),Color.Lerp(tint,Color.white,.18f));
        Fill(new Rect(x+10,26,31,31),new Color(.26f,.34f,.42f));
        GUI.Label(new Rect(x+10,26,31,31),"F",title);
        GUI.Label(new Rect(x+43,18,164,28),aid.Held==AidKind.None?"お助けアイテム":FuchuAid.Names[(int)aid.Held],title);
        GUI.Label(new Rect(x+43,43,164,20),aid.Held==AidKind.None?"空き  0 / 1":"使用  スタミナ10%消費",caption);
        if (aid.Effect != AidKind.None)
        {
            Fill(new Rect(x,71,212,25),panel);
            Fill(new Rect(x,94,212*aid.Remaining/FuchuAid.Duration,3),Color.Lerp(FuchuAid.Colors[(int)aid.Effect],Color.white,.2f));
            GUI.Label(new Rect(x,71,212,22),$"{FuchuAid.Names[(int)aid.Effect]}    残り {aid.Remaining:F1} 秒",caption);
        }
        if (Time.unscaledTime < warnUntil)
        {
            if (companion == null) companion=GetComponentInChildren<FuchuMawariCompanion>();
            var cam=Camera.main;
            var point=cam != null && companion != null ? cam.WorldToScreenPoint(companion.transform.position) :
                new Vector3(Screen.width*.55f,Screen.height*.5f,1);
            speech ??= new GUIStyle(title){fontSize=14};
            speech.normal.textColor=Color.black;
            float left=Mathf.Clamp(point.x-126,4,Mathf.Max(4,Screen.width-256));
            float top=Mathf.Clamp(Screen.height-point.y-86,102,Mathf.Max(102,Screen.height-48));
            var box=new Rect(left,top,252,38);
            Fill(box,Color.white);
            for (int k=0;k<9;k++)Fill(new Rect(Mathf.Clamp(point.x,left+10,left+242)-9+k,top+38+k,18-2*k,1),Color.white);
            GUI.Label(box,"スタミナが足りないみたいダヨ！",speech);
        }
        GUI.color=previous;
    }
    private void OnDestroy()
    {
        foreach (var ring in rings) if (ring != null) Destroy(ring.gameObject);
        foreach (var material in materials) if (material != null) Destroy(material);
        if (mesh != null) Destroy(mesh);
    }
}
