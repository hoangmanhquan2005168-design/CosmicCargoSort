using System;
using CosmicCargo.Player;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CosmicCargo.Shop
{
    public sealed partial class SpaceShopController
    {
        private TMP_Text dialogTitle, dialogMessage, dismissLabel;
        private string originalTitle, originalMessage, originalDismiss, purchaseId;
        [SerializeField] private Button[] choices;
        [SerializeField] private Button confirm;
        [SerializeField] private RectTransform dismissConfirmPose;
        private BoosterKind selectedBooster;
        private Vector2 dismissPosition, dismissSize;

        private bool BindBoosterDialog()
        {
            if (choices == null || choices.Length != BoosterEconomy.Count || !confirm || !dismissConfirmPose) return false;
            var root = dismiss.transform.parent;
            dialogTitle = root.Find("DialogTitle").GetComponent<TMP_Text>();
            dialogMessage = root.Find("UnavailableMessage").GetComponent<TMP_Text>();
            dismissLabel = dismiss.GetComponentInChildren<TMP_Text>(true);
            originalTitle = dialogTitle.text;
            originalMessage = dialogMessage.text;
            originalDismiss = dismissLabel.text;
            var rect = (RectTransform)dismiss.transform;
            dismissPosition = rect.anchoredPosition;
            dismissSize = rect.sizeDelta;
            for (int i = 0; i < choices.Length; i++)
            {
                var kind = (BoosterKind)i;
                choices[i].onClick.AddListener(() => SelectBooster(kind));
            }
            confirm.onClick.AddListener(ConfirmBoosterPurchase);
            RestoreUnavailableCopy();
            return true;
        }

        private void RestoreUnavailableCopy()
        {
            purchaseId = null;
            if (!dialogTitle) return;
            CosmicCargo.Home.UiText.Write(dialogTitle, originalTitle);
            CosmicCargo.Home.UiText.Write(dialogMessage, originalMessage);
            CosmicCargo.Home.UiText.Write(dismissLabel, originalDismiss);
            dialogMessage.gameObject.SetActive(true);
            foreach (var choice in choices) choice.gameObject.SetActive(false);
            confirm.gameObject.SetActive(false);
            var rect = (RectTransform)dismiss.transform;
            rect.anchoredPosition = dismissPosition;
            rect.sizeDelta = dismissSize;
        }

        private void ShowBoosterChoices()
        {
            RestoreUnavailableCopy();
            CosmicCargo.Home.UiText.Write(dialogTitle, "Buy a booster");
            CosmicCargo.Home.UiText.Write(dismissLabel, "Close");
            dialogMessage.gameObject.SetActive(false);
            foreach (var choice in choices) choice.gameObject.SetActive(true);
            OpenDialog();
        }

        private void SelectBooster(BoosterKind kind)
        {
            selectedBooster = kind;
            purchaseId = Guid.NewGuid().ToString("N");
            CosmicCargo.Home.UiText.Write(dialogTitle, BoosterEconomy.Name(kind));
            CosmicCargo.Home.UiText.Write(dismissLabel, "Cancel");
            int price = BoosterEconomy.Price(kind);
            var player = PlayerSession.Data;
            bool unlocked = player != null && player.IsBoosterUnlocked(kind);
            bool affordable = unlocked && player.CanWrite && player.CanAfford(price);
            CosmicCargo.Home.UiText.Write(dialogMessage, player == null || !player.CanWrite ? "Save unavailable." : !unlocked
                ? $"Unlocks at Level {OnboardingMilestones.UnlockLevel(kind)}." : affordable
                ? $"Buy one charge for {price} coins?" : $"Not enough coins. You need {price} coins.");
            dialogMessage.gameObject.SetActive(true);
            foreach (var choice in choices) choice.gameObject.SetActive(false);
            confirm.gameObject.SetActive(true);
            confirm.interactable = affordable;
            var rect = (RectTransform)dismiss.transform;
            rect.anchoredPosition = dismissConfirmPose.anchoredPosition;
            rect.sizeDelta = dismissConfirmPose.sizeDelta;
        }

        private void ConfirmBoosterPurchase()
        {
            if (purchaseId == null || !confirm.interactable || PlayerSession.Data == null) return;
            var result = PlayerSession.Data.PurchaseBooster(selectedBooster, purchaseId);
            if (result == PlayerResult.Applied)
                CosmicCargo.Audio.GameAudio.PlayRewardClaim();
            CosmicCargo.Home.UiText.Write(dialogMessage, result switch
            {
                PlayerResult.Applied or PlayerResult.Duplicate => $"{BoosterEconomy.Name(selectedBooster)} added to inventory.",
                PlayerResult.Insufficient => "Not enough coins.",
                PlayerResult.Locked => "This booster is still locked.",
                PlayerResult.SaveFailed => "Purchase could not be saved. Try again.",
                _ => "Purchase unavailable."
            });
            if (result != PlayerResult.SaveFailed)
            {
                purchaseId = null;
                confirm.gameObject.SetActive(false);
                CosmicCargo.Home.UiText.Write(dismissLabel, "OK");
                var rect = (RectTransform)dismiss.transform;
                rect.anchoredPosition = dismissPosition;
                rect.sizeDelta = dismissSize;
            }
        }
    }
}
