using UnityEngine;
using CosmicCargo.Audio;

// Touch input for one item: pick up, drag, and drop it into a free lane of a shelf cell.
public class ItemDrag : MonoBehaviour
{
    private Vector3 offset,startPosition;
    private Vector2 dragStartScreen;
    private bool slideCueTriggered;
    private Camera cam;
    private Item item;
    private float dragHeight;
    private MatchSystem matchSystem;
    private GameManager gameManager;
    private readonly RaycastHit[] dropHits=new RaycastHit[32];
    public bool IsDragging { get; private set; }
    private void Awake(){item=GetComponent<Item>();matchSystem=FindFirstObjectByType<MatchSystem>();gameManager=FindFirstObjectByType<GameManager>();}
    private void Start(){cam=Camera.main;dragHeight=transform.position.y;}
    private void OnMouseDown(){TryBeginDrag(Input.mousePosition);}
    private void OnMouseDrag(){DragToScreen(Input.mousePosition);}
    private void OnMouseUp(){EndDrag();}
    private bool WorldAt(Vector2 screen,out Vector3 world)
    {
        world=transform.position;
        if(float.IsNaN(screen.x)||float.IsNaN(screen.y)||float.IsInfinity(screen.x)||float.IsInfinity(screen.y))return false;
        if(!cam)cam=Camera.main;if(!cam)return false;
        var plane=new Plane(Vector3.up,Vector3.up*dragHeight);float distance;
        var ray=cam.ScreenPointToRay(screen);if(!plane.Raycast(ray,out distance))return false;
        world=ray.GetPoint(distance);return true;
    }
    // Shared native pointer entry points; mouse callbacks and finite Simulator tests use exactly these.
    public bool TryBeginDrag(Vector2 screen)
    {
        if(IsDragging||!isActiveAndEnabled||!gameManager||!gameManager.CanInteract||!item.currentSpawn||!item.currentCell||!item.currentCell.CanSelect(item))return false;
        if(UnityEngine.EventSystems.EventSystem.current&&UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject())return false;
        dragHeight=transform.position.y;Vector3 mouse;if(!WorldAt(screen,out mouse)||!gameManager.TryClaimDrag(this))return false;
        startPosition=transform.position;item.oldSpawn=item.currentSpawn;offset=transform.position-mouse;IsDragging=true;
        dragStartScreen = screen;
        slideCueTriggered = false;
        // Source remains logically occupied until a valid drop commits. Cancel cannot clear a layer.
        CosmicCargo.Motion.MotionRuntime.Pickup(item);GameAudio.PlayItemPickup();return true;
    }
    public bool DragToScreen(Vector2 screen)
    {
        if(!IsDragging)return false;
        if(!gameManager||!gameManager.OwnsDrag(this)){CancelActiveDrag();return false;}
        Vector3 world;if(!WorldAt(screen,out world))return false;
        world+=offset;world.y=dragHeight+.05f;transform.position=world;
        if (!slideCueTriggered)
        {
            float threshold = Mathf.Max(8f, Mathf.Min(Screen.width, Screen.height) * .012f);
            if ((screen - dragStartScreen).sqrMagnitude >= threshold * threshold)
            {
                slideCueTriggered = true;
                GameAudio.PlayItemSlide();
            }
        }
        return true;
    }
    public bool EndDrag()
    {
        if(!IsDragging)return false;
        if(!gameManager||!gameManager.OwnsDrag(this)||!item.currentSpawn){CancelActiveDrag();return false;}
        var source=item.currentSpawn;Cell targetCell=null;float closest=float.PositiveInfinity;
        int count=Physics.RaycastNonAlloc(new Ray(transform.position,Vector3.down),dropHits,10f);
        for(int i=0;i<count;i++){
            var hit=dropHits[i];if(!hit.collider||hit.collider.GetComponentInParent<Item>())continue;
            var cell=hit.collider.GetComponentInParent<Cell>();if(cell&&cell.isActiveAndEnabled&&hit.distance<closest){targetCell=cell;closest=hit.distance;}
        }
        var target=targetCell?targetCell.GetNearestAvailableSpawn(transform.position,source):null;
        if(!target){ReturnInvalidDrop();return false;}
        ReleaseDrag();
        if (target == source)
        {
            ResetPosition();
            if (slideCueTriggered) GameAudio.PlayItemDrop();
            return true;
        }
        Vector3 previous=transform.position;
        gameManager.BeginPlayerMove(matchSystem);
        if (!source.TryTransferTo(item, target)) { gameManager.FinishPlayerMove(false); ReturnInvalidDrop(); return false; }
        dragHeight=target.transform.position.y;CosmicCargo.Motion.MotionRuntime.Placed(item,previous);
        GameAudio.PlayItemDrop();
        if (matchSystem) matchSystem.CompleteDropAfterPlacement(item);
        else
        {
            gameManager.FinishPlayerMove(true);
            gameManager.Signal(CosmicCargo.Player.TutorialSignal.MoveCommitted);
        }
        return true;
    }
    private void ResetRootPosition()
    {
        if(item.currentSpawn){transform.SetParent(item.currentSpawn.transform,false);transform.localPosition=Vector3.zero;dragHeight=item.currentSpawn.transform.position.y;}
        else transform.position=startPosition;
    }
    private void ReturnInvalidDrop()
    {
        GameAudio.PlayItemReject();
        if (gameManager) gameManager.Signal(CosmicCargo.Player.TutorialSignal.InvalidDrop);
        ReleaseDrag();
        var motion=GetComponent<CosmicCargo.Motion.ProductMotion>();
        var releasePosition=motion&&motion.Visual?motion.Visual.position:transform.position;
        ResetRootPosition();
        if(motion)motion.ReturnFromDrag(releasePosition);
    }
    private void ResetPosition()
    {
        ResetRootPosition();
        var motion=GetComponent<CosmicCargo.Motion.ProductMotion>();if(motion)motion.Cancel();
    }
    private void ReleaseDrag()
    {
        IsDragging=false;
        if(gameManager)gameManager.ReleaseDrag(this);
    }
    public void CancelActiveDrag(){if(!IsDragging)return;ReleaseDrag();ResetPosition();}
    private void OnApplicationFocus(bool focus){if(!focus)CancelActiveDrag();}
    private void OnApplicationPause(bool paused){if(paused)CancelActiveDrag();}
    private void OnDisable(){CancelActiveDrag();}
}
