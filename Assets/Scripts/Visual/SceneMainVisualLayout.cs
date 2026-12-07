using UnityEngine;

// Positions canonical-size content inside fixed bands; never magnifies according to grid counts.
[ExecuteAlways]
public sealed class SceneMainVisualLayout : MonoBehaviour
{
    public Camera gameplayCamera;
    public Transform shelf;
    public RectTransform canvasRoot,safeRoot;
    [Tooltip("Tùy chọn: tủ không vừa vùng trống thì thu nhỏ camera (cả tủ lẫn item) tới tối thiểu minFitScale thay vì chặn. Tắt = hành vi cũ.")]
    public bool allowFitScale;
    [Range(.5f,1f)] public float minFitScale=.85f;
    public float FitScale {get;private set;}=1;
    public int FitCount { get; private set; }
    public bool CapacityFits {get;private set;}=true;
    public Rect RequiredBoardPixels {get;private set;}
    public string CapacityStatus => CapacityFits?"VERIFIED SIZE / WITHIN VIEWPORT":"BLOCKED BY VIEWPORT CAPACITY";
    private GameManager capacityManager;
    private bool cameraSuppressed,pausedByCapacity,priorCameraEnabled;
    private int lastWidth,lastHeight,lastCabinetBuild=-1,lastBandRevision=-1;
    private Rect lastSafe,lastCanvas,lastViewport;
    private Quaternion lastRotation;
    private ModularCargoCabinet cabinet;
    private PremiumUiLayout bands;

    private void LateUpdate()
    {
        if(!canvasRoot)return;
        var pixels=SafeArea.ViewportPixels(canvasRoot.GetComponent<Canvas>());
        ApplyViewport((int)pixels.x,(int)pixels.y,Screen.safeArea);
        EnforceCapacity();
    }
    private void EnforceCapacity()
    {
        if(!Application.isPlaying||!gameplayCamera)return;
        if(!capacityManager)capacityManager=FindFirstObjectByType<GameManager>();
        if(!CapacityFits){
            if(!cameraSuppressed){priorCameraEnabled=gameplayCamera.enabled;cameraSuppressed=true;Debug.LogWarning("Canonical shelf exceeds the fixed board viewport. Board presentation is blocked; scrolling/paging requires owner approval.",this);}
            // The modular UI shares this camera. Keep it rendering so the Canvas
            // can update its geometry and the fit can recover after a resize.
            if (!bands || !bands.HasRegionLayout) gameplayCamera.enabled=false;
            if(capacityManager&&capacityManager.CanInteract){capacityManager.SetPaused(true);pausedByCapacity=true;}
        }else if(cameraSuppressed){
            gameplayCamera.enabled=priorCameraEnabled;cameraSuppressed=false;
            if(pausedByCapacity&&capacityManager&&capacityManager.IsPaused)capacityManager.SetPaused(false);
            pausedByCapacity=false;
        }
    }
    private void OnDisable()
    {
        if(cameraSuppressed&&gameplayCamera)gameplayCamera.enabled=priorCameraEnabled;
        if(pausedByCapacity&&capacityManager&&capacityManager.IsPaused)capacityManager.SetPaused(false);
    }
    private void OnValidate(){lastWidth=0;}
    private static bool SameRect(Rect a,Rect b)
    {
        return Mathf.Abs(a.x-b.x)<.1f&&Mathf.Abs(a.y-b.y)<.1f&&Mathf.Abs(a.width-b.width)<.1f&&Mathf.Abs(a.height-b.height)<.1f;
    }
    public void ApplyViewport(int width,int height,Rect safeArea)
    {
        if(!gameplayCamera||!shelf||!canvasRoot||!safeRoot||width<1||height<1||safeArea.width<1||safeArea.height<1)return;
        if(safeArea.xMax>width+1||safeArea.yMax>height+1)return;
        var canvas=canvasRoot.GetComponent<Canvas>();
        if(canvas&&(Mathf.Abs(canvas.pixelRect.width-width)>1||Mathf.Abs(canvas.pixelRect.height-height)>1))return;
        if(Mathf.Abs(gameplayCamera.pixelRect.width-width)>1||Mathf.Abs(gameplayCamera.pixelRect.height-height)>1)return;
        var safeMin=new Vector2(safeArea.xMin/width,safeArea.yMin/height);
        var safeMax=new Vector2(safeArea.xMax/width,safeArea.yMax/height);
        if(safeRoot.anchorMin!=safeMin)safeRoot.anchorMin=safeMin;
        if(safeRoot.anchorMax!=safeMax)safeRoot.anchorMax=safeMax;
        if(safeRoot.offsetMin!=Vector2.zero)safeRoot.offsetMin=Vector2.zero;
        if(safeRoot.offsetMax!=Vector2.zero)safeRoot.offsetMax=Vector2.zero;
        if(!bands)bands=GetComponent<PremiumUiLayout>();
        if(!bands)return;
        bands.ApplyViewport(width,height,safeArea);
        Rect viewport;if(!bands.TryGetShelfViewportPixels(out viewport))return;
        if(!cabinet)cabinet=shelf.parent.GetComponentInChildren<ModularCargoCabinet>();
        int generation=cabinet?cabinet.RebuildCount:-1;
        if(lastWidth==width&&lastHeight==height&&lastSafe==safeArea&&lastCanvas==canvasRoot.rect&&
            lastCabinetBuild==generation&&lastBandRevision==bands.LayoutRevision&&lastRotation==gameplayCamera.transform.rotation&&SameRect(lastViewport,viewport))return;
        float aspect=(float)width/height;
        Vector3 right=gameplayCamera.transform.right,up=gameplayCamera.transform.up;
        float xmin=float.PositiveInfinity,xmax=float.NegativeInfinity,ymin=float.PositiveInfinity,ymax=float.NegativeInfinity;
        var filter=cabinet?cabinet.GetComponent<MeshFilter>():null;
        if(!filter||!filter.sharedMesh||cabinet.CellCount==0)return;
        Bounds bounds=filter.sharedMesh.bounds;
        for(int x=0;x<2;x++)for(int y=0;y<2;y++)for(int z=0;z<2;z++){
            Vector3 local=new Vector3(x==0?bounds.min.x:bounds.max.x,y==0?bounds.min.y:bounds.max.y,z==0?bounds.min.z:bounds.max.z);
            Vector3 point=filter.transform.TransformPoint(local);float px=Vector3.Dot(point,right),py=Vector3.Dot(point,up);
            xmin=Mathf.Min(xmin,px);xmax=Mathf.Max(xmax,px);ymin=Mathf.Min(ymin,py);ymax=Mathf.Max(ymax,py);
        }
        var pixels=gameplayCamera.pixelRect;
        // One design-space cell is identical on this viewport for every grid topology.
        float uiScale=canvas?canvas.rootCanvas.scaleFactor:1;
        float worldCellWidth=ShelfVisualStandard.ColumnPitch*Mathf.Abs(cabinet.transform.lossyScale.x);
        float pixelsPerWorld=ShelfVisualStandard.CellWidthDesignUnits*uiScale/worldCellWidth;
        float ortho=pixels.height/(2*pixelsPerWorld);
        if(float.IsNaN(ortho)||float.IsInfinity(ortho)||ortho<=0)return;
        var required=new Vector2((xmax-xmin)*pixelsPerWorld,(ymax-ymin)*pixelsPerWorld);
        FitScale=1;
        if(allowFitScale)
        {
            // Một công thức duy nhất (CabinetLayoutSolver.FitScale): kẹp trong [minFitScale, 1]; vẫn báo không vừa nếu dưới mức đó.
            float scale=CabinetLayoutSolver.FitScale(required,viewport.size,minFitScale,out _);
            if(scale<1){pixelsPerWorld*=scale;ortho=pixels.height/(2*pixelsPerWorld);required*=scale;FitScale=scale;}
        }
        // The trays occupy the lower part of the Storage band. Use spare board
        // space to balance the visible gap while retaining clearance on dense boards.
        const float storageBiasDesignUnits=56;
        float verticalSlack=Mathf.Max(0,viewport.height-required.y);
        Vector2 boardCenter = bands.HasRegionLayout ? viewport.center :
            viewport.center - Vector2.up * Mathf.Min(storageBiasDesignUnits * uiScale, verticalSlack * .25f);
        gameplayCamera.orthographicSize=ortho;
        float offsetX=((boardCenter.x-pixels.xMin)/pixels.width-.5f)*2*ortho*aspect;
        float offsetY=((boardCenter.y-pixels.yMin)/pixels.height-.5f)*2*ortho;
        Vector3 position=gameplayCamera.transform.position;
        position+=right*((xmin+xmax)*.5f-offsetX-Vector3.Dot(position,right));
        position+=up*((ymin+ymax)*.5f-offsetY-Vector3.Dot(position,up));
        gameplayCamera.transform.position=position;
        RequiredBoardPixels=new Rect(boardCenter-required*.5f,required);
        CapacityFits=required.x<=viewport.width+.5f&&required.y<=viewport.height+.5f;
        EnforceCapacity();
        lastWidth=width;lastHeight=height;lastSafe=safeArea;lastCanvas=canvasRoot.rect;lastViewport=viewport;
        lastCabinetBuild=generation;lastBandRevision=bands.LayoutRevision;lastRotation=gameplayCamera.transform.rotation;FitCount++;
    }
}
