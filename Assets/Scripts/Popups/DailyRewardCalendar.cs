using System;
using CosmicCargo.Motion;
using CosmicCargo.Player;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CosmicCargo.Popups
{
    [Serializable]
    internal sealed class DailyRewardCalendar
    {
        private static readonly Color32 Navy = new(23, 40, 83, 255);
        private static readonly Color32 GreenInk = new(13, 58, 37, 255);
        private static readonly Color32 LockedInk = new(51, 71, 108, 255);
        private static readonly Color32 CollectedInk = new(21, 76, 83, 255);
        private static readonly Color32 InfoInk = new(104, 72, 55, 255);

        [SerializeField] internal Tile[] tiles;
        [SerializeField] private TMP_Text status;
        [SerializeField] private DailyRewardConfig config;
        [SerializeField] internal Sprite lockedCard, readyCard, claimedCard, finaleCard, finaleReadyCard;
        [SerializeField] internal Sprite claimSkin, claimedSkin, lockedSkin;
        [SerializeField] internal Sprite extraSlotIcon, undoIcon, shuffleIcon, coinIcon, grandCoinIcon;
        [SerializeField] internal Button footerClaim;
        [SerializeField] internal TMP_Text footerLabel;
        [SerializeField] internal Sprite completionMark;

        [Serializable]
        internal sealed class Tile
        {
            [SerializeField] internal Image Rim, Face, Icon, Chip, Mark;
            [SerializeField] internal TMP_Text Day, State, Quantity, Name;
            [SerializeField] internal UiMotion Emphasis;
            [SerializeField] internal Button Claim;
            [SerializeField] internal Sprite LockedArt;
            [NonSerialized] internal Vector3 IconScale, MarkScale;
        }

        internal Button ButtonAt(int index) => tiles[index].Claim;
        internal Button ClaimAction(int index) => footerClaim ? footerClaim : ButtonAt(index);

        internal void BindControls(Action dismiss)
        {
            if (footerClaim) footerClaim.GetComponent<PopupBackHandler>().Dismiss = dismiss;
            foreach (var tile in tiles)
            {
                tile.Claim.GetComponent<PopupBackHandler>().Dismiss = dismiss;
                tile.IconScale = tile.Icon.rectTransform.localScale;
                tile.MarkScale = tile.Mark.rectTransform.localScale;
            }
        }

        internal void Refresh(DailyRewardState state, string feedback, bool claiming, bool retry = false)
        {
            if (footerClaim)
            {
                footerClaim.interactable = state.CanClaim && !claiming;
                CosmicCargo.Home.UiText.Write(footerLabel, claiming ? "Claiming" : state.CanClaim ? (retry ? "Retry" : "Claim") :
                    state.Status is DailyRewardStatus.ClaimedToday or DailyRewardStatus.CycleComplete ? "Claimed" : "Locked");
            }
            for (int i = 0; i < tiles.Length; i++)
            {
                Tile tile = tiles[i];
                var item = config.schedule[i];
                bool final = i == tiles.Length - 1;
                tile.Icon.sprite = item.kind == DailyRewardKind.Booster ? item.booster switch
                {
                    BoosterKind.Undo when undoIcon => undoIcon,
                    BoosterKind.ExtraSlot when extraSlotIcon => extraSlotIcon,
                    BoosterKind.Shuffle when shuffleIcon => shuffleIcon,
                    _ => item.icon
                } : final && grandCoinIcon ? grandCoinIcon : coinIcon ? coinIcon : item.icon;
                CosmicCargo.Home.UiText.Write(tile.Quantity, item.amount.ToString());
                if (tile.Name) tile.Name.gameObject.SetActive(false);
                bool claimed = i < state.Collected;
                bool current = state.CanClaim && i == state.Collected;
                tile.Rim.sprite = final ? (current ? finaleReadyCard : finaleCard) :
                    claimed ? claimedCard : current ? readyCard : tile.LockedArt ? tile.LockedArt : lockedCard;
                if (tile.Day) tile.Day.color = current || final || (claimed && footerClaim) ? Color.white : Navy;
                if (footerClaim)
                {
                    tile.Claim.interactable = false;
                    tile.Chip.gameObject.SetActive(false);
                    tile.Mark.gameObject.SetActive(claimed);
                    tile.Mark.sprite = completionMark;
                    tile.Mark.color = Color.white;
                    continue;
                }
                tile.Chip.sprite = claimed ? claimedSkin : current && !claiming ? claimSkin : lockedSkin;
                tile.Chip.color = Color.white;
                tile.Claim.interactable = current && !claiming;
                tile.Chip.raycastTarget = tile.Claim.interactable;
                tile.Mark.gameObject.SetActive(!current);
                tile.Mark.sprite = claimed ? config.checkIcon : config.lockIcon;
                tile.Mark.color = claimed ? CollectedInk : Color.white;
                tile.State.color = current && !claiming ? GreenInk : claimed ? CollectedInk : LockedInk;
                CosmicCargo.Home.UiText.Write(tile.State, current ? (claiming ? "Claiming" : retry ? "Retry" : "Claim") : claimed ? "Claimed" : "Locked");
            }

            status.color = feedback != null && !claiming && !state.CanClaim ? GreenInk : footerClaim ? InfoInk : Navy;
            CosmicCargo.Home.UiText.Write(status, feedback ?? (state.Status switch
            {
                DailyRewardStatus.Available => footerClaim ? "Sign in for 7 days to earn the grand reward!" :
                    $"Day {state.Collected + 1} shipment ready",
                DailyRewardStatus.ClaimedToday => "Collected today. Next shipment tomorrow.",
                DailyRewardStatus.CycleComplete => "All 7 shipments collected!",
                DailyRewardStatus.ClockBehind => "Check your device date and time",
                _ => "Daily rewards are currently unavailable"
            }));
        }

        internal void Emphasize(int index) => tiles[index].Emphasis.Pulse(.035f, .42f);

        internal void Pulse(int index, float phase)
        {
            float scale = 1 + .15f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(phase));
            var tile = tiles[index];
            tile.Icon.rectTransform.localScale = tile.IconScale * scale;
            tile.Mark.rectTransform.localScale = tile.MarkScale * Mathf.Lerp(1, scale, .8f);
        }
    }
}
