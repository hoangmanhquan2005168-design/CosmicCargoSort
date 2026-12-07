using TMPro;
using UnityEngine;

namespace CosmicCargo.Home
{
    /// <summary>Presentation-only: shows the build version tag on the settings card.</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(TMP_Text))]
    public sealed class SettingsView : MonoBehaviour
    {
        [SerializeField] private string prefix = "v";

        private void OnEnable()
        {
            var label = GetComponent<TMP_Text>();
            string text = prefix + Application.version;
            if (label.text != text) label.text = text;
        }
    }
}
