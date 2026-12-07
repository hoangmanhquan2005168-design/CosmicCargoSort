using UnityEngine;
using UnityEngine.UI;
using CosmicCargo.Home;
using CosmicCargo.Shop;

namespace CosmicCargo.Motion
{
    // Adapts the existing utility to menu scenes. No new tween engine or gameplay owner.
    [DefaultExecutionOrder(100)]
    public sealed class UiSceneMotion : MonoBehaviour
    {
        private static UiMotion Feedback(GameObject target)
        {
            return target.GetComponent<UiMotion>();
        }
        private void Start()
        {
            string scene=gameObject.scene.name;
            if(scene=="Home"){
                var play=transform.Find("HomeUI/Play");
                Entrance(transform.Find("HomeUI/CosmicCargoSortLogo"),0,0);
                Entrance(transform.Find("HomeUI/TopResourceBar"),.025f,0);
                Entrance(play,.06f,0);
            }
            if(scene=="Shop"){
                Entrance(transform.Find("SafeAreaRoot/ShopColumn/TopBar"),0,0);
                var shop=GetComponent<SpaceShopController>();
                if(shop){
                    // Product bindings are ready in Awake. Settle the local layout once before motion.
                    Canvas.ForceUpdateCanvases();
                    LayoutRebuilder.ForceRebuildLayoutImmediate(shop.productScroll.content);
                    var viewport=shop.productScroll.viewport;var corners=new Vector3[4];int visible=0;
                    for(int i=0;i<shop.products.Length;i++){
                        var card=shop.products[i].purchase.transform.parent as RectTransform;
                        while(card&&card.parent!=shop.productScroll.content)card=card.parent as RectTransform;
                        if(!card)continue;
                        card.GetWorldCorners(corners);
                        float min=viewport.InverseTransformPoint(corners[0]).y,max=viewport.InverseTransformPoint(corners[2]).y;
                        if(max>=viewport.rect.yMin&&min<=viewport.rect.yMax)Entrance(card.Find("ProductCardVisual"),.035f+visible++*.045f,14);
                    }
                }
            }
            foreach(var button in GetComponentsInChildren<Button>(true)){
                // Nút sự kiện Home: HomeEventIdleMotion tự lo nhấn trên lớp icon, không scale chính Button.
                if(button.GetComponentInParent<BottomNavigation>()||button.GetComponent<HomeEventIdleMotion>()||!button.interactable)continue;
                // Menu-only decoration must not imply a missing action is functional.
                bool functional=button.onClick.GetPersistentEventCount()>0||button.GetComponent<HomePlayNavigation>()||
                    (scene=="Shop"&&(button.name=="PurchaseButton"||button.name=="DismissButton"));
                if(functional){var feedback=Feedback(button.gameObject);if(feedback)feedback.buttonFeedback=true;}
            }
        }
        private static void Entrance(Transform target,float delay,float offset)
        {
            if(!target)return;
            var motion=Feedback(target.gameObject);if(!motion)return;motion.entranceDelay=delay;motion.entranceOffset=offset;motion.PlayEntrance();
        }
    }
}
