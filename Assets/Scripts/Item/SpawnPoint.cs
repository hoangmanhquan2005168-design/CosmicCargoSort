using System.Collections.Generic;
using UnityEngine;

public class SpawnPoint : MonoBehaviour
{
    [SerializeField] private float offsetY=1.2f;
    private readonly List<Item> itemList=new List<Item>();
    private Cell owner;
    private Cell Owner { get {if(!owner)owner=GetComponentInParent<Cell>();return owner;} }
    public Item TopItem => Owner&&Owner.LayersInitialized?AtDepth(Owner.ActiveLayerIndex):itemList.Count>0?itemList[itemList.Count-1]:null;
    public int Count => itemList.Count;
    public int MaximumDepth { get {int max=-1;for(int i=0;i<itemList.Count;i++)if(itemList[i])max=Mathf.Max(max,itemList[i].ShelfDepth);return max;} }
    public bool IsEmpty() { return TopItem==null; }
    public List<Item> GetAllItems() { return new List<Item>(itemList); }
    public Item AtDepth(int depth) { for(int i=itemList.Count-1;i>=0;i--)if(itemList[i]&&itemList[i].ShelfDepth==depth)return itemList[i];return null; }
    public int NextDepthAfter(int depth) { int next=int.MaxValue;for(int i=0;i<itemList.Count;i++)if(itemList[i]&&itemList[i].ShelfDepth>depth)next=Mathf.Min(next,itemList[i].ShelfDepth);return next; }
    public void AssignAuthoredDepths()
    {
        // Existing file/list order is back-to-front. Last authored element remains depth zero.
        for(int i=0;i<itemList.Count;i++)if(itemList[i])itemList[i].ShelfDepth=itemList.Count-1-i;
    }
    public void PushItem(Item item)
    {
        if(!item||item.currentSpawn||itemList.Contains(item))return;
        var cell=Owner;
        if(cell&&cell.LayersInitialized&&!IsEmpty())return;
        itemList.Add(item);item.currentSpawn=this;item.currentCell=cell;
        item.ShelfDepth=cell&&cell.LayersInitialized?cell.ActiveLayerIndex:itemList.Count-1;
        if(cell&&cell.LayersInitialized)cell.RefreshLayers(false);else{AssignAuthoredDepths();ApplyLayer(0,false);}
    }
    public Item PopTopItem() { var item=TopItem;if(item)RemoveItem(item);return item; }
    public void RemoveItem(Item item)
    {
        if(!item||item.currentSpawn!=this||!itemList.Remove(item))return;
        item.currentSpawn=null;
        item.currentCell=null;
        if(Owner)Owner.RefreshLayers();
    }
    internal void ForgetDestroyedItem(Item item)
    {
        if (!itemList.Remove(item)) return;
        var cell = Owner;
        if (Application.isPlaying && cell && cell.isActiveAndEnabled && gameObject.scene.isLoaded)
            cell.RefreshLayers();
    }

    internal void DetachForBoardEdit()
    {
        foreach (var item in itemList)
        {
            item.currentSpawn = null;
            item.currentCell = null;
        }
        itemList.Clear();
    }

    internal void AttachForBoardEdit(Item item, int depth)
    {
        itemList.Add(item);
        item.currentSpawn = this;
        item.currentCell = Owner;
        item.ShelfDepth = depth;
    }

    internal bool TryTransferTo(Item item, SpawnPoint target)
    {
        if (!item || item.currentSpawn != this || TopItem != item || !target || target == this ||
            !target.isActiveAndEnabled || !target.IsEmpty()) return false;
        var sourceCell = Owner;
        var targetCell = target.Owner;
        if (!sourceCell || !sourceCell.isActiveAndEnabled || sourceCell.IsRevealing ||
            !targetCell || !targetCell.isActiveAndEnabled || !targetCell.LayersInitialized || targetCell.IsRevealing)
            return false;

        sourceCell.BeginMutation();
        if (targetCell != sourceCell) targetCell.BeginMutation();
        try
        {
            RemoveItem(item);
            target.PushItem(item);
        }
        finally
        {
            if (targetCell != sourceCell) targetCell.EndMutation();
            sourceCell.EndMutation();
        }
        return item.currentSpawn == target;
    }

    public void ClearStack()
    {
        while (itemList.Count > 0)
        {
            int last = itemList.Count - 1;
            var item = itemList[last];
            itemList.RemoveAt(last);
            if (!item) continue;
            item.currentSpawn = null;
            item.currentCell = null;
            DestroyImmediate(item.gameObject);
        }
        if (Owner) Owner.ResetLayerStateIfEmpty();
    }
    public void ApplyLayer(int activeDepth,bool interactive)
    {
        for(int i=0;i<itemList.Count;i++){
            var item=itemList[i];if(!item)continue;
            var drag=item.GetComponent<ItemDrag>();if(drag&&drag.IsDragging)continue;
            var motion=item.GetComponent<CosmicCargo.Motion.ProductMotion>();
            Vector3? previous=motion&&motion.Visual?(Vector3?)motion.Visual.position:null;
            item.transform.SetParent(transform,false);item.transform.localPosition=new Vector3(0,-(item.ShelfDepth-activeDepth)*offsetY,0);item.transform.localRotation=Quaternion.identity;
            item.SetShelfPresentation(item.ShelfDepth-activeDepth,interactive,previous);
        }
    }
    public void RefreshPositionsAndReveal() { if(Owner)Owner.RefreshLayers(false); }
    public void RegisterAuthoredChildren()
    {
        foreach(Transform child in transform){var item=child.GetComponent<Item>();if(item&&!itemList.Contains(item))PushItem(item);}
    }
    private void Start(){if(!Owner||!Owner.LayersInitialized)RegisterAuthoredChildren();}
}
