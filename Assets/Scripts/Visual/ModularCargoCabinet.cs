using System.Collections.Generic;
using UnityEngine;

// Only renders Cell adjacency. Never creates/moves/disables gameplay Cells, Points or colliders.
[ExecuteAlways, DefaultExecutionOrder(50), RequireComponent(typeof(MeshFilter),typeof(MeshRenderer))]
public sealed class ModularCargoCabinet : MonoBehaviour
{
    public Transform shelf;
    public Material material;
    public float columnPitch=ShelfVisualStandard.ColumnPitch,rowPitch=ShelfVisualStandard.RowPitch,planeHeight=ShelfVisualStandard.PlaneHeight;
    [Range(.08f,.4f)] public float floorDepth=ShelfVisualStandard.FloorDepth;
    [Range(.01f,.08f)] public float sideTaper=.035f;
    [Header("Tủ art module (tùy chọn; tắt = hành vi cũ)")]
    [Tooltip("Bật: vẽ tủ bằng art module của CabinetArtView; mesh vẫn được dựng (để giữ bounds cho camera/tutorial) nhưng ẩn đi.")]
    public bool useArtCabinet;
    public CabinetArtView artView;
    /// <summary>Lệch chỗ đứng item (local z) do bước hàng riêng của cột trong tủ art. 0 khi không dùng art. Chỉ trình bày.</summary>
    public float ArtFloorOffset(Cell cell)=>useArtCabinet&&artView&&artView.LastResult!=null&&artView.LastResult.valid&&string.IsNullOrEmpty(artView.LastError)?artView.FloorOffsetZ(cell):0;
    public const float InnerTrimWidth = .022f;
    public const float OuterTrimWidth = .043f;
    public const float FloorLipDepth = .030f;
    public const float RoofInset = .115f;
    public Vector2 CellHalfExtents => new Vector2(columnPitch*.5f,rowPitch*.5f);
    public int CellCount { get; private set; }
    public int EdgeCount { get; private set; }
    public int InteriorEdgeCount { get; private set; }
    public int RebuildCount { get; private set; }
    private Mesh mesh;
    private Mesh trimMesh;
    private GameObject trimObject;
    private Mesh wallMountMesh;
    private GameObject wallMountObject;
    private bool foreground;
    private readonly List<Cell> cells=new List<Cell>(32);
    private readonly Dictionary<Vector2Int,Vector2> centers=new Dictionary<Vector2Int,Vector2>();
    private readonly HashSet<Vector3Int> edges=new HashSet<Vector3Int>();
    private readonly List<Vector3> vertices=new List<Vector3>(1024);
    private readonly List<Color> colors=new List<Color>(1024);
    private readonly List<int> triangles=new List<int>(1536);
    private readonly List<int> trimTriangles=new List<int>(512);
    private int previousSignature;
    private float nextScan;
    private void OnEnable(){ Rebuild(); }
    private void Start(){ Rebuild(); }
    private void OnValidate(){ previousSignature=int.MinValue; }
    private int Signature()
    {
        cells.Clear();if(shelf)shelf.GetComponentsInChildren<Cell>(false,cells);
        unchecked{int hash=cells.Count;hash=hash*31+columnPitch.GetHashCode();hash=hash*31+rowPitch.GetHashCode();hash=hash*31+floorDepth.GetHashCode();hash=hash*31+sideTaper.GetHashCode();foreach(var c in cells){var p=shelf.InverseTransformPoint(c.transform.position);hash=hash*31+c.GetInstanceID();hash=hash*31+p.GetHashCode();}return hash;}
    }
    private void LateUpdate()
    {
        // Poll a small cached list without allocations; mesh only rebuilds on topology/position change.
        if(Application.isPlaying&&Time.unscaledTime<nextScan)return;nextScan=Time.unscaledTime+.2f;
        int signature=Signature();if(signature!=previousSignature)Rebuild();
    }
    public void Rebuild()
    {
        columnPitch=ShelfVisualStandard.ColumnPitch;rowPitch=ShelfVisualStandard.RowPitch;planeHeight=ShelfVisualStandard.PlaneHeight;floorDepth=ShelfVisualStandard.FloorDepth;
        if(!shelf||!material||columnPitch<=0||rowPitch<=0)return;
        previousSignature=Signature();centers.Clear();edges.Clear();vertices.Clear();colors.Clear();triangles.Clear();trimTriangles.Clear();foreground=false;
        // Quantize from the actual minimum corner, not zero: even row counts are
        // centered on half-pitches and round-to-even must not merge their identities.
        float minX=float.PositiveInfinity,minZ=float.PositiveInfinity;
        foreach(var c in cells){var p=shelf.InverseTransformPoint(c.transform.position);minX=Mathf.Min(minX,p.x);minZ=Mathf.Min(minZ,p.z);
            // New rows cloned/added by the existing level authoring pipeline must not
            // reintroduce the legacy full frame over the shared cabinet.
            foreach(var sr in c.GetComponentsInChildren<SpriteRenderer>(true))
                if(sr.name=="CargoCompartmentArt"&&!sr.GetComponentInParent<Item>())sr.enabled=false;
        }
        foreach(var c in cells){var p=shelf.InverseTransformPoint(c.transform.position);centers[new Vector2Int(Mathf.RoundToInt((p.x-minX)/columnPitch),Mathf.RoundToInt((p.z-minZ)/rowPitch))]=new Vector2(p.x,p.z);}
        CellCount=centers.Count;InteriorEdgeCount=0;
        if (artView && artView.TryShowAuthored(this, out var framingMesh))
        {
            GetComponent<MeshFilter>().sharedMesh = framingMesh;
            GetComponent<MeshRenderer>().enabled = false;
            if (trimObject) trimObject.SetActive(false);
            if (wallMountObject) wallMountObject.SetActive(false);
            foreach (var key in centers.Keys)
            {
                if (centers.ContainsKey(key + Vector2Int.right)) InteriorEdgeCount++;
                if (centers.ContainsKey(key + Vector2Int.up)) InteriorEdgeCount++;
            }
            EdgeCount = 4 * CellCount - InteriorEdgeCount;
            RebuildCount++;
            return;
        }
        foreach (var pair in centers)
        {
            var p = pair.Value;
            float x0 = p.x - columnPitch * .5f, x1 = p.x + columnPitch * .5f;
            float z0 = p.y - rowPitch * .5f, z1 = p.y + rowPitch * .5f;
            float floorStart = z0 + ShelfVisualStandard.FloorFrontInset;
            float floorEnd = floorStart + floorDepth;
            float side = .015f;
            float inner = side + sideTaper * .65f;
            float fasciaBottom = z1 - .044f;
            float soffitBack = z1 - .084f;
            float recessBottom = z1 - RoofInset;

            // Project the board's thickness and underside separately. The soffit
            // narrows toward the back so its seams meet the inner sidewalls.
            var backWall = new Color(.247f,.280f,.345f);
            var recessShade = new Color(.116f,.144f,.200f);
            var fascia = new Color(.455f,.506f,.575f);
            Quad(x0, z0, x1, z1, new Color(.207f,.244f,.316f), backWall);
            Quad(x0 + inner, recessBottom, x1 - inner, soffitBack,
                backWall, recessShade);
            Trapezoid(x0 + inner, x1 - inner, soffitBack,
                x0 + side, x1 - side, fasciaBottom,
                new Color(.170f,.205f,.262f), new Color(.274f,.319f,.381f));
            Quad(x0 + side, fasciaBottom, x1 - side, z1,
                new Color(.375f,.424f,.497f), fascia);
            Quad(x0 + side, fasciaBottom, x1 - side, fasciaBottom + .006f,
                new Color(.471f,.520f,.586f), new Color(.412f,.458f,.525f));

            Polygon(new Vector2(x0 + side, floorStart), new Vector2(x0 + inner, floorEnd),
                new Vector2(x0 + inner, soffitBack), new Vector2(x0 + side, fasciaBottom),
                new Color(.415f,.482f,.555f), new Color(.204f,.247f,.307f));
            Polygon(new Vector2(x1 - inner, floorEnd), new Vector2(x1 - side, floorStart),
                new Vector2(x1 - side, fasciaBottom), new Vector2(x1 - inner, soffitBack),
                new Color(.309f,.370f,.450f), new Color(.143f,.179f,.238f));

            // Keep the actual support plane for all three visible item depths.
            Trapezoid(x0 + .04f, x1 - .04f, floorStart,
                x0 + inner, x1 - inner, floorEnd,
                new Color(.590f,.668f,.715f), new Color(.334f,.409f,.485f));

            // The back of the support deck receives a diffuse seam shadow.
            Quad(x0 + inner, floorEnd - .014f, x1 - inner, floorEnd,
                new Color(.322f,.398f,.468f), new Color(.217f,.268f,.344f));

            foreground = true;
            Quad(x0 + .018f, floorStart - .013f, x1 - .018f, floorStart - .013f + FloorLipDepth,
                new Color(.304f,.361f,.438f), new Color(.469f,.531f,.599f));
            float lipTop = floorStart - .013f + FloorLipDepth;
            Quad(x0 + .018f, lipTop - .007f, x1 - .018f, lipTop,
                new Color(.510f,.575f,.641f), new Color(.650f,.705f,.757f));
            Edge(pair.Key, 0, -1, x0, z0, x0, z1);
            Edge(pair.Key, 0, 1, x1, z0, x1, z1);
            Edge(pair.Key, 1, -1, x0, z0, x1, z0);
            Edge(pair.Key, 1, 1, x0, z1, x1, z1);
            AddFitting(pair.Key, -1, -1, x0, z0);
            AddFitting(pair.Key, -1, 1, x0, z1);
            AddFitting(pair.Key, 1, -1, x1, z0);
            AddFitting(pair.Key, 1, 1, x1, z1);
            foreground = false;
        }
        EdgeCount=edges.Count;
        if(!mesh){mesh=new Mesh{name="Modular cargo cabinet (generated)"};mesh.hideFlags=HideFlags.DontSave;}
        mesh.Clear();mesh.SetVertices(vertices);mesh.SetColors(colors);mesh.SetTriangles(triangles,0);mesh.RecalculateBounds();
        GetComponent<MeshFilter>().sharedMesh=mesh;var renderer=GetComponent<MeshRenderer>();renderer.sharedMaterial=material;renderer.sortingOrder=-20;renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;renderer.receiveShadows=false;RebuildCount++;
        // One shared foreground trim pass for the whole cabinet, never one mask/material per item.
        if(!trimObject){trimObject=new GameObject("Cabinet_ForegroundTrim",typeof(MeshFilter),typeof(MeshRenderer));trimObject.hideFlags=HideFlags.DontSave;trimObject.transform.SetParent(transform,false);}
        if(!trimMesh){trimMesh=new Mesh{name="Cargo foreground lips and dividers"};trimMesh.hideFlags=HideFlags.DontSave;}
        trimMesh.Clear();trimMesh.SetVertices(vertices);trimMesh.SetColors(colors);trimMesh.SetTriangles(trimTriangles,0);trimMesh.RecalculateBounds();trimObject.GetComponent<MeshFilter>().sharedMesh=trimMesh;
        // Cảnh báo: Canvas order (SceneMain/Canvas, hiện 11) phải lớn hơn trim.sortingOrder bên dưới, nếu không trim sẽ vẽ đè BoardWin/BoardFail.
        var trim=trimObject.GetComponent<MeshRenderer>();trim.sharedMaterial=material;trim.sortingLayerID=renderer.sortingLayerID;trim.sortingOrder=10;trim.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;trim.receiveShadows=false;
        BuildWallMount(renderer);
        ApplyArtCabinet(renderer);
    }
    private void ApplyArtCabinet(MeshRenderer body)
    {
        // Tắt (không xóa) phần vẽ cũ khi art module dựng được; lưới không hợp lệ thì giữ mesh cũ.
        Bounds artBounds=default;
        bool art=useArtCabinet&&artView&&artView.Build(this,out artBounds);
        if(!art&&artView)artView.Hide();
        body.enabled=!art;
        if(trimObject)trimObject.SetActive(!art);
        if(wallMountObject)wallMountObject.SetActive(!art);
        // Bounds của mesh là nguồn căn camera (SceneMainVisualLayout) và tutorial: bao luôn cả art (gồm vương miện).
        if(art){var bounds=mesh.bounds;bounds.Encapsulate(artBounds);mesh.bounds=bounds;}
    }
    private void BuildWallMount(MeshRenderer cabinetRenderer)
    {
        if (!wallMountObject)
        {
            wallMountObject = new GameObject("Cabinet_WallMount", typeof(MeshFilter), typeof(MeshRenderer));
            wallMountObject.hideFlags = HideFlags.DontSave;
            wallMountObject.transform.SetParent(transform, false);
        }
        if (!wallMountMesh)
        {
            wallMountMesh = new Mesh { name = "Wall display rails and contact shade", hideFlags = HideFlags.DontSave };
            wallMountObject.GetComponent<MeshFilter>().sharedMesh = wallMountMesh;
        }

        // The cabinet and trim meshes already own their data. Reuse these buffers so
        // decorative rail geometry stays separate from the camera's cabinet bounds.
        vertices.Clear();
        colors.Clear();
        triangles.Clear();
        var shade = new Color(.24f, .25f, .37f, .27f);
        var clear = new Color(shade.r, shade.g, shade.b, 0);
        var railDark = new Color(.31f, .37f, .49f);
        var railFace = new Color(.59f, .65f, .72f);
        var silver = new Color(.74f, .78f, .83f);
        var paleCyan = new Color(.52f, .75f, .78f);

        foreach (var pair in centers)
        {
            Vector2 center = pair.Value;
            float left = center.x - columnPitch * .5f;
            float right = center.x + columnPitch * .5f;
            float bottom = center.y - rowPitch * .5f;
            float top = center.y + rowPitch * .5f;

            if (!centers.ContainsKey(pair.Key + Vector2Int.up))
            {
                Quad(left, top + .061f, right, top + .116f, shade, clear);
                Quad(left, top - .01f, right, top + .077f, railDark, railFace);
                Quad(left, top + .069f, right, top + .077f, railFace, silver);
                // A short inset under the rail cap serves each modular display bay.
                Quad(center.x - .19f, top + .035f, center.x + .19f, top + .049f,
                    new Color(.39f,.53f,.62f), paleCyan);
            }

            if (!centers.ContainsKey(pair.Key + Vector2Int.down))
            {
                Quad(left, bottom - .153f, right, bottom - .061f, clear, shade);
                Quad(left, bottom - .083f, right, bottom + .01f, railFace, railDark);
                Quad(left, bottom - .087f, right, bottom - .076f, railDark, silver);
                // The lower cleat visibly overlaps the cabinet edge. A shaded lower
                // facet and small fastener distinguish it from the horizontal rail.
                float x = center.x - columnPitch * .34f;
                Trapezoid(x-.048f, x+.048f, bottom-.106f, x-.075f, x+.075f, bottom+.008f,
                    railDark, silver);
                Quad(x-.015f, bottom-.074f, x+.015f, bottom-.052f,
                    new Color(.27f,.33f,.43f), new Color(.46f,.55f,.66f));
            }

            if (!centers.ContainsKey(pair.Key + Vector2Int.left))
            {
                Quad(left-.043f, bottom, left, top, railFace, silver);
                WallSideShadow(left-.052f, left-.043f, bottom, top, clear, shade);
            }
            if (!centers.ContainsKey(pair.Key + Vector2Int.right))
            {
                Quad(right, bottom, right+.042f, top, railDark, railFace);
                WallSideShadow(right+.042f, right+.052f, bottom, top, shade, clear);
            }
        }

        wallMountMesh.Clear();
        wallMountMesh.SetVertices(vertices);
        wallMountMesh.SetColors(colors);
        wallMountMesh.SetTriangles(triangles, 0);
        wallMountMesh.RecalculateBounds();
        var renderer = wallMountObject.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.sortingLayerID = cabinetRenderer.sortingLayerID;
        renderer.sortingOrder = cabinetRenderer.sortingOrder - 1;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
    }

    private void WallSideShadow(float left, float right, float bottom, float top, Color nearLeft, Color nearRight)
    {
        // Use a rotated vertex order so the gradient follows the side's outward normal.
        Polygon(new Vector2(left,top), new Vector2(left,bottom),
            new Vector2(right,bottom), new Vector2(right,top), nearLeft, nearRight);
    }

    private void Edge(Vector2Int cell,int axis,int sign,float x0,float z0,float x1,float z1)
    {
        var key=axis==0?new Vector3Int(cell.x*2+sign,cell.y*2,0):new Vector3Int(cell.x*2,cell.y*2+sign,1);if(!edges.Add(key))return;
        bool inside=centers.ContainsKey(cell+(axis==0?new Vector2Int(sign,0):new Vector2Int(0,sign)));if(inside)InteriorEdgeCount++;
        float thickness = inside ? InnerTrimWidth : OuterTrimWidth;
        float half = thickness * .5f;
        float bevel = thickness * .22f;
        var front = new Color(.258f,.350f,.449f);
        var back = new Color(.168f,.230f,.310f);
        var highlight = new Color(.565f,.647f,.731f);
        if (axis == 0)
        {
            Quad(x0 - half, z0, x0 + half, z1, front, back);
            Quad(x0 - half, z0, x0 - half + bevel, z1, highlight, front);
        }
        else
        {
            // Shared horizontal member: same satin face as the fascia beneath it.
            var boardFace = new Color(.455f,.506f,.575f);
            Quad(x0, z0 - half, x1, z0 + half, boardFace, new Color(.493f,.550f,.618f));
            Quad(x0, z0 + half - bevel, x1, z0 + half, boardFace, highlight);
        }
    }
    private void AddFitting(Vector2Int cell, int side, int end, float x, float z)
    {
        if (centers.ContainsKey(cell + new Vector2Int(side, 0)) ||
            centers.ContainsKey(cell + new Vector2Int(0, end))) return;

        // A small smoked-alloy cap at exposed corners of any modular shape.
        float insetX = x - side * .055f;
        float insetZ = z - end * .012f;
        var dark = new Color(.289f,.377f,.471f);
        var highlight = new Color(.610f,.714f,.784f);
        Quad(Mathf.Min(x,insetX),z-.010f,Mathf.Max(x,insetX),z+.010f,dark,highlight);
        Quad(x-.009f,Mathf.Min(z,insetZ),x+.009f,Mathf.Max(z,insetZ),dark,highlight);
    }

    private void Quad(float x0,float z0,float x1,float z1,Color front,Color back){Trapezoid(x0,x1,z0,x0,x1,z1,front,back);}
    private void Trapezoid(float x0,float x1,float z0,float x2,float x3,float z1,Color front,Color back)
    {
        Polygon(new Vector2(x0,z0),new Vector2(x1,z0),new Vector2(x3,z1),new Vector2(x2,z1),front,back);
    }
    private void Polygon(Vector2 a,Vector2 b,Vector2 c,Vector2 d,Color front,Color back)
    {
        if(QualitySettings.activeColorSpace==ColorSpace.Linear){front=front.linear;back=back.linear;}
        int i = vertices.Count;
        AddVertex(a, front);
        AddVertex(b, front);
        AddVertex(c, back);
        AddVertex(d, back);
        var target = foreground ? trimTriangles : triangles;
        target.Add(i); target.Add(i + 2); target.Add(i + 1);
        target.Add(i); target.Add(i + 3); target.Add(i + 2);
    }
    private void AddVertex(Vector2 point, Color tint)
    {
        vertices.Add(new Vector3(point.x, planeHeight, point.y));
        colors.Add(tint);

    }

    private void OnDestroy()
    {
        ReleaseGenerated(mesh);
        ReleaseGenerated(trimMesh);
        ReleaseGenerated(trimObject);
        ReleaseGenerated(wallMountMesh);
        ReleaseGenerated(wallMountObject);
    }

    private static void ReleaseGenerated(Object asset)
    {
        if (!asset) return;
        if (Application.isPlaying) Destroy(asset);
        else DestroyImmediate(asset);
    }
}
