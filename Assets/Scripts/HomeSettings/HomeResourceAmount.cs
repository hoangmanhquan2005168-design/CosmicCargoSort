using System.Globalization;
using TMPro;
using UnityEngine;

namespace CosmicCargo.Home
{
    /// <summary>Display-only binding. Preview values never enter player save data.</summary>
    public sealed class HomeResourceAmount : MonoBehaviour
    {
        public TMP_Text label;
        public long previewAmount;
        public bool placeholder = true;
        private long current;

        private void Awake() { current = previewAmount; Refresh(); }
        public void SetAmount(long amount) { current = amount; placeholder = false; Refresh(); }
        private void Refresh() { if (label != null) label.text = Format(current); }

        public static string Format(long amount)
        {
            var culture = CultureInfo.InvariantCulture;
            string full = amount.ToString("N0", culture);
            if (full.Length <= 9) return full;
            decimal absolute = System.Math.Abs((decimal)amount);
            decimal divisor;
            string suffix;
            if (absolute >= 1000000000000000m) return amount.ToString("0.#E+0", culture);
            if (absolute >= 1000000000000m) { divisor = 1000000000000m; suffix = "T"; }
            else if (absolute >= 1000000000m) { divisor = 1000000000m; suffix = "B"; }
            else if (absolute >= 1000000m) { divisor = 1000000m; suffix = "M"; }
            else { divisor = 1000m; suffix = "K"; }
            return ((decimal)amount / divisor).ToString("0.#", culture) + suffix;
        }
    }
}
