#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;

namespace CosmicCargo.Shop
{
    public sealed partial class BottomNavigation
    {
        private readonly PreviewTab[] previewTabs = new PreviewTab[3];
        private DrivenRectTransformTracker previewTracker;
        private bool previewApplied;
        private bool savingPreviewScene;
        private bool previewDrivesIconPosition;
        private int previewTab = -1;

        private bool IsPrefabPreviewStage() => PrefabStageUtility.GetPrefabStage(gameObject) != null;

        private struct PreviewTab
        {
            internal Image Icon;
            internal RectTransform Motion;
            internal TMP_Text Label;
            internal NavigationActiveIndicator Indicator;
            internal Vector2 IconPosition, LabelPosition;
            internal Vector3 IconScale, LabelScale, PreviewIconScale, PreviewLabelScale;
            internal float LabelAlpha;
            internal Color IndicatorColor;
            internal bool DrivesLabelPosition;
        }

        private void BindEditorPreview()
        {
            RestoreNavPreview(); // sau reload code: trả giá trị gốc còn lưu trong SessionState trước khi preview chụp lại
            EditorSceneManager.sceneSaving += BeforePreviewSceneSave;
            PrefabStage.prefabSaving += BeforePreviewPrefabChange;
            PrefabUtility.prefabInstanceApplying += BeforePreviewPrefabChange;
            PrefabUtility.prefabInstanceReverting += BeforePreviewPrefabChange;
            EditorApplication.playModeStateChanged += PreviewPlayModeChanged;
            AssemblyReloadEvents.beforeAssemblyReload += RestoreEditorPreview;
        }

        private void UnbindEditorPreview()
        {
            EditorSceneManager.sceneSaving -= BeforePreviewSceneSave;
            PrefabStage.prefabSaving -= BeforePreviewPrefabChange;
            PrefabUtility.prefabInstanceApplying -= BeforePreviewPrefabChange;
            PrefabUtility.prefabInstanceReverting -= BeforePreviewPrefabChange;
            EditorApplication.playModeStateChanged -= PreviewPlayModeChanged;
            EditorApplication.delayCall -= ResumeEditorPreview;
            AssemblyReloadEvents.beforeAssemblyReload -= RestoreEditorPreview;
            savingPreviewScene = false;
            RestoreEditorPreview();
        }

        private void RefreshEditorPreview()
        {
            int activeTab = previewTab >= 0 ? previewTab : SelectedIndex(gameObject.scene.name);
            if (activeTab < 0 && IsPrefabPreviewStage()) activeTab = 0;
            if (!isActiveAndEnabled || savingPreviewScene ||
                (EditorApplication.isPlayingOrWillChangePlaymode && !IsPrefabPreviewStage()) ||
                activeTab < 0 ||
                tabIcons?.Length != 3 || tabLabels?.Length != 3) return;
            if (previewApplied)
                for (int i = 0; i < previewTabs.Length; i++)
                    if (previewTabs[i].Icon != tabIcons[i] || previewTabs[i].Label != tabLabels[i])
                    {
                        RestoreEditorPreview();
                        break;
                    }
            if (!previewApplied)
            {
                previewDrivesIconPosition = compensateLegacyTabOffset || selectedLift != 0;
                for (int i = 0; i < previewTabs.Length; i++)
                    if (!tabIcons[i] || !tabLabels[i]) return;
                for (int i = 0; i < previewTabs.Length; i++)
                {
                    var icon = IconMotionAt(i);
                    var label = tabLabels[i].rectTransform;
                    bool usesArtworkAsMotion = icon == tabIcons[i].rectTransform;
                    previewTabs[i] = new PreviewTab
                    {
                        IconPosition = usesArtworkAsMotion ? icon.anchoredPosition : Vector2.zero,
                        LabelPosition = label.anchoredPosition,
                        Icon = tabIcons[i],
                        Motion = icon,
                        Label = tabLabels[i],
                        Indicator = IndicatorAt(i) ? activeIndicators[i] : null,
                        IconScale = usesArtworkAsMotion ? ReadVisibleEditorScale(icon) : Vector3.one,
                        LabelScale = ReadVisibleEditorScale(label),
                        PreviewIconScale = icon.localScale,
                        PreviewLabelScale = label.localScale,
                        LabelAlpha = tabLabels[i].alpha,
                        IndicatorColor = IndicatorAt(i) ? activeIndicators[i].color : Color.clear,
                        DrivesLabelPosition = !usesArtworkAsMotion || compensateLegacyTabOffset
                    };
                    // Only the dedicated wrapper can be driven without locking the editable icon.
                    if (!usesArtworkAsMotion)
                        previewTracker.Add(this, icon, DrivenTransformProperties.AnchoredPosition | DrivenTransformProperties.Scale);
                    else if (previewDrivesIconPosition)
                        previewTracker.Add(this, icon, DrivenTransformProperties.AnchoredPosition);
                    if (previewTabs[i].DrivesLabelPosition)
                        previewTracker.Add(this, label, DrivenTransformProperties.AnchoredPositionY);
                }
                previewApplied = true;
            }
            for (int i = 0; i < previewTabs.Length; i++)
            {
                float weight = i == activeTab ? 1 : 0;
                ref var snapshot = ref previewTabs[i];
                ReadScaleEdits(ref snapshot);
                ApplyTabGeometry(i, snapshot.IconPosition, snapshot.LabelPosition, snapshot.IconScale, snapshot.LabelScale, weight, 0);
                snapshot.PreviewIconScale = snapshot.Motion.localScale;
                snapshot.PreviewLabelScale = snapshot.Label.rectTransform.localScale;
                ApplySelectionSurface(i, weight);
            }
            if (HasVisuals()) ApplyNavPreview(activeTab);
        }

        // ── Preview bố cục thanh mới ở Edit mode (giống lúc Play). Chụp giá trị gốc trước khi áp, trả lại trước khi
        // lưu scene/prefab, vào Play hay reload code → không ghi giá trị theo máy vào file. ──
        private EditorPreviewSnapshot navSnapshot;
        private EditorPreviewSnapshot NavSnapshot => navSnapshot ??= new EditorPreviewSnapshot(this, "nav");

        private void ApplyNavPreview(int activeTab)
        {
            if (EditorPreviewSnapshot.Busy) return;
            if (!NavSnapshot.Captured) CaptureNavPreview();
            ApplyBand();
            for (int i = 0; i < 3; i++) { var v = VisualAt(i); if (v) v.PreviewSelected(i == activeTab); }
            if (dividers == null || !home || !shop || !achievements) return;
            var rects = new[] { (RectTransform)home.transform, (RectTransform)shop.transform, (RectTransform)achievements.transform };
            var order = new[] { 0, 1, 2 };
            System.Array.Sort(order, (a, b) => rects[a].anchorMin.x.CompareTo(rects[b].anchorMin.x));
            for (int d = 0; d < dividers.Length && d < 2; d++)
            {
                var img = dividers[d]; if (!img) continue;
                bool hide = order[d] == activeTab || order[d + 1] == activeTab;
                var c = img.color; c.a = hide ? 0 : Mathf.Clamp01(dividerOpacity); img.color = c; img.enabled = !hide;
            }
        }

        private void CaptureNavPreview()
        {
            var list = new System.Collections.Generic.List<UnityEngine.Object>();
            void Add(Component c) { if (c && !list.Contains(c)) list.Add(c); }
            if (fullBleedBackground) { Add(fullBleedBackground); Add(fullBleedBackground.GetComponent<Image>()); }
            Add(safeContentArea);
            if (dividers != null) foreach (var d in dividers) if (d) { Add(d.rectTransform); Add(d); }
            for (int i = 0; i < 3; i++) { var v = VisualAt(i); if (v) v.CollectPreviewTargets(list); }
            NavSnapshot.Capture(list);
        }

        /// <summary>Trả giá trị gốc (cả khi vừa reload code: lấy từ SessionState).</summary>
        private void RestoreNavPreview()
        {
            NavSnapshot.Restore();
            bandApplied = false;
            for (int i = 0; i < 3; i++) { var v = VisualAt(i); if (v) v.ResetPreview(); }
        }

        private void RestoreEditorPreview()
        {
            RestoreNavPreview();
            if (!previewApplied) return;
            previewApplied = false;
            previewTracker.Clear();
            for (int i = 0; i < previewTabs.Length; i++)
            {
                ref var snapshot = ref previewTabs[i];
                ReadScaleEdits(ref snapshot);
                if (snapshot.Motion)
                {
                    if (previewDrivesIconPosition || (snapshot.Icon && snapshot.Motion != snapshot.Icon.rectTransform))
                        snapshot.Motion.anchoredPosition = snapshot.IconPosition;
                    snapshot.Motion.localScale = snapshot.IconScale;
                }
                if (snapshot.Label)
                {
                    if (snapshot.DrivesLabelPosition)
                    {
                        var rect = snapshot.Label.rectTransform;
                        rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, snapshot.LabelPosition.y);
                    }
                    snapshot.Label.rectTransform.localScale = snapshot.LabelScale;
                    snapshot.Label.alpha = snapshot.LabelAlpha;
                }
                if (snapshot.Indicator) snapshot.Indicator.color = snapshot.IndicatorColor;
                if (cellStyles != null && i < cellStyles.Length && cellStyles[i]) cellStyles[i].SetSelected(0);
            }
        }

        private static Vector3 ReadVisibleEditorScale(RectTransform rect)
        {
            if (!IsCollapsedScale(rect.localScale)) return rect.localScale;
            var source = PrefabUtility.GetCorrespondingObjectFromSource(rect);
            return source ? VisibleScale(source.localScale) : Vector3.one;
        }

        private static void ReadScaleEdits(ref PreviewTab snapshot)
        {
            if (snapshot.Icon && snapshot.Motion == snapshot.Icon.rectTransform &&
                snapshot.Motion.localScale != snapshot.PreviewIconScale)
                snapshot.IconScale = ReadVisibleEditorScale(snapshot.Motion);
            if (snapshot.Label && snapshot.Label.rectTransform.localScale != snapshot.PreviewLabelScale)
                snapshot.LabelScale = ReadVisibleEditorScale(snapshot.Label.rectTransform);
        }

        private bool IndicatorAt(int i) =>
            activeIndicators != null && i < activeIndicators.Length && activeIndicators[i];

        private void BeforePreviewSceneSave(Scene scene, string path)
        {
            if (scene == gameObject.scene) SuspendEditorPreview();
        }

        private void BeforePreviewPrefabChange(GameObject instance)
        {
            if (instance && transform.IsChildOf(instance.transform)) SuspendEditorPreview();
        }

        private void SuspendEditorPreview()
        {
            savingPreviewScene = true;
            RestoreEditorPreview();
            EditorApplication.delayCall -= ResumeEditorPreview;
            EditorApplication.delayCall += ResumeEditorPreview;
        }

        private void ResumeEditorPreview()
        {
            savingPreviewScene = false;
            RefreshEditorPreview();
        }

        private void PreviewPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingEditMode) RestoreEditorPreview();
            if (state == PlayModeStateChange.EnteredEditMode) EditorApplication.QueuePlayerLoopUpdate();
        }

        [ContextMenu("Preview/Shop")]
        private void PreviewShop() => SetEditorPreviewTab(1);

        [ContextMenu("Preview/Home")]
        private void PreviewHome() => SetEditorPreviewTab(0);

        [ContextMenu("Preview/Achievement")]
        private void PreviewAchievement() => SetEditorPreviewTab(2);

        [ContextMenu("Preview/Reset to Scene")]
        private void ResetEditorPreviewTab() => SetEditorPreviewTab(-1);

        internal void SetEditorPreviewTab(int index)
        {
            if (Application.IsPlaying(gameObject)) return;
            RestoreEditorPreview();
            previewTab = index;
            RefreshEditorPreview();
        }
    }
}
#endif
