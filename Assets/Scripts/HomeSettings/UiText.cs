using TMPro;
using UnityEngine;

namespace CosmicCargo.Home
{
    [DisallowMultipleComponent, RequireComponent(typeof(TMP_Text))]
    public sealed class UiText : MonoBehaviour
    {
        [SerializeField, TextArea] private string english;
        [SerializeField, Tooltip("Use this object's TextMeshPro Text Input as its Vietnamese copy.")]
        private bool useAuthoredVietnamese;
        [SerializeField] private Material englishMaterial;
        [SerializeField] private Material vietnameseMaterial;
        [SerializeField, Tooltip("Tùy chọn: font riêng cho chữ này. Để trống = dùng font giao diện mặc định (hành vi cũ).")]
        private TMP_FontAsset fontOverride;
        private string authoredVietnamese;
        private TMP_Text label;
        private CosmicPreferences preferences;

        private void OnEnable()
        {
            preferences = CosmicPreferences.Instance;
            preferences.Changed += Refresh;
            Refresh();
        }

        private void OnDisable()
        {
            if (preferences) preferences.Changed -= Refresh;
        }

        private void Configure(string source, Material material)
        {
            english = UiLanguage.Canonical(source);
            englishMaterial = vietnameseMaterial = material;
            Refresh();
        }

        public void Refresh()
        {
            if (!label)
            {
                label = GetComponent<TMP_Text>();
                if (useAuthoredVietnamese) authoredVietnamese = label.text;
            }
            bool vietnamese = !Application.isPlaying || CosmicPreferences.Instance.Language == "vi";
            string copy = vietnamese && useAuthoredVietnamese ? authoredVietnamese : UiLanguage.Translate(english);
            var font = fontOverride ? fontOverride : UiLanguage.InterfaceFont;
            if (font && label.font != font) label.font = font;
            var material = vietnamese ? vietnameseMaterial : englishMaterial;
            if (material && font && material.mainTexture == font.atlasTexture && label.fontSharedMaterial != material)
                label.fontSharedMaterial = material;
            if (label.text != copy) label.text = copy;
        }

        public static void Write(TMP_Text target, string source)
        {
            if (!target) return;
            if (!target.TryGetComponent<UiText>(out var binding))
            {
                var material = target.fontSharedMaterial;
                binding = target.gameObject.AddComponent<UiText>();
                // Giữ font đã đặt trong scene; nếu đang là font mặc định thì để trống như cũ.
                binding.fontOverride = target.font != UiLanguage.InterfaceFont ? target.font : null;
                binding.Configure(source, material);
                return;
            }
            string canonical = UiLanguage.Canonical(source);
            if (binding.english == canonical && target.text == UiLanguage.Translate(canonical)) return;
            binding.english = canonical;
            binding.Refresh();
        }
    }
}
