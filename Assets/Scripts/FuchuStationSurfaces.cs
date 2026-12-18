using System.Collections.Generic;
using UnityEngine;

/// <summary>Visual-only trial south of Fuchu station. Never modifies mesh, collider or metadata.</summary>
public sealed class FuchuStationSurfaces : MonoBehaviour
{
    // Metres in SampleScene's Cesium root (35.674518 N, 139.478396 E).
    public static Rect Block { get; private set; } = new Rect(100f, -280f, 160f, 140f);
    private const int MaskSize = 2048;
    private readonly Dictionary<(Material, string), Material> materialCache = new Dictionary<(Material, string), Material>();
    private readonly List<Material> materials = new List<Material>();
    private readonly List<(MeshRenderer Renderer, Material[] Originals)> originals =
        new List<(MeshRenderer, Material[])>();
    private Texture2D sidewalkMask;
    private readonly List<Material[]> appliedMaterials = new List<Material[]>();
    private readonly List<MaterialPropertyBlock> appliedProperties = new List<MaterialPropertyBlock>();
    private readonly List<MaterialPropertyBlock> originalProperties = new List<MaterialPropertyBlock>();
    public int WallCount { get; private set; }

    public static void Install(Transform root)
    {
        if (root == null || root.GetComponent<FuchuStationSurfaces>() != null) return;
        root.gameObject.AddComponent<FuchuStationSurfaces>().Apply();
        root.gameObject.AddComponent<FuchuStreamedWallSurfaces>();
    }

    private void Apply()
    {
        Transform road = transform.Find("FuchuLocalRoads_1000m");
        if (road == null || !road.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null) return;
        Shader shader = Resources.Load<Shader>("FuchuStationSurface");
        if (shader == null || !shader.isSupported)
        {
            Debug.LogWarning("Station surface shader unavailable; retaining original appearance.");
            return;
        }
        Bounds bounds = filter.sharedMesh.bounds;
        Vector3 min = transform.InverseTransformPoint(road.TransformPoint(bounds.min));
        Vector3 max = transform.InverseTransformPoint(road.TransformPoint(bounds.max));
        Block = Rect.MinMaxRect(Mathf.Min(min.x,max.x), Mathf.Min(min.z,max.z), Mathf.Max(min.x,max.x), Mathf.Max(min.z,max.z));
        sidewalkMask = BuildSidewalkMask(filter);
        ApplyRenderer(road.GetComponent<MeshRenderer>(), shader, "01-Asphalt-BaseColor", 0, 6);
        Transform ground = transform.Find("FuchuLocalDEMTerrain_1000m");
        if (ground != null) ApplyRenderer(ground.GetComponent<MeshRenderer>(), shader, "02-Sidewalk-BaseColor", 1, 4);
        Transform facades = transform.Find("FuchuFacadePreview_Radius1000m");
        if (facades != null)
            foreach (Transform facade in facades)
            {
                Vector3 p = transform.InverseTransformPoint(facade.position);
                if (!Block.Contains(new Vector2(p.x, p.z))) continue;
                foreach (MeshRenderer wall in facade.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (wall.name != "外壁") continue;
                    // The source preview has no land-use metadata: height is a visual trial heuristic.
                    bool commercial = wall.bounds.size.y >= 12f;
                    ApplyRenderer(wall, shader, commercial ? "04-Commercial-Cladding-BaseColor" : "03-Residential-Concrete-BaseColor", 2, 4);
                    WallCount++;
                }
            }
        Debug.Log($"STATION SURFACES: road / sidewalk + {WallCount} facade walls; local rect {Block}");
    }

    private void ApplyRenderer(MeshRenderer renderer, Shader shader, string texture, int kind, float metres)
    {
        if (renderer == null) return;
        Material[] source = renderer.sharedMaterials;
        var replacements = new Material[source.Length];
        for (int i = 0; i < source.Length; i++)
        {
            if (source[i] == null) continue;
            if (materialCache.TryGetValue((source[i], texture), out Material cached))
            { replacements[i] = cached; continue; }
            var material = new Material(source[i]) { name = source[i].name + " Field Surface", shader = shader };
            material.SetTexture("_StationMap", Resources.Load<Texture2D>("StationSurfaces/" + texture));
            material.SetTexture("_RegistrationMap", Resources.Load<Texture2D>("StationSurfaces/05-Registration-EmissionMask"));
            material.SetTexture("_SidewalkMask", sidewalkMask);
            material.SetMatrix("_WorldToStation", transform.worldToLocalMatrix);
            material.SetVector("_StationRect", new Vector4(Block.x, Block.y, Block.width, Block.height));
            material.SetFloat("_StationKind", kind);
            material.SetFloat("_TileMeters", metres);
            replacements[i] = material;
            materials.Add(material);
            materialCache.Add((source[i], texture), material);
        }
        originals.Add((renderer, source));
        renderer.sharedMaterials = replacements;
        // These extra parameters are outside URP Lit's fixed UnityPerMaterial buffer.
        // A per-renderer block keeps the SRP batcher from reusing another surface's parameters.
        var previous = new MaterialPropertyBlock();
        renderer.GetPropertyBlock(previous);
        originalProperties.Add(previous);
        var properties = new MaterialPropertyBlock();
        renderer.GetPropertyBlock(properties);
        properties.SetMatrix("_WorldToStation", transform.worldToLocalMatrix);
        properties.SetVector("_StationRect", new Vector4(Block.x, Block.y, Block.width, Block.height));
        properties.SetFloat("_StationKind", kind);
        properties.SetFloat("_TileMeters", metres);
        renderer.SetPropertyBlock(properties);
        appliedMaterials.Add(replacements);
        appliedProperties.Add(properties);
    }

    public void SetAppearanceEnabled(bool value)
    {
        GetComponent<FuchuStreamedWallSurfaces>()?.SetVisible(value);
        for (int i=0;i<originals.Count;i++)
            if(originals[i].Renderer!=null)
            {
                originals[i].Renderer.sharedMaterials=value?appliedMaterials[i]:originals[i].Originals;
                originals[i].Renderer.SetPropertyBlock(value?appliedProperties[i]:originalProperties[i]);
            }
    }

    // Rasterise the existing road footprint, then select a 2m band on its exterior.
    // This is a visual pavement strip, not a new walkable surface or navigation graph.
    private Texture2D BuildSidewalkMask(MeshFilter road)
    {
        bool[] occupied = new bool[MaskSize * MaskSize];
        Vector3[] vertices = road.sharedMesh.vertices;
        int[] triangles = road.sharedMesh.triangles;
        Matrix4x4 matrix = transform.worldToLocalMatrix * road.transform.localToWorldMatrix;
        var points = new Vector2[vertices.Length];
        for (int i = 0; i < points.Length; i++)
        {
            Vector3 p = matrix.MultiplyPoint3x4(vertices[i]);
            points[i] = new Vector2((p.x-Block.x)/Block.width*MaskSize, (p.z-Block.y)/Block.height*MaskSize);
        }
        for (int t = 0; t < triangles.Length; t += 3)
        {
            Vector2 a = points[triangles[t]], b = points[triangles[t+1]], c = points[triangles[t+2]];
            int x0 = Mathf.Max(0,Mathf.FloorToInt(Mathf.Min(a.x,b.x,c.x)));
            int y0 = Mathf.Max(0,Mathf.FloorToInt(Mathf.Min(a.y,b.y,c.y)));
            int x1 = Mathf.Min(MaskSize-1,Mathf.CeilToInt(Mathf.Max(a.x,b.x,c.x)));
            int y1 = Mathf.Min(MaskSize-1,Mathf.CeilToInt(Mathf.Max(a.y,b.y,c.y)));
            for (int y=y0; y<=y1; y++) for (int x=x0; x<=x1; x++)
            {
                Vector2 p = new Vector2(x+.5f,y+.5f);
                float ab=Cross(b-a,p-a), bc=Cross(c-b,p-b), ca=Cross(a-c,p-c);
                if ((ab>=0 && bc>=0 && ca>=0)||(ab<=0 && bc<=0 && ca<=0)) occupied[y*MaskSize+x]=true;
            }
        }
        var pixels = new Color32[occupied.Length];
        int radius = Mathf.CeilToInt(2f*MaskSize/Mathf.Min(Block.width,Block.height));
        for (int y=0;y<MaskSize;y++) for (int x=0;x<MaskSize;x++)
        {
            if (occupied[y*MaskSize+x]) continue;
            bool nearby=false;
            for (int dy=-radius;dy<=radius && !nearby;dy++) for (int dx=-radius;dx<=radius;dx++)
            {
                int px=x+dx, py=y+dy;
                if (px<0 || py<0 || px>=MaskSize || py>=MaskSize) continue;
                if (new Vector2(dx*Block.width/MaskSize,dy*Block.height/MaskSize).sqrMagnitude>4f) continue;
                if (occupied[py*MaskSize+px]) { nearby=true; break; }
            }
            if (nearby) pixels[y*MaskSize+x]=new Color32(255,255,255,255);
        }
        var mask = new Texture2D(MaskSize,MaskSize,TextureFormat.RGBA32,false,true)
            { name="Station sidewalk visual mask", wrapMode=TextureWrapMode.Clamp, filterMode=FilterMode.Bilinear };
        mask.SetPixels32(pixels);
        mask.Apply(false,true);
        return mask;
    }

    private static float Cross(Vector2 a, Vector2 b) => a.x*b.y-a.y*b.x;

    private void OnDestroy()
    {
        for (int i = 0; i < originals.Count; i++)
            if (originals[i].Renderer != null)
            {
                originals[i].Renderer.sharedMaterials = originals[i].Originals;
                originals[i].Renderer.SetPropertyBlock(originalProperties[i]);
            }
        foreach (Material material in materials) if (material != null) Destroy(material);
        if (sidewalkMask != null) Destroy(sidewalkMask);
    }
}

/// <summary>Non-destructive detail over original streamed building surfaces.</summary>
internal sealed class FuchuStreamedWallSurfaces : MonoBehaviour
{
    internal const string OverlayName = "FuchuEnvironmentWallDetail";
    private CesiumForUnity.Cesium3DTileset tileset;
    private readonly List<(MeshRenderer Source, MeshRenderer Detail)> overlays = new List<(MeshRenderer, MeshRenderer)>();
    private readonly Dictionary<(Texture, bool), Material> cache = new Dictionary<(Texture, bool), Material>();
    private bool visible = true;
    public int AppliedPrimitives => overlays.Count;
    private void Start()
    {
        tileset=GetComponentInChildren<CesiumForUnity.Cesium3DTileset>();
        if(tileset==null)return;
        tileset.OnTileGameObjectCreated+=ApplyTile;
        ApplyTile(tileset.gameObject);
    }
    private void ApplyTile(GameObject tile)
    {
        foreach(var source in tile.GetComponentsInChildren<CesiumForUnity.CesiumPrimitiveFeatures>(true))
        {
            if(source.transform.Find(OverlayName)!=null || !source.TryGetComponent(out MeshFilter filter) || !source.TryGetComponent(out MeshRenderer renderer) || filter.sharedMesh==null)continue;
            Vector3 center=transform.InverseTransformPoint(renderer.bounds.center);
            if(!FuchuStationSurfaces.Block.Contains(new Vector2(center.x,center.z)))continue;
            var go=new GameObject(OverlayName);go.transform.SetParent(source.transform,false);
            go.AddComponent<MeshFilter>().sharedMesh=filter.sharedMesh;
            var detail=go.AddComponent<MeshRenderer>();
            var sourceMaterials=renderer.sharedMaterials;
            var materials=new Material[sourceMaterials.Length];
            for(int i=0;i<materials.Length;i++)
            {
                var original=sourceMaterials[i];Texture texture=null;
                foreach(string property in new[]{"_BaseMap","baseColorTexture","_baseColorTexture","_MainTex"})
                    if(original!=null && original.HasProperty(property) && original.GetTexture(property)!=null){texture=original.GetTexture(property);break;}
                bool commercial=renderer.bounds.size.y>=12;
                if(!cache.TryGetValue((texture,commercial),out Material material))
                {
                    material=new Material(Resources.Load<Shader>("FuchuStreamedWallDetail"));
                    material.SetTexture("_OriginalTex",texture!=null?texture:Texture2D.whiteTexture);
                    material.SetTexture("_DetailTex",Resources.Load<Texture2D>("StationSurfaces/"+(commercial?"04-Commercial-Cladding-BaseColor":"03-Residential-Concrete-BaseColor")));
                    cache.Add((texture,commercial),material);
                }
                materials[i]=material;
            }
            detail.sharedMaterials=materials;
            detail.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            var block=new MaterialPropertyBlock();block.SetMatrix("_WorldToField",transform.worldToLocalMatrix);detail.SetPropertyBlock(block);
            detail.enabled=visible && renderer.enabled;
            overlays.Add((renderer,detail));
        }
    }
    public void SetVisible(bool value){visible=value;foreach(var pair in overlays)if(pair.Detail!=null)pair.Detail.enabled=value && pair.Source!=null && pair.Source.enabled;}
    private void LateUpdate()
    {
        bool unloaded=false;
        for(int i=overlays.Count-1;i>=0;i--)
        {
            var pair=overlays[i];
            if(pair.Source==null || pair.Detail==null){overlays.RemoveAt(i);unloaded=true;continue;}
            pair.Detail.enabled=visible && pair.Source.enabled;
        }
        if(unloaded)
        {
            var used=new HashSet<Material>();
            foreach(var pair in overlays)if(pair.Detail!=null)foreach(var material in pair.Detail.sharedMaterials)used.Add(material);
            var removed=new List<(Texture,bool)>();
            foreach(var entry in cache)if(!used.Contains(entry.Value)){Destroy(entry.Value);removed.Add(entry.Key);}
            foreach(var key in removed)cache.Remove(key);
        }
    }
    private void OnDestroy(){if(tileset!=null)tileset.OnTileGameObjectCreated-=ApplyTile;foreach(var pair in overlays)if(pair.Detail!=null)Destroy(pair.Detail.gameObject);foreach(var material in cache.Values)Destroy(material);}
}
