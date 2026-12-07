using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Serialization;
using UnityEngine.UI;

namespace CosmicCargo.Shop
{
    [ExecuteAlways]
    public sealed partial class BottomNavigation : MonoBehaviour
    {
        public Button home, shop, achievements;
        public Image[] tabSurfaces;
        public Image[] tabIcons;
        public RectTransform[] tabIconMotion;
        public TMP_Text[] tabLabels;
        public NavigationActiveIndicator[] activeIndicators;
        public NavigationCellSurface[] cellStyles;
        [Tooltip("Hình tab mới (theo index: 0 Home, 1 Shop, 2 Achievements). Có thì thay hiệu ứng scale/nhô cũ của icon và chữ.")]
        public NavTabVisual[] tabVisuals;
        public RectTransform fullBleedBackground, safeContentArea, tabsContainer;
        [Tooltip("Đẩy viền ngoài của panel chọn ở hai ô biên ra khỏi màn hình.")]
        public bool edgeToEdgeTabPanels = true;
        public float selectedScale = 1.38f, selectedLift = 56f, selectionDuration = .26f;
        [Range(0, 1)] public float inactiveLabelAlpha;
        public bool showSelectedLabel = true;
        [Min(0)] public float selectedLabelGap = 10f;
        [FormerlySerializedAs("showSelectionDecoration")]
        public bool showSelectionGlow = true;
        public bool compensateLegacyTabOffset = true;
        private Vector2[] neutralPositions;
        private Vector2[] neutralLabelPositions;
        private Vector3[] neutralIconScales, neutralLabelScales;
        private float[] emphasis, startEmphasis, pressed;
        private bool[] held;
        private float animationAge;
        private int selected = -1;
        internal RectTransform IconMotionAt(int index) =>
            tabIconMotion != null && index < tabIconMotion.Length && tabIconMotion[index]
                ? tabIconMotion[index] : tabIcons[index].rectTransform;
        private void LateUpdate()
        {
            if(Application.IsPlaying(gameObject))TickSelection(Time.unscaledDeltaTime);
#if UNITY_EDITOR
            else RefreshEditorPreview();
#endif
        }

        private void CacheVisuals()
        {
            if(neutralPositions!=null&&neutralPositions.Length==3&&neutralLabelPositions!=null&&neutralLabelPositions.Length==3&&emphasis!=null&&emphasis.Length==3&&held!=null&&held.Length==3&&pressed!=null&&pressed.Length==3)return;
            if(tabIcons==null||tabIcons.Length!=3||tabLabels==null||tabLabels.Length!=3)return;
            neutralPositions=new Vector2[3];neutralLabelPositions=new Vector2[3];emphasis=new float[3];startEmphasis=new float[3];pressed=new float[3];held=new bool[3];
            neutralIconScales = new Vector3[3];
            neutralLabelScales = new Vector3[3];
            for(int i=0;i<3;i++){
                var motion = IconMotionAt(i);
                bool usesArtworkAsMotion = motion == tabIcons[i].rectTransform;
                neutralPositions[i] = usesArtworkAsMotion ? motion.anchoredPosition : Vector2.zero;
                neutralLabelPositions[i]=tabLabels[i].rectTransform.anchoredPosition;
                neutralIconScales[i] = usesArtworkAsMotion ? VisibleScale(motion.localScale) : Vector3.one;
                neutralLabelScales[i] = VisibleScale(tabLabels[i].rectTransform.localScale);
            }
        }
        private static bool IsCollapsedScale(Vector3 scale) => scale.x == 0 || scale.y == 0;
        private static Vector3 VisibleScale(Vector3 scale) => IsCollapsedScale(scale) ? Vector3.one : scale;
        private void OnEnable()
        {
#if UNITY_EDITOR
            if (!Application.IsPlaying(gameObject))
            {
                BindEditorPreview();
                RefreshEditorPreview();
                return;
            }
            UnbindEditorPreview();
#endif
            RefreshActiveTab();
            home.onClick.AddListener(OpenHome);shop.onClick.AddListener(OpenShop);achievements.onClick.AddListener(OpenAchievements);
        }
        private void OnDisable()
        {
#if UNITY_EDITOR
            UnbindEditorPreview();
#endif
            if(home)home.onClick.RemoveListener(OpenHome);if(shop)shop.onClick.RemoveListener(OpenShop);if(achievements)achievements.onClick.RemoveListener(OpenAchievements);
            if(held!=null)for(int i=0;i<held.Length;i++)held[i]=false;
            if(pressed!=null)for(int i=0;i<pressed.Length;i++)pressed[i]=0;
        }
        public void RefreshActiveTab()
        {
#if UNITY_EDITOR
            if (!Application.IsPlaying(gameObject))
            {
                RefreshEditorPreview();
                return;
            }
#endif
            CacheVisuals();if(neutralPositions==null)return;
            string current=gameObject.scene.name;
            selected=SelectedIndex(current);
            animationAge=selectionDuration;
            for(int i=0;i<3;i++)startEmphasis[i]=i==selected?1:0;
            // Hình: vào từ nav (bàn giao còn hạn) → chạy từ tab cũ sang tab mới; còn lại đặt thẳng. Không ảnh hưởng điều hướng.
            if(HasVisuals())ApplyBand();
            bool handoff=NavTabVisual.TakeHandoff(selected,out int from,out float elapsed);
            if(handoff&&HasVisuals()){animationAge=0;for(int i=0;i<3;i++)startEmphasis[i]=i==from?1:0;}
            for(int i=0;i<3;i++){var v=VisualAt(i);if(!v)continue;
                if(handoff){v.SetSelected(i==from,false);v.SetSelected(i==selected,true);v.Tick(elapsed);}else v.SetSelected(i==selected,false);}
            // Tiếp tục cùng nhịp từ scene trước, không phát lại animation đã chạy.
            TickSelection(handoff?elapsed:0);
        }
        private NavTabVisual VisualAt(int i)=>tabVisuals!=null&&i>=0&&i<tabVisuals.Length?tabVisuals[i]:null;
        private bool HasVisuals(){for(int i=0;i<3;i++)if(VisualAt(i))return true;return false;}

        // ── Bố cục thanh (chỉ khi có NavTabVisual; chỉ hình, không đụng điều hướng). Ba ô luôn rộng bằng nhau. ──
        [Tooltip("Vạch chia giữa các ô (trái → phải). Ẩn mờ khi sát ô đang chọn.")]
        public UnityEngine.UI.Image[] dividers;
        [Range(0.15f, 1f), Tooltip("Độ đậm của vạch chia khi đứng giữa hai ô. Giảm nhẹ để các ô liền nhau tự nhiên hơn.")]
        public float dividerOpacity = .34f;
        private Rect bandSafe;
        private Vector2 bandScreen, bandCanvas;
        private bool bandApplied;
        private bool bandEdgeToEdge;
        private float bandHeight, bandBottom, bandBoost = 1;
        private Vector2 bandBleed;
        /// <summary>Phần nền tràn ra ngoài màn hình (x: mỗi bên, y: dưới), đơn vị canvas.</summary>
        public Vector2 PanelBleed { get { ApplyBand(); return bandBleed; } }
        private int[] tabOrder;

        internal CosmicCargo.Motion.BottomNavMotion NavProfile
        {
            get { for(int i=0;i<3;i++){var v=VisualAt(i);if(v)return v.Profile;} return null; }
        }

        /// <summary>Chiều cao phần nội dung thanh B (đơn vị canvas). 0 nếu không dùng bố cục mới.</summary>
        public float BarHeight { get { ApplyBand(); return bandHeight; } }
        /// <summary>Đáy phần nội dung thanh so với đáy màn hình (= insetUse × inset đáy), đơn vị canvas.</summary>
        public float BottomInset { get { ApplyBand(); return bandBottom; } }
        /// <summary>Phần icon tab chọn nhô lên khỏi mép trên thanh (đơn vị canvas, đã tính hệ số máy dài).</summary>
        public float SelectedProtrusion
        {
            get { ApplyBand(); return SelectedProtrusionAt(bandHeight,bandBoost,bandBottom); }
        }

        private float SelectedProtrusionAt(float bar,float iconBoost,float bottom)
        {
            int index=Application.IsPlaying(gameObject)?selected:SelectedIndex(gameObject.scene.name);
#if UNITY_EDITOR
            if(!Application.IsPlaying(gameObject)&&previewTab>=0)index=previewTab;
#endif
            var visual=VisualAt(index>=0?index:0);
            if(visual)return visual.PeekSelectedProtrusion(bar,iconBoost,bottom);
            var p=NavProfile;return p!=null?Mathf.Max(0,p.selectedBottomRatio+p.selectedHeightRatio*iconBoost-1)*bar:0;
        }

        /// <summary>B = clamp(min(W × widthRatio, H × screenRatio)) × (1 − shrink × tall); icon/chữ × (1 + boost × tall).
        /// Ô tab bắt đầu từ insetUse × inset; nền thanh phủ từ mép màn hình (gồm cả inset).</summary>
        /// <summary>Tính B, đáy ô tab (insetUse × inset) và hệ số icon máy dài — thuần, không đổi gì trên scene.</summary>
        private static void ComputeBand(CosmicCargo.Motion.BottomNavMotion p,Vector2 canvasSize,Rect safe,Vector2 screen,out float bar,out float bottom,out float boost)
        {
            float inset=screen.y>0?Mathf.Max(0,safe.yMin)*canvasSize.y/screen.y:0;
            float tall=p.Tall(canvasSize.x>0?canvasSize.y/canvasSize.x:16f/9f); // tỉ lệ canvas = tỉ lệ màn (chạy được cả ở Edit mode)
            bar=p.BarHeight(canvasSize)*(1-p.tallBarShrink*tall);
            boost=1+p.tallIconBoost*tall;
            bottom=inset*p.insetUse;
        }

        /// <summary>Xem trước bố cục thanh mà không áp lên scene (cho NavBarClearance ở Edit mode).</summary>
        internal bool TryPeekLayout(out float bar,out float bottom,out float protrusion,out Vector2 canvasSize)
        {
            bar=bottom=protrusion=0;canvasSize=default;
            var p=NavProfile;var canvas=GetComponentInParent<Canvas>();
            if(p==null||!canvas)return false;
            canvasSize=((RectTransform)canvas.rootCanvas.transform).rect.size;
            ComputeBand(p,canvasSize,Screen.safeArea,new Vector2(Screen.width,Screen.height),out bar,out bottom,out float boost);
            protrusion=SelectedProtrusionAt(bar,boost,bottom);
            return bar>0;
        }

        private void ApplyBand()
        {
            var p=NavProfile;
            if(p==null||!fullBleedBackground||!safeContentArea)return;
            var canvas=GetComponentInParent<Canvas>();
            if(!canvas)return;
            var canvasSize=((RectTransform)canvas.rootCanvas.transform).rect.size;
            var safe=Screen.safeArea;var screen=new Vector2(Screen.width,Screen.height);
            if(bandApplied&&safe==bandSafe&&screen==bandScreen&&canvasSize==bandCanvas&&bandEdgeToEdge==edgeToEdgeTabPanels)return;
            bandApplied=true;bandSafe=safe;bandScreen=screen;bandCanvas=canvasSize;
            bandEdgeToEdge=edgeToEdgeTabPanels;
            ComputeBand(p,canvasSize,safe,screen,out bandHeight,out bandBottom,out bandBoost);
            float height=bandHeight+bandBottom; // phần nhìn thấy: từ mép dưới màn hình tới mép trên thanh
            // Nền tràn ra ngoài màn hình trái/phải/dưới đúng bằng độ dày viền 9-slice hiển thị → không lộ góc bo/viền bên.
            var panel=fullBleedBackground.GetComponent<UnityEngine.UI.Image>();
            float bleedX=0,bleedY=0;
            if(panel&&panel.sprite&&panel.type==UnityEngine.UI.Image.Type.Sliced)
            {
                var spr=panel.sprite;var border=spr.border;float sh=Mathf.Max(1,spr.rect.height);
                // Chiều cao tổng T sao cho viền dưới hiển thị (border.y / ppum, ppum = sh / T) nằm trọn ngoài màn hình:
                // T = V / (1 − border.y / sh) (+ phần thêm). Viền trên giữ tỉ lệ sprite, không bị kéo giãn.
                float under=Mathf.Clamp(border.y/sh,0,.9f);
                float total=height/(1-under)+p.panelBleedExtra;
                float ppum=sh/total;
                bleedY=total-height;
                bleedX=Mathf.Max(border.x,border.z)/ppum+p.panelBleedExtra;
                panel.pixelsPerUnitMultiplier=Mathf.Max(.01f,ppum);
            }
            fullBleedBackground.anchorMin=new Vector2(0,0);fullBleedBackground.anchorMax=new Vector2(1,0);fullBleedBackground.pivot=new Vector2(.5f,0);
            fullBleedBackground.sizeDelta=new Vector2(2*bleedX,height+bleedY);
            fullBleedBackground.anchoredPosition=new Vector2(0,-bleedY);
            bandBleed=new Vector2(bleedX,bleedY);
            // Bù phần tràn của nền để ba ô luôn chia đúng bề rộng màn hình.
            safeContentArea.offsetMin=new Vector2(bleedX,bleedY+bandBottom);
            safeContentArea.offsetMax=new Vector2(-bleedX,0);
            // Vạch chia chỉ cao tới mép sáng của nền Simple, không đè lên phần viền phía trên.
            float dividerTopInset=panel&&panel.type==Image.Type.Simple?height*p.dividerTopInsetRatio:0;
            float dw=Mathf.Max(p.dividerMinWidth,p.dividerWidthRatio*bandHeight);
            if(dividers!=null)for(int d=0;d<dividers.Length;d++)
            {
                var img=dividers[d];if(!img)continue;var rt=img.rectTransform;
                float x=(d+1)/3f;
                rt.anchorMin=new Vector2(x,0);rt.anchorMax=new Vector2(x,1);rt.pivot=new Vector2(.5f,.5f);
                rt.offsetMin=new Vector2(-dw*.5f,-bandBottom);rt.offsetMax=new Vector2(dw*.5f,-dividerTopInset);
            }
            for (int i = 0; i < 3; i++)
            {
                var visual = VisualAt(i);
                if (visual) visual.SetBand(bandBoost, bandBottom, bandEdgeToEdge, dividerTopInset);
            }
        }

        /// <summary>Vạch chia sát ô đang chọn mờ đi theo độ chọn (crossfade cùng ô nền, selectionDuration).</summary>
        private void ApplyDividers()
        {
            if(dividers==null||dividers.Length==0||emphasis==null||!home||!shop||!achievements)return;
            if(tabOrder==null)
            {
                var rects=new[]{(RectTransform)home.transform,(RectTransform)shop.transform,(RectTransform)achievements.transform};
                tabOrder=new[]{0,1,2};
                System.Array.Sort(tabOrder,(a,b)=>rects[a].anchorMin.x.CompareTo(rects[b].anchorMin.x));
            }
            for(int d=0;d<dividers.Length&&d<2;d++)
            {
                var img=dividers[d];if(!img)continue;
                float a=1-Mathf.Max(emphasis[tabOrder[d]],emphasis[tabOrder[d+1]]);
                float opacity = Mathf.Clamp01(dividerOpacity);
                var c=img.color;float targetAlpha=opacity*a;
                if(!Mathf.Approximately(c.a,targetAlpha)){c.a=targetAlpha;img.color=c;}
                bool on=a>.001f;if(img.enabled!=on)img.enabled=on;
            }
        }
        private static int SelectedIndex(string scene) =>
            scene == "Home" ? 0 : scene == "Shop" ? 1 : scene == "Achievements" ? 2 : -1;
        public void SelectVisual(int index)
        {
            CacheVisuals();if(index<0||index>2||neutralPositions==null)return;
            selected=index;animationAge=0;
            for(int i=0;i<3;i++)startEmphasis[i]=emphasis[i];
            for(int i=0;i<3;i++){var v=VisualAt(i);if(v)v.SetSelected(i==index,true);}
            if(CosmicCargo.Motion.MotionRuntime.Reduced)TickSelection(selectionDuration);
        }
        public void SetPressed(int index,bool down){if(held!=null&&index>=0&&index<3)held[index]=down;}
        public void TickSelection(float delta)
        {
            if(emphasis==null)return;
            animationAge+=Mathf.Max(0,delta);float t=CosmicCargo.Motion.MotionRuntime.Reduced?1:Mathf.Clamp01(animationAge/Mathf.Max(.01f,selectionDuration));
            t=CosmicCargo.Motion.MotionRuntime.Ease(t,CosmicCargo.Motion.MotionEase.OutCubic);
            for(int i=0;i<3;i++){
                emphasis[i]=Mathf.Lerp(startEmphasis[i],i==selected?1:0,t);
                pressed[i]=CosmicCargo.Motion.MotionRuntime.Reduced?0:Mathf.MoveTowards(pressed[i],held[i]?1:0,delta/.1f);ApplyVisual(i);
            }
            if(HasVisuals()){ApplyBand();ApplyDividers();}
        }
        private void ApplyVisual(int i)
        {
            float weight=emphasis[i];
            var visual=VisualAt(i);
            if(visual)visual.SetPress(pressed[i]); // NavTabVisual lo icon + chữ; ở đây chỉ còn ô nền sáng
            else ApplyTabGeometry(i, neutralPositions[i], neutralLabelPositions[i], neutralIconScales[i], neutralLabelScales[i], weight, pressed[i]);
            ApplySelectionSurface(i, weight);
        }
        private void ApplyTabGeometry(int i, Vector2 iconBase, Vector2 labelBase, Vector3 iconScale, Vector3 labelScale, float weight, float press)
        {
            if (VisualAt(i)) return; // hình mới (cả preview Editor): không áp scale/nhô cũ
            var motion = IconMotionAt(i);
            var icon = tabIcons[i];
            var label = tabLabels[i];
            bool usesMotionWrapper = motion != icon.rectTransform;
            float legacyInset = compensateLegacyTabOffset ? 52 : 0;
            if (usesMotionWrapper || compensateLegacyTabOffset || selectedLift != 0)
                motion.anchoredPosition = iconBase + Vector2.up * (selectedLift * weight + legacyInset);
            motion.localScale = iconScale * (Mathf.Lerp(1, selectedScale, weight) * (1 - press * .035f));
            if (!usesMotionWrapper)
                label.rectTransform.localScale = labelScale * Mathf.Lerp(1, 1.12f, weight);

            if (usesMotionWrapper || compensateLegacyTabOffset)
            {
                var rect = label.rectTransform;
                var position = rect.anchoredPosition;
                position.y = usesMotionWrapper && showSelectedLabel && weight > 0
                    ? PositionBelowIcon(icon, rect)
                    : labelBase.y + legacyInset;
                if (!Mathf.Approximately(rect.anchoredPosition.y, position.y)) rect.anchoredPosition = position;
            }
            float alpha = showSelectedLabel ? Mathf.Lerp(inactiveLabelAlpha, 1, weight) : inactiveLabelAlpha;
            if (label.alpha != alpha) label.alpha = alpha;
        }

        private float PositionBelowIcon(Image icon, RectTransform label)
        {
            var artwork = icon.rectTransform;
            var bounds = artwork.rect;
            float bottom = bounds.yMin;
            if (icon.preserveAspect && icon.sprite)
            {
                var spriteSize = icon.sprite.rect.size;
                float fittedHeight = Mathf.Min(bounds.height, bounds.width * spriteSize.y / spriteSize.x);
                bottom += (bounds.height - fittedHeight) * artwork.pivot.y;
            }

            var parent = label.parent;
            float iconBottom = parent.InverseTransformPoint(artwork.TransformPoint(new Vector2(bounds.center.x, bottom))).y;
            float labelTop = parent.InverseTransformPoint(label.TransformPoint(new Vector2(label.rect.center.x, label.rect.yMax))).y;
            return label.anchoredPosition.y + iconBottom - selectedLabelGap - labelTop;
        }
        private void ApplySelectionSurface(int i, float weight)
        {
            if (cellStyles != null && i < cellStyles.Length && cellStyles[i])
                cellStyles[i].SetSelected(showSelectionGlow ? weight : 0);
            if (activeIndicators == null || i >= activeIndicators.Length || !activeIndicators[i]) return;
            var indicator = activeIndicators[i];
            var tint = indicator.color;
            if (Mathf.Approximately(tint.a, weight)) return;
            tint.a = weight;
            indicator.color = tint;
        }
        public void OpenHome(){Navigate("Home",0);}
        public void OpenShop(){Navigate("Shop",1);}
        public void OpenAchievements(){Navigate("Achievements",2);}
        private void Navigate(string destination,int index)
        {
            if(!Application.isPlaying||CosmicCargo.Motion.UiSceneTransition.Busy||gameObject.scene.name==destination)return;
            NavTabVisual.RecordHandoff(SelectedIndex(gameObject.scene.name)); // chỉ cho phần hình ở scene mới
            SelectVisual(index);
            if(!CosmicCargo.Motion.UiSceneTransition.Navigate(destination)){NavTabVisual.ClearHandoff();RefreshActiveTab();}
        }
    }
}
