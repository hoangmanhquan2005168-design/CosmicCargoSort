using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CosmicCargo.Shop
{
    public sealed partial class SpaceShopController : MonoBehaviour
    {
        [Serializable] public sealed class Product
        {
            public string id, title, price, description;
            public string[] quantities;
        }
        [Serializable] public sealed class Catalog { public Product[] products; }
        [Serializable] public sealed class ProductView
        {
            public TMP_Text title, price, description;
            public TMP_Text[] quantities;
            public Button purchase;
        }
        public TextAsset catalog;
        public ProductView[] products;
        public ScrollRect productScroll;
        public GameObject unavailableDialog;
        public Button dismiss;
        private CosmicCargo.Motion.UiMotion dialogMotion;
        private Coroutine dismissRoutine;

        private void Awake()
        {
            unavailableDialog.SetActive(false);
            dialogMotion = dismiss.transform.parent.GetComponent<CosmicCargo.Motion.UiMotion>();
            var data = JsonUtility.FromJson<Catalog>(catalog.text);
            for (int i = 0; i < products.Length && i < data.products.Length; i++)
            {
                var view = products[i];
                var product = data.products[i];
                if (product.id == "boosters" && BindBoosterDialog())
                    view.purchase.onClick.AddListener(ShowBoosterChoices);
                else view.purchase.onClick.AddListener(ShowPurchaseUnavailable);
            }
            dismiss.onClick.AddListener(Dismiss);
        }
        public void ShowPurchaseUnavailable() { RestoreUnavailableCopy(); OpenDialog(); }
        private void OpenDialog()
        {
            if (dismissRoutine != null) StopCoroutine(dismissRoutine);
            dismissRoutine = null;
            bool alreadyVisible = dialogMotion && dialogMotion.gameObject.activeInHierarchy;
            if (dialogMotion) { dialogMotion.Cancel(); dialogMotion.gameObject.SetActive(true); }
            unavailableDialog.SetActive(true);
            if (!alreadyVisible) CosmicCargo.Audio.GameAudio.PlayPopupOpen();
            if (alreadyVisible) dialogMotion.PlayEntrance();
        }
        public void Dismiss()
        {
            if (!unavailableDialog.activeSelf || dismissRoutine != null) return;
            purchaseId = null;
            if (dialogMotion && !CosmicCargo.Motion.MotionRuntime.Reduced)
            {
                dialogMotion.Hide();
                dismissRoutine = StartCoroutine(FinishDismiss());
            }
            else unavailableDialog.SetActive(false);
        }
        private IEnumerator FinishDismiss()
        {
            while (dialogMotion && dialogMotion.gameObject.activeInHierarchy) yield return null;
            dismissRoutine = null;
            unavailableDialog.SetActive(false);
        }
        private void OnDisable()
        {
            if (dismissRoutine != null) StopCoroutine(dismissRoutine);
            dismissRoutine = null;
            if (unavailableDialog) unavailableDialog.SetActive(false);
        }
        private void OnDestroy()
        {
            if(products!=null)foreach(var product in products)if(product.purchase)
            {
                product.purchase.onClick.RemoveListener(ShowPurchaseUnavailable);
                product.purchase.onClick.RemoveListener(ShowBoosterChoices);
            }
            if(dismiss)dismiss.onClick.RemoveListener(Dismiss);
        }
        public void ScrollToTop() { productScroll.StopMovement(); productScroll.verticalNormalizedPosition = 1; }
        public void ScrollToCredits() { productScroll.StopMovement(); productScroll.verticalNormalizedPosition = 0; }
    }
}
