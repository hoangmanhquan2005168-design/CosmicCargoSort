using UnityEngine;

public class Item : MonoBehaviour
{
    [SerializeField] private ItemType _type;
    public ItemType Type => _type;

    public Cell currentCell;
    public SpawnPoint currentSpawn;
    public SpawnPoint oldSpawn;

    public int ShelfDepth { get; internal set; }
    private bool isRevealed = false;
    private SpriteRenderer[] visuals;
    private Collider[] hitboxes;
    private CosmicCargo.Motion.ProductMotion motion;
    private ItemDrag drag;
    private bool completed;
    public bool IsVisible { get; private set; }
    public bool IsPresentationSettled => !motion||!motion.IsDepthTransitioning;
    // Compatibility: revealed still means the active front, never merely a rendered rear.
    public bool IsRevealed => isRevealed;

    // Completion belongs to this product instance, including across a run reset.
    internal bool TryMarkCompleted()
    {
        if (completed || currentSpawn || !ItemTypeCatalog.IsValid(Type)) return false;
        completed = true;
        return true;
    }

    internal void RestoreToShelf()
    {
        completed = false;
        oldSpawn = null;
        if (!gameObject.activeSelf) gameObject.SetActive(true);
    }

    internal void SnapShelfPresentation() { if (motion) motion.Cancel(); }
    internal bool HasUnsettledMotion => motion && motion.enabled && motion.IsAnimating;

    private void OnDestroy()
    {
        if (currentSpawn) currentSpawn.ForgetDestroyedItem(this);
    }

    private void CacheVisuals()
    {
        if(visuals==null)visuals=GetComponentsInChildren<SpriteRenderer>(true);
        if(hitboxes==null)hitboxes=GetComponentsInChildren<Collider>(true);
        if(!motion)motion=GetComponent<CosmicCargo.Motion.ProductMotion>();
        if(!drag)drag=GetComponent<ItemDrag>();
    }

    public void Reveal()
    {
        if(currentCell&&currentCell.LayersInitialized){SetShelfPresentation(ShelfDepth-currentCell.ActiveLayerIndex,!currentCell.IsRevealing);return;}
        SetLayerVisibility(!currentCell,!currentCell);
    }
    public void SetShelfPresentation(int depthDelta,bool interactive,Vector3? previousVisualWorld=null)
    {
        CacheVisuals();isRevealed=depthDelta==0;IsVisible=CosmicCargo.Motion.ShelfDepthPresentation.Current.Renders(depthDelta);
        if(motion)motion.SetShelfDepth(depthDelta,previousVisualWorld);
        // Keep all logical products, but dormant deep items need no animation/input callbacks.
        if(motion)motion.enabled=IsVisible;
        if(drag)drag.enabled=isRevealed&&interactive&&IsPresentationSettled;
        foreach(var visual in visuals)visual.enabled=IsVisible;
        foreach(var hitbox in hitboxes)hitbox.enabled=isRevealed&&interactive&&IsPresentationSettled;
    }
    public void RefreshDepthInteraction()
    {
        CacheVisuals();bool allowed=isRevealed&&IsPresentationSettled&&currentCell&&currentCell.LayersInitialized&&!currentCell.IsRevealing&&ShelfDepth==currentCell.ActiveLayerIndex;
        if (drag) drag.enabled = allowed;
        foreach(var hitbox in hitboxes)hitbox.enabled=allowed;
    }
    public void Hide() { SetLayerVisibility(false,false); }
    public void SetLayerVisibility(bool visible,bool interactive)
    {
        CacheVisuals();isRevealed=visible;IsVisible=visible;
        foreach(var visual in visuals)visual.enabled=visible;
        foreach(var hitbox in hitboxes)hitbox.enabled=visible&&interactive;
    }
}
