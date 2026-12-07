using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Presentation-only: mirrors the existing booster Button's interactable state onto the
/// name pill (green/gray) and the icon alpha. BoosterHud keeps owning availability and use.
/// The card background itself follows the Button's SpriteSwap transition.
/// </summary>
[DisallowMultipleComponent, RequireComponent(typeof(Button))]
public sealed class BoosterCardView : MonoBehaviour
{
    [SerializeField] private Image namePill;
    [SerializeField] private Sprite pillAvailable, pillUnavailable;
    [SerializeField] private Image icon;
        [SerializeField] private Image quantityBadge;
    [SerializeField, Range(0f, 1f)] private float unavailableIconAlpha = .55f;

    private Button button;
    private CosmicCargo.Player.BoosterHud hud;
        private Image background;

    private void Awake()
    {
        button = GetComponent<Button>();
        hud = GetComponent<CosmicCargo.Player.BoosterHud>();
            background = button.targetGraphic as Image;
    }

    private void LateUpdate()
    {
        if (!button) return;
        bool locked = hud && hud.IsLocked;
        bool available = button.interactable && !locked;
        if (quantityBadge)
        {
            if (quantityBadge.enabled == locked) quantityBadge.enabled = !locked;
            if (background)
            {
                var tint = available ? Color.white : new Color(.82f, .82f, .84f);
                if (background.color != tint) background.color = tint;
            }
        }
        if (namePill)
        {
            var sprite = available ? pillAvailable : pillUnavailable;
            if (sprite && namePill.sprite != sprite) namePill.sprite = sprite;
        }
        if (icon)
        {
            var c = icon.color;
            float a = available ? 1f : unavailableIconAlpha;
            if (!Mathf.Approximately(c.a, a)) { c.a = a; icon.color = c; }
        }
    }
}
