using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

// Eight reusable meshes, one material. Contact bounds are independent of the decorative geometry.
internal sealed class FuchuPickupModels
{
    private readonly Dictionary<int, Mesh> meshes = new Dictionary<int, Mesh>();
    private Material material;
    internal GameObject Create(int index, Transform parent)
    {
        var kind = FuchuAid.Kind(index);
        float size = FuchuAid.Size(index);
        int key = kind != AidKind.None ? (int)kind : size < .5f ? -1 : size < 1 ? -2 : -3;
        if (!meshes.TryGetValue(key, out Mesh mesh))
        {
            var shape = new Shape();
            if (kind == AidKind.None) shape.Bottle(-key);
            else shape.Memory(FuchuAid.Colors[key]);
            mesh = shape.Build();
            meshes.Add(key, mesh);
        }
        if (material == null) material = new Material(Resources.Load<Shader>("FuchuPickup"));
        var go = new GameObject(kind == AidKind.None ? $"Potion {-key}" : "Memory " + kind);
        go.transform.SetParent(parent, false);
        go.transform.localScale = Vector3.one * size;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        return go;
    }

    internal void Dispose()
    {
        foreach (var mesh in meshes.Values) Object.Destroy(mesh);
        if (material != null) Object.Destroy(material);
    }

    private sealed class Shape
    {
        private readonly List<Vector3> points = new List<Vector3>();
        private readonly List<Color32> colors = new List<Color32>();
        private readonly List<int> indices = new List<int>();
        private static readonly Color Gold = new Color32(255,195,63,255);
        private static readonly Color Dark = new Color32(24,26,42,255);
        private void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color tint)
        {
            int i = points.Count;
            points.Add(a); points.Add(b); points.Add(c); points.Add(d);
            for (int k=0;k<4;k++) colors.Add(tint);
            indices.Add(i); indices.Add(i+1); indices.Add(i+2);
            indices.Add(i); indices.Add(i+2); indices.Add(i+3);
        }
        private void Box(Vector3 center, Vector3 size, Color tint)
        {
            for (int axis=0;axis<3;axis++)
            {
                var a=Vector3.zero; var b=Vector3.zero; var c=Vector3.zero;
                a[axis]=size[axis]*.5f;
                b[(axis+1)%3]=size[(axis+1)%3]*.5f;
                c[(axis+2)%3]=size[(axis+2)%3]*.5f;
                Vector3 p=center+a, q=center-a;
                Quad(p-b-c,p+b-c,p+b+c,p-b+c,tint);
                Quad(q-b+c,q+b+c,q+b-c,q-b-c,tint);
            }
        }
        internal void Memory(Color tint)
        {
            Box(Vector3.zero,new Vector3(1.18f,.45f,.072f),tint);
            Box(new Vector3(0,.204f,0),new Vector3(1.18f,.035f,.08f),Color.Lerp(tint,Color.white,.5f));
            for(int i=0;i<6;i++)
            {
                float x=(i-2.5f)*.185f;
                Box(new Vector3(x,.012f,0),new Vector3(.145f,.223f,.105f),Dark);
                Box(new Vector3(x,.075f,0),new Vector3(.087f,.018f,.108f),Color.Lerp(tint,Color.white,.35f));
            }
            for(int i=0;i<21;i++)
                if(i!=8)Box(new Vector3((i-10)*.053f,-.205f,0),new Vector3(.038f,.085f,.08f),Gold);
        }
        private void Ring(float y, float r, float top, float radius, Color tint)
        {
            for(int i=0;i<16;i++)
            {
                float a=i*Mathf.PI/8, b=(i+1)*Mathf.PI/8;
                var u=new Vector3(Mathf.Sin(a),0,Mathf.Cos(a));
                var v=new Vector3(Mathf.Sin(b),0,Mathf.Cos(b));
                Quad(u*r+Vector3.up*y,v*r+Vector3.up*y,v*radius+Vector3.up*top,u*radius+Vector3.up*top,tint);
            }
        }
        internal void Bottle(int grade)
        {
            float r=.239f+grade*.043f;
            Color fluid=new Color32(20,214,125,255), glass=new Color32(148,245,241,255);
            Ring(-.5f,0,-.5f,r*.7f,glass);
            Ring(-.5f,r*.7f,-.42f,r,glass);
            Ring(-.42f,r,.015f,r,fluid);
            Ring(.015f,r,.105f,r*.90f,new Color32(91,255,161,255));
            Ring(.105f,r*.90f,.245f,.13f,glass);
            Ring(.245f,.13f,.315f,.13f,glass);
            Ring(.315f,.13f,.32f,.18f,Gold);
            Ring(.32f,.18f,.395f,.18f,Gold);
            Ring(.395f,.18f,.395f,.126f,Gold);
            Ring(.395f,.126f,.49f,.14f,new Color32(165,86,45,255));
            Ring(.49f,.14f,.49f,0,Gold);
            for(int i=0;i<grade;i++) Ring(-.406f+i*.034f,r+.006f,-.388f+i*.034f,r+.006f,Gold);
            for(int side=-1;side<=1;side+=2)
            {
                Vector3 center=new Vector3(0,-.132f,side*r);
                Box(center,new Vector3(.205f,.063f,.02f),Color.white);
                Box(center,new Vector3(.063f,.205f,.02f),Color.white);
            }
        }
        internal Mesh Build()
        {
            var mesh=new Mesh { name="Fuchu pickup" };
            mesh.SetVertices(points); mesh.SetColors(colors); mesh.SetTriangles(indices,0);
            mesh.RecalculateNormals(); mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
