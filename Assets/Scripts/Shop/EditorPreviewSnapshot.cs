#if UNITY_EDITOR
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace CosmicCargo.Shop
{
    /// <summary>
    /// Chụp / trả lại CHÍNH XÁC giá trị gốc của các component mà preview ở Edit mode ghi đè (bố cục thanh nav, nút "Màn 1"...).
    /// Lưu từng thuộc tính số/bool/enum qua SerializedObject (float dạng round-trip, không làm tròn) nên trả lại đúng từng bit →
    /// không sinh override thừa khi lưu. Ảnh chụp được giữ cả trong SessionState nên sống qua reload code: khi component bật lại
    /// sau reload, <see cref="Restore"/> trả giá trị gốc trước khi preview chụp lại. Chỉ có trong Editor.
    /// </summary>
    internal sealed class EditorPreviewSnapshot
    {
        private const char ObjSep = '\u0001', PropSep = '\u0002', FieldSep = '\u0003';
        private readonly Object owner;
        private readonly string tag;
        private string key;
        private Object[] targets;
        private string[] data;

        public EditorPreviewSnapshot(Object owner, string tag) { this.owner = owner; this.tag = tag; }

        public bool Captured => targets != null;

        private string Key
        {
            get
            {
                if (key == null && owner) key = "CosmicCargo.EditorPreview." + tag + "." + GlobalObjectId.GetGlobalObjectIdSlow(owner);
                return key;
            }
        }

        /// <summary>Chụp giá trị hiện tại (giả định là giá trị gốc). Gọi trước khi preview ghi đè lần đầu.</summary>
        public void Capture(List<Object> list)
        {
            if (targets != null) return;
            RestoreLeftover();
            targets = list.ToArray();
            data = new string[targets.Length];
            var session = new StringBuilder();
            for (int i = 0; i < targets.Length; i++)
            {
                data[i] = Serialize(targets[i]);
                if (i > 0) session.Append(ObjSep);
                session.Append(GlobalObjectId.GetGlobalObjectIdSlow(targets[i])).Append(PropSep).Append(data[i]);
            }
            if (Key != null) SessionState.SetString(Key, session.ToString());
        }

        /// <summary>Trả giá trị gốc (từ bộ nhớ, hoặc từ SessionState nếu vừa reload code) và xoá ảnh chụp.</summary>
        public void Restore()
        {
            if (restoring) return; // gỡ override bắn sự kiện prefab → preview gọi Restore lồng; chặn đệ quy
            restoring = true;
            try
            {
                if (targets != null)
                {
                    var t = targets; var d = data;
                    targets = null; data = null; // xoá trước khi áp
                    if (Key != null) SessionState.EraseString(Key);
                    for (int i = 0; i < t.Length; i++) if (t[i]) Apply(t[i], d[i]);
                }
                else RestoreLeftover();
            }
            finally { restoring = false; }
        }

        private static bool restoring;

        /// <summary>Đang trả giá trị gốc: gỡ override làm Unity gọi lại OnEnable của instance prefab → preview không được chạy / chụp lúc này.</summary>
        public static bool Busy => restoring;

        private void RestoreLeftover()
        {
            if (Key == null) return;
            string all = SessionState.GetString(Key, "");
            if (string.IsNullOrEmpty(all)) return;
            SessionState.EraseString(Key);
            foreach (var entry in all.Split(ObjSep))
            {
                int cut = entry.IndexOf(PropSep);
                if (cut <= 0 || !GlobalObjectId.TryParse(entry.Substring(0, cut), out var id)) continue;
                var obj = GlobalObjectId.GlobalObjectIdentifierToObjectSlow(id);
                if (obj) Apply(obj, entry.Substring(cut + 1));
            }
            SessionState.EraseString(Key);
        }

        private const string RectTag = "#rect";
        private static readonly string[] RectPaths = { "m_AnchorMin.x", "m_AnchorMin.y", "m_AnchorMax.x", "m_AnchorMax.y", "m_Pivot.x", "m_Pivot.y",
            "m_AnchoredPosition.x", "m_AnchoredPosition.y", "m_SizeDelta.x", "m_SizeDelta.y", "m_LocalScale.x", "m_LocalScale.y", "m_LocalScale.z",
            "m_LocalRotation.x", "m_LocalRotation.y", "m_LocalRotation.z", "m_LocalRotation.w" };

        // RectTransform: chụp/trả qua API (không qua SerializedObject, vì ghi m_* trực tiếp làm anchoredPosition bị tính lại kèm sai số).
        private static string SerializeRect(RectTransform t)
        {
            float[] v = { t.anchorMin.x, t.anchorMin.y, t.anchorMax.x, t.anchorMax.y, t.pivot.x, t.pivot.y, t.anchoredPosition.x, t.anchoredPosition.y,
                t.sizeDelta.x, t.sizeDelta.y, t.localScale.x, t.localScale.y, t.localScale.z, t.localRotation.x, t.localRotation.y, t.localRotation.z, t.localRotation.w };
            var sb = new StringBuilder(RectTag);
            foreach (var f in v) sb.Append(FieldSep).Append(f.ToString("R", CultureInfo.InvariantCulture));
            return sb.ToString();
        }

        private static void ApplyRect(RectTransform t, string serialized)
        {
            var f = serialized.Split(FieldSep);
            if (f.Length != 18) return;
            float V(int i) => float.Parse(f[i + 1], CultureInfo.InvariantCulture);
            t.anchorMin = new Vector2(V(0), V(1)); t.anchorMax = new Vector2(V(2), V(3)); t.pivot = new Vector2(V(4), V(5));
            t.sizeDelta = new Vector2(V(8), V(9)); t.anchoredPosition = new Vector2(V(6), V(7));
            t.localScale = new Vector3(V(10), V(11), V(12)); t.localRotation = new Quaternion(V(13), V(14), V(15), V(16));
            RevertEqualOverrides(t, RectPaths);
        }

        /// <summary>Instance của prefab: thuộc tính đang override nhưng trùng giá trị prefab gốc → gỡ override.</summary>
        private static void RevertEqualOverrides(Object target, IEnumerable<string> paths)
        {
            if (!PrefabUtility.IsPartOfPrefabInstance(target)) return;
            var source = PrefabUtility.GetCorrespondingObjectFromSource(target);
            if (!source) return;
            var so = new SerializedObject(target); var src = new SerializedObject(source);
            foreach (var path in paths)
            {
                var p = so.FindProperty(path); var s = src.FindProperty(path);
                if (p == null || s == null || !p.prefabOverride) continue;
                if (SerializedProperty.DataEquals(p, s)) PrefabUtility.RevertPropertyOverride(p, InteractionMode.AutomatedAction);
            }
        }

        // path FieldSep type FieldSep value, các thuộc tính cách nhau PropSep.
        private static string Serialize(Object target)
        {
            if (target is RectTransform rt) return SerializeRect(rt);
            var sb = new StringBuilder();
            var so = new SerializedObject(target);
            var it = so.GetIterator();
            bool enter = true, rect = target is RectTransform;
            while (it.Next(enter))
            {
                enter = true;
                if (it.isArray && it.propertyType != SerializedPropertyType.String) { enter = false; continue; } // bỏ mảng (TMP...)
                // RectTransform: m_LocalPosition do Unity suy ra từ anchor/anchoredPosition/sizeDelta; ghi lại nó sẽ làm
                // anchoredPosition bị tính lại kèm sai số làm tròn → bỏ qua.
                if (rect && it.propertyPath.StartsWith("m_LocalPosition")) { enter = false; continue; }
                string v;
                switch (it.propertyType)
                {
                    case SerializedPropertyType.Float: v = it.floatValue.ToString("R", CultureInfo.InvariantCulture); break;
                    case SerializedPropertyType.Integer: v = it.longValue.ToString(CultureInfo.InvariantCulture); break;
                    case SerializedPropertyType.Boolean: v = it.boolValue ? "1" : "0"; break;
                    case SerializedPropertyType.Enum: v = it.intValue.ToString(CultureInfo.InvariantCulture); break;
                    default: continue;
                }
                if (sb.Length > 0) sb.Append(PropSep);
                sb.Append(it.propertyPath).Append(FieldSep).Append((int)it.propertyType).Append(FieldSep).Append(v);
            }
            return sb.ToString();
        }

        private static void Apply(Object target, string serialized)
        {
            if (string.IsNullOrEmpty(serialized)) return;
            if (serialized.StartsWith(RectTag)) { if (target is RectTransform rt) ApplyRect(rt, serialized); return; }
            var so = new SerializedObject(target);
            bool changed = false;
            var changedPaths = new List<string>();
            foreach (var item in serialized.Split(PropSep))
            {
                var f = item.Split(FieldSep);
                if (f.Length != 3) continue;
                var p = so.FindProperty(f[0]);
                if (p == null) continue;
                bool before = changed; changed = false;
                switch ((SerializedPropertyType)int.Parse(f[1], CultureInfo.InvariantCulture))
                {
                    case SerializedPropertyType.Float:
                        float fv = float.Parse(f[2], CultureInfo.InvariantCulture);
                        if (p.floatValue != fv) { p.floatValue = fv; changed = true; }
                        break;
                    case SerializedPropertyType.Integer:
                        long lv = long.Parse(f[2], CultureInfo.InvariantCulture);
                        if (p.longValue != lv) { p.longValue = lv; changed = true; }
                        break;
                    case SerializedPropertyType.Boolean:
                        bool bv = f[2] == "1";
                        if (p.boolValue != bv) { p.boolValue = bv; changed = true; }
                        break;
                    case SerializedPropertyType.Enum:
                        int ev = int.Parse(f[2], CultureInfo.InvariantCulture);
                        if (p.intValue != ev) { p.intValue = ev; changed = true; }
                        break;
                }
                if (changed) changedPaths.Add(f[0]);
                changed |= before;
            }
            if (!changed) return;
            so.ApplyModifiedPropertiesWithoutUndo();
            RevertEqualOverrides(target, changedPaths); // không để dòng override "trùng giá trị" trong file
        }
    }
}
#endif
