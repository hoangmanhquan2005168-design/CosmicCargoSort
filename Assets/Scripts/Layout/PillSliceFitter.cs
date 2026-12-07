using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Chỉ trình bày (data-only): giữ mũ hai đầu của Image viên thuốc / bo góc (Sliced) không bị méo.
/// - Sprite 3-slice (viền trên/dưới = 0): chiều cao co giãn cả ảnh, nên đặt pixelsPerUnitMultiplier
///   = chiều cao gốc / chiều cao hiển thị → mũ co đúng tỉ lệ như chiều cao (nửa hình tròn đúng như art).
/// - Sprite 9-slice: giữ multiplier đã đặt, chỉ nâng lên khi rect nhỏ hơn tổng viền (nếu không Unity
///   sẽ ép viền theo một trục, làm đầu bẹp/nhọn).
/// Tính lại khi rect đổi (kể cả do script khác đổi sizeDelta) hoặc khi sprite đổi. Chạy cả trong build.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(Image))]
public sealed class PillSliceFitter : UIBehaviour
{
    [Tooltip("Multiplier thiết kế cho sprite 9-slice; fitter không bao giờ đặt thấp hơn giá trị này. " +
             "0 = lấy multiplier hiện có của Image ở lần áp dụng đầu tiên.")]
    [SerializeField, Min(0f)] private float authoredMultiplier;

    private Image image;
    private Sprite lastSprite;
    private Vector2 lastSize;

    public float AuthoredMultiplier { get => authoredMultiplier; set => authoredMultiplier = Mathf.Max(0.01f, value); }

    /// <summary>Multiplier cần cho sprite và kích thước rect cho trước (không đổi gì). 0 nếu không áp dụng được.</summary>
    public static float RequiredMultiplier(Sprite sprite, Vector2 size, float referencePixelsPerUnit, float authored)
    {
        if (!sprite || size.x <= 0 || size.y <= 0) return 0;
        var b = sprite.border;
        if (b.x + b.z <= 0 && b.y + b.w <= 0) return 0;
        float unit = referencePixelsPerUnit / sprite.pixelsPerUnit; // đơn vị local trên 1 px sprite khi multiplier = 1
        if (b.y + b.w <= 0) return sprite.rect.height * unit / size.y;
        float need = Mathf.Max((b.y + b.w) * unit / size.y, (b.x + b.z) * unit / size.x);
        return Mathf.Max(authored, need);
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        Apply();
    }

    protected override void OnRectTransformDimensionsChange()
    {
        base.OnRectTransformDimensionsChange();
        Apply();
    }

    private void LateUpdate()
    {
        // Sprite có thể bị script khác đổi (trạng thái nút); rect đã có callback riêng nhưng kiểm lại cho chắc.
        if (!image) image = GetComponent<Image>();
        if (!image) return;
        var size = ((RectTransform)transform).rect.size;
        if (image.sprite != lastSprite || size != lastSize) Apply();
    }

#if UNITY_EDITOR
    protected override void OnValidate()
    {
        base.OnValidate();
        Apply();
    }
#endif

    public void Apply()
    {
        if (!image) image = GetComponent<Image>();
        if (!image) return;
        var rt = (RectTransform)transform;
        lastSprite = image.sprite;
        lastSize = rt.rect.size;
        if (image.type != Image.Type.Sliced) return;
        if (authoredMultiplier <= 0) authoredMultiplier = image.pixelsPerUnitMultiplier;
        float reference = image.canvas ? image.canvas.referencePixelsPerUnit : 100f;
        float value = RequiredMultiplier(image.sprite, lastSize, reference, authoredMultiplier);
        if (value <= 0) return;
        if (Mathf.Abs(image.pixelsPerUnitMultiplier - value) > 1e-4f) image.pixelsPerUnitMultiplier = value;
    }
}
