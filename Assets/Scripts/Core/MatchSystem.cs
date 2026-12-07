using UnityEngine;
using CosmicCargo.Audio;
using System.Collections;

// After a drop, checks the target cell for three identical items and hands the match to GameManager.
public class MatchSystem : MonoBehaviour
{
    [SerializeField] private GameManager gameManager;
    public int ConfirmedMatches {get;private set;}
    internal void RestoreConfirmedMatches(int matches) => ConfirmedMatches = matches;
    public void CompleteDropAfterPlacement(Item droppedItem)
    {
        if (!gameManager) return;
        gameManager.IsPlacementSettling = true;
        StartCoroutine(CompletePlacement(droppedItem, gameManager.PresentationSession));
    }
    private IEnumerator CompletePlacement(Item droppedItem, string session)
    {
        try
        {
            bool stoodForFrame = false;
            // Wait on actual visual motion, not a second hard-coded duration.
            // Keep the move record open until matching so Undo owns all 3 items.
            while (gameManager && gameManager.PresentationSession == session &&
                !gameManager.IsGameOver && droppedItem && droppedItem.currentCell)
            {
                bool moving = false;
                foreach (var item in droppedItem.currentCell.GetTopItems())
                    if (item && item.HasUnsettledMotion) { moving = true; break; }
                if (!moving && gameManager.CanInteract)
                {
                    // Render one stable frame on the shelf before starting Match.
                    if (stoodForFrame) break;
                    stoodForFrame = true;
                }
                else stoodForFrame = false;
                yield return null;
            }
            if (gameManager && gameManager.PresentationSession == session && gameManager.CanInteract)
                CheckMatchAfterDrop(droppedItem);
        }
        finally
        {
            if (gameManager && gameManager.PresentationSession == session)
            {
                gameManager.IsPlacementSettling = false;
                gameManager.FinishPlayerMove(true);
                gameManager.Signal(CosmicCargo.Player.TutorialSignal.MoveCommitted);
            }
        }
    }
    public void CheckMatchAfterDrop(Item droppedItem)
    {
        if(!droppedItem||!gameManager||!gameManager.CanInteract||!droppedItem.currentCell||!droppedItem.currentSpawn||!droppedItem.currentCell.CanSelect(droppedItem))return;
        var items=droppedItem.currentCell.GetTopItems();
        if(items.Length!=3||!items[0]||!items[1]||!items[2]||
            !CargoRules.FormsMatch((int)items[0].Type,(int)items[1].Type,(int)items[2].Type))return;
        for(int i=0;i<3;i++)if(items[i].HasUnsettledMotion||!items[i].currentCell.CanSelect(items[i]))return;
        var cell=droppedItem.currentCell;cell.BeginMutation();
        var survivor=items[1];foreach(var item in items)item.currentSpawn.RemoveItem(item);cell.EndMutation();ConfirmedMatches++;
        CosmicCargo.Motion.MotionRuntime.Match(items,survivor);
        GameAudio.PlayMatch();
        gameManager.ResolveCompleted(survivor);
        foreach (var item in items) gameManager.RetireMatchedItem(item);
    }
}
