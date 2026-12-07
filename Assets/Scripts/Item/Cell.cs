using UnityEngine;

// One authoritative active depth per Cell (one shelf compartment), three independent Points.
public class Cell : MonoBehaviour
{
    public SpawnPoint spawnLeft, spawnMid, spawnRight;
    public int ActiveLayerIndex { get; private set; }
    public int LayerAdvanceCount { get; private set; }
    public bool LayersInitialized { get; private set; }
    public bool IsRevealing => revealRemaining > 0;
    public float RevealRemaining => revealRemaining;
    private bool initializing;
    private int mutationDepth;
    private float revealRemaining;
    private GameManager gameManager;
    private void Awake(){gameManager=FindFirstObjectByType<GameManager>();}
    private SpawnPoint Point(int i) { return i==0?spawnLeft:i==1?spawnMid:spawnRight; }

    public void BeginLayerInitialization()
    {
        initializing=true;LayersInitialized=false;ActiveLayerIndex=LayerAdvanceCount=0;revealRemaining=0;mutationDepth=0;
    }
    public void CompleteLayerInitialization()
    {
        for(int i=0;i<3;i++)if(Point(i))Point(i).AssignAuthoredDepths();
        initializing=false;LayersInitialized=true;ActiveLayerIndex=0;RefreshLayers(false);
    }
    private void Start() { if(!LayersInitialized&&!initializing){for(int i=0;i<3;i++)if(Point(i))Point(i).RegisterAuthoredChildren();CompleteLayerInitialization();} }
    public void BeginMutation() { mutationDepth++; }
    public void EndMutation() { if(mutationDepth>0)mutationDepth--;if(mutationDepth==0)RefreshLayers(true); }
    public bool CanSelect(Item item)
    {
        if(!item||!item.IsRevealed||!item.IsPresentationSettled||!isActiveAndEnabled)return false;var drag=item.GetComponent<ItemDrag>();if(drag&&drag.IsDragging)return false;
        return LayersInitialized&&!initializing&&!IsRevealing&&item&&item.currentCell==this&&item.currentSpawn&&
            item.ShelfDepth==ActiveLayerIndex&&item.currentSpawn.TopItem==item;
    }
    public void RefreshLayers(bool animate=true)
    {
        if(initializing||mutationDepth>0)return;
        if(!LayersInitialized)return;
        bool populated=false;int next=int.MaxValue;
        for(int i=0;i<3;i++)if(Point(i)){
            if(Point(i).AtDepth(ActiveLayerIndex))populated=true;
            next=Mathf.Min(next,Point(i).NextDepthAfter(ActiveLayerIndex));
        }
        bool advanced=!populated&&next!=int.MaxValue;
        if (advanced)
        {
            ActiveLayerIndex = next;
            LayerAdvanceCount++;
            revealRemaining = animate ? .16f : 0f;
            if (animate && !CosmicCargo.Motion.MotionRuntime.Reduced)
                revealRemaining = Mathf.Max(revealRemaining, CosmicCargo.Motion.ShelfDepthPresentation.Current.PromotionSeconds);
        }
        ApplyLayer();
        if(advanced&&animate){var director=CosmicCargo.Motion.MotionRuntime.Director;if(director)director.RevealShelfLayer(this);
            if(gameManager)gameManager.Signal(CosmicCargo.Player.TutorialSignal.LayerRevealed,this);}
    }
    private void ApplyLayer()
    {
        for(int i=0;i<3;i++)if(Point(i))Point(i).ApplyLayer(ActiveLayerIndex,!IsRevealing);
    }
    internal void RestoreLayer(int activeDepth, int promotions)
    {
        ActiveLayerIndex = activeDepth;
        LayerAdvanceCount = promotions;
        revealRemaining = 0;
        ApplyLayer();
    }
    private void Update()
    {
        if(revealRemaining<=0)return;
        // Gameplay safety lock has its own clock; no animation completion can advance a layer.
        if(gameManager&&(gameManager.IsPaused||gameManager.IsGameOver))return;
        revealRemaining=Mathf.Max(0,revealRemaining-Time.deltaTime);
        if(revealRemaining==0)ApplyLayer();
    }
    public void ResetLayerStateIfEmpty()
    {
        if((!spawnLeft||spawnLeft.Count==0)&&(!spawnMid||spawnMid.Count==0)&&(!spawnRight||spawnRight.Count==0)){
            LayersInitialized=false;initializing=false;ActiveLayerIndex=LayerAdvanceCount=0;revealRemaining=0;
        }
    }
    public int GetMaxLayerCount()
    {
        int max=-1;for(int i=0;i<3;i++)if(Point(i))max=Mathf.Max(max,Point(i).MaximumDepth);return max+1;
    }
    public Item[] GetItemsAtLayer(int index) { return new[]{spawnLeft?spawnLeft.AtDepth(index):null,spawnMid?spawnMid.AtDepth(index):null,spawnRight?spawnRight.AtDepth(index):null}; }
    public Item[] GetTopItems() { return GetItemsAtLayer(ActiveLayerIndex); }
    public SpawnPoint GetNearestAvailableSpawn(Vector3 position,SpawnPoint returning)
    {
        if(IsRevealing)return null;
        SpawnPoint nearest=null;float distance=float.PositiveInfinity;
        for(int i=0;i<3;i++){var point=Point(i);if(!point||(point!=returning&&!point.IsEmpty()))continue;float d=(position-point.transform.position).sqrMagnitude;if(d<distance){nearest=point;distance=d;}}
        return nearest;
    }
    public SpawnPoint[] GetSpawnPoints() { return new[]{spawnLeft,spawnMid,spawnRight}; }
}
