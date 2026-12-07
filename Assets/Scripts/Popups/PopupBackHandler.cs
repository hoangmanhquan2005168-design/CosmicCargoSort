using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace CosmicCargo.Popups
{
    internal sealed class PopupBackHandler : MonoBehaviour, ICancelHandler
    {
        internal Action Dismiss;

        public void OnCancel(BaseEventData eventData) => Dismiss?.Invoke();
    }
}
