using UnityEngine;
using UnityEngine.EventSystems;

namespace CosmicCargo.Shop
{
    public sealed class NavigationTabPress : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler, ICancelHandler
    {
        public BottomNavigation navigation;
        public int index;
        public void OnPointerDown(PointerEventData e){if(e.button==PointerEventData.InputButton.Left&&navigation)navigation.SetPressed(index,true);}
        public void OnPointerUp(PointerEventData e){Release();}
        public void OnPointerExit(PointerEventData e){Release();}
        public void OnCancel(BaseEventData e){Release();}
        private void OnDisable(){Release();}
        private void Release(){if(navigation)navigation.SetPressed(index,false);}
    }
}
