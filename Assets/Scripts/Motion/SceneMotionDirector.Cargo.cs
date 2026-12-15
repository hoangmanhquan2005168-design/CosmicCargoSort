using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CosmicCargo.Motion
{
    // Same SceneMotionDirector component, presentation only. No quantity/slot mutations.
    public sealed partial class SceneMotionDirector
    {
        public Image[] orderIcons;
        public TMP_Text[] orderQuantities;
        public Image[] storageIcons;
        public RectTransform[] storageTargets;
        public Sprite[] productSprites;
        private readonly Queue<CargoRoute> cargoQueue=new Queue<CargoRoute>(32);
        private CargoRoute activeCargo;
        private Effect cargoEffect;
        private GameManager cargoOwner;
        private GameObject cargoEndingPanel;
        private float cargoAge, phaseDuration, presentationTime;
        private long acceptedReceipt;
        private string cargoSession;
        private int displayedOrder=-1;
        private CargoRequirement[] incomingOrder;
        private int incomingOrderIndex;
        private readonly StoredCargo[] projectedStorage=new StoredCargo[GameManager.StorageCapacity+1];
        private CargoPhase cargoPhase;
        [SerializeField] private TMP_Text[] outgoingNumbers;
        [SerializeField] private OrderCompletionMark[] completionMarks;
        [SerializeField] private RectTransform extraStorageSlot;
        [SerializeField] private Image extraStorageIcon;
        [SerializeField] private RectTransform extraStorageBooster;
        [SerializeField, Min(0f)] private float extraStorageSafePadding = 16f;
        public bool IsOrderRequirementComplete(int index) => completionMarks!=null && (uint)index<completionMarks.Length && completionMarks[index] && completionMarks[index].gameObject.activeSelf;
        private Vector3[] iconScales, iconPositions, numberScales, numberPositions, storageScales;
        private float[] numberFontSizes;
        private bool[] numberAutoSizing;
        private Vector3[] outgoingPositions, outgoingScales;
        private Color[] iconColors, numberColors, completionColors;
        private Color[] outgoingColors;
        public enum CargoPhase { Idle, Match, Anticipation, Flight, Impact, Count, Complete, Transition, Recognition, Acknowledged }
        public CargoPhase PresentationPhase => cargoPhase;
        public float PresentationTime => presentationTime;
        public float PhaseProgress => phaseDuration>0?Mathf.Clamp01(cargoAge/phaseDuration):0;
        // Optional audio/haptic adapters subscribe here and respect CosmicPreferences.
        // No final SFX is fabricated or loaded during a delivery.
        public event System.Action<CargoRoute,CargoPhase,float> CargoFeedback;
        private OrderDeliveryProfile Profile => activeCargo!=null&&activeCargo.sourceSlot>=0
            ? settings.CHAIN_DELIVERY : settings.NORMAL_DELIVERY;
        public bool HasPendingCargo => activeCargo!=null||cargoQueue.Count>0;
        public int PresentedCargoRoutes { get; private set; }
        public int StorageRouteEvents { get; private set; }
        public int StorageToOrderEvents { get; private set; }
        public CargoRoute ActiveCargoRoute => activeCargo;
        private CargoStorageGeometry storageGeometry;
        private RectTransform extraStorageOrderPanel;
        public bool CanShowExtraStorage
        {
            get
            {
                int last = GameManager.StorageCapacity - 1;
                if (storageTargets == null || storageTargets.Length != GameManager.StorageCapacity ||
                    storageIcons == null || storageIcons.Length != storageTargets.Length ||
                    !storageTargets[last] || !storageIcons[last] || storageIcons[last].rectTransform != storageTargets[last] ||
                    !extraStorageSlot || !extraStorageIcon || extraStorageIcon.transform.parent != extraStorageSlot) return false;
                if (!storageGeometry) storageGeometry = storageTargets[last].GetComponentInParent<CargoStorageGeometry>();
                return storageGeometry && storageGeometry.slots?.Length == storageTargets.Length &&
                    storageGeometry.targets?.Length == storageTargets.Length &&
                    storageTargets[last].parent == storageGeometry.slots[last];
            }
        }

        public void SetExtraStorage(bool active)
        {
            int capacity = GameManager.StorageCapacity;
            if (active)
            {
                if (!CanShowExtraStorage) return;
                extraStorageIcon.enabled = false;
                extraStorageSlot.gameObject.SetActive(true);
                System.Array.Resize(ref storageTargets, capacity + 1);
                storageTargets[capacity] = extraStorageIcon.rectTransform;
                System.Array.Resize(ref storageIcons, capacity + 1);
                storageIcons[capacity] = extraStorageIcon;
            }
            else
            {
                if (!storageGeometry || storageTargets.Length <= capacity) return;
                extraStorageSlot.gameObject.SetActive(false);
                System.Array.Resize(ref storageTargets, capacity);
                System.Array.Resize(ref storageIcons, capacity);
            }
            if (extraStorageBooster)
            {
                var buttonGroup = extraStorageBooster.GetComponent<CanvasGroup>();
                if (!buttonGroup) buttonGroup = extraStorageBooster.gameObject.AddComponent<CanvasGroup>();
                buttonGroup.alpha = active ? 0f : 1f;
                buttonGroup.blocksRaycasts = !active;
                buttonGroup.interactable = !active;
            }
            if (active)
            {
                extraStorageOrderPanel = GameObject.Find("OrderPanel")?.GetComponent<RectTransform>();
                PositionExtraStorageSlot();
                var group = extraStorageSlot.GetComponent<CanvasGroup>();
                if (!group) group = extraStorageSlot.gameObject.AddComponent<CanvasGroup>();
                var reveal = extraStorageSlot.GetComponent<UiMotion>();
                if (!reveal) reveal = extraStorageSlot.gameObject.AddComponent<UiMotion>();
                if (settings) reveal.PlayEntrance(settings.extraSlotRevealSeconds, .16f);
                group.blocksRaycasts = false;
                Burst(extraStorageSlot);
            }
        }

        // The seventh slot replaces the Extra Slot booster. Align the slot root to the
        // booster root; centering its offset tray instead raises the entire cargo frame
        // into the six permanent storage slots above it.
        private void PositionExtraStorageSlot()
        {
            if (!extraStorageSlot) return;
            if (extraStorageBooster)
            {
                var host = extraStorageBooster.parent as RectTransform;
                if (!host) return;
                if (extraStorageSlot.parent != host) extraStorageSlot.SetParent(host, false);
                extraStorageSlot.anchorMin = extraStorageSlot.anchorMax = new Vector2(.5f, .5f);
                extraStorageSlot.pivot = new Vector2(.5f, .5f);
                extraStorageSlot.localPosition = host.InverseTransformPoint(extraStorageBooster.TransformPoint(extraStorageBooster.rect.center));
                return;
            }
            var order = extraStorageOrderPanel;
            var parent = order ? order.parent as RectTransform : null;
            if (!parent) return;
            if (extraStorageSlot.parent != parent) extraStorageSlot.SetParent(parent, false);
            Vector2 edge = parent.InverseTransformPoint(order.TransformPoint(new Vector2(order.rect.xMin, order.rect.center.y)));
            float x = edge.x - extraStorageSlot.rect.width * .5f - extraStorageSafePadding;
            extraStorageSlot.anchorMin = extraStorageSlot.anchorMax = new Vector2(.5f, .5f);
            extraStorageSlot.pivot = new Vector2(.5f, .5f);
            extraStorageSlot.anchoredPosition = new Vector2(x, edge.y) - parent.rect.center;
        }

        private void PrepareOrderVisuals()
        {
            if(iconScales!=null||orderIcons==null||orderQuantities==null)return;
            ArrangeOrderTargets(orderIcons.Length);
            iconScales=new Vector3[orderIcons.Length];iconPositions=new Vector3[orderIcons.Length];iconColors=new Color[orderIcons.Length];
            numberScales=new Vector3[orderQuantities.Length];numberPositions=new Vector3[orderQuantities.Length];numberColors=new Color[orderQuantities.Length];
            numberFontSizes=new float[orderQuantities.Length];
            numberAutoSizing=new bool[orderQuantities.Length];
            System.Array.Resize(ref completionMarks, orderQuantities.Length);
            System.Array.Resize(ref outgoingNumbers, orderQuantities.Length);
            completionColors=new Color[orderQuantities.Length];
            outgoingPositions=new Vector3[orderQuantities.Length];
            outgoingScales=new Vector3[orderQuantities.Length];
            outgoingColors=new Color[orderQuantities.Length];
            quantityBadges=new Image[orderQuantities.Length];
            badgeColors=new Color[orderQuantities.Length];
            for(int i=0;i<orderIcons.Length;i++)if(orderIcons[i]){
                var motion=orderIcons[i].GetComponent<UiMotion>();if(motion){motion.Cancel();motion.enabled=false;}
                iconScales[i]=orderIcons[i].transform.localScale;iconPositions[i]=orderIcons[i].transform.localPosition;iconColors[i]=orderIcons[i].color;
            }
            for(int i=0;i<orderQuantities.Length;i++)if(orderQuantities[i]){
                var q=orderQuantities[i];var motion=q.GetComponent<UiMotion>();if(motion){motion.Cancel();motion.enabled=false;}
                numberScales[i]=q.transform.localScale;numberPositions[i]=q.transform.localPosition;numberColors[i]=q.color;
                numberFontSizes[i]=q.fontSize;
                numberAutoSizing[i]=q.enableAutoSizing;
                if (outgoingNumbers[i])
                {
                    outgoingPositions[i] = outgoingNumbers[i].transform.localPosition;
                    outgoingScales[i] = outgoingNumbers[i].transform.localScale;
                    outgoingColors[i] = outgoingNumbers[i].color;
                }
                if(completionMarks[i])completionColors[i]=completionMarks[i].color;
                quantityBadges[i]=q.transform.parent.GetComponent<Image>();
                if(quantityBadges[i])badgeColors[i]=quantityBadges[i].color;
            }
            storageScales=new Vector3[GameManager.StorageCapacity+1];
            storagePositions=new Vector3[GameManager.StorageCapacity+1];
            storageFits=new float[GameManager.StorageCapacity+1];
            for(int i=0;i<storageFits.Length;i++)storageFits[i]=1f;
            if(storageIcons!=null)for(int i=0;i<storageIcons.Length;i++)if(storageIcons[i]){storageScales[i]=storageIcons[i].transform.localScale;storagePositions[i]=storageIcons[i].transform.localPosition;}
            // The Extra Slot icon is captured here too, before any slot fit changes its transform.
            if(extraStorageIcon){storageScales[GameManager.StorageCapacity]=extraStorageIcon.transform.localScale;storagePositions[GameManager.StorageCapacity]=extraStorageIcon.transform.localPosition;}
        }
        private void RestoreOrderVisuals()
        {
            if(iconScales==null)return;
            for(int i=0;i<orderIcons.Length;i++)if(orderIcons[i]){orderIcons[i].transform.localScale=iconScales[i];orderIcons[i].transform.localPosition=iconPositions[i];orderIcons[i].color=iconColors[i];}
            for(int i=0;i<orderQuantities.Length;i++)if(orderQuantities[i]){
                orderQuantities[i].transform.localScale=numberScales[i];orderQuantities[i].transform.localPosition=numberPositions[i];orderQuantities[i].color=numberColors[i];
                if(completionMarks[i])completionMarks[i].color=completionColors[i];
                if(quantityBadges[i])quantityBadges[i].color=badgeColors[i];
                if(outgoingNumbers[i])outgoingNumbers[i].gameObject.SetActive(false);
            }
            if(storageIcons!=null)for(int i=0;i<storageIcons.Length;i++)if(storageIcons[i])storageIcons[i].transform.localScale=(storageScales[i]==Vector3.zero?Vector3.one:storageScales[i])*StoredFit(i);
        }
        // Stored items use the slot standard (ShelfVisualStandard.SlotDisplayScale) with the foot kept on
        // the tray. Flights to and from a slot end/start at the same pose, so the size changes smoothly.
        private Vector3[] storagePositions;
        private float[] storageFits;
        private float StoredFit(int slot) => storageFits!=null&&slot>=0&&slot<storageFits.Length?storageFits[slot]:1f;
        private float StorageFit(int slot, Sprite sprite, out float shift)
        {
            shift=0f;
            var icon=storageIcons!=null&&slot>=0&&slot<storageIcons.Length?storageIcons[slot]:null;
            if(!sprite||!icon||storagePositions==null||slot>=storagePositions.Length||!(icon.transform.parent is RectTransform slotRect))return 1f;
            var rt=icon.rectTransform;var baseScale=storageScales[slot]==Vector3.zero?Vector3.one:storageScales[slot];
            float foot=storagePositions[slot].y+(rt.rect.center.y-ShelfVisualStandard.SlotDrawnSize(sprite,rt.rect.size).y*.5f)*baseScale.y;
            float fit=ShelfVisualStandard.SlotDisplayScale(sprite,Vector2.Scale(rt.rect.size,baseScale),slotRect.rect.width,slotRect.rect.yMax-foot);
            shift=ShelfVisualStandard.SlotFootShift(sprite,rt,fit)*baseScale.y;
            return fit;
        }
        private void ApplyStorageFit(int slot)
        {
            if(storagePositions==null||slot<0||slot>=storageFits.Length||!storageIcons[slot])return;
            var icon=storageIcons[slot];float shift=0f;
            float fit=icon.enabled?StorageFit(slot,icon.sprite,out shift):1f;
            storageFits[slot]=fit;
            icon.transform.localScale=(storageScales[slot]==Vector3.zero?Vector3.one:storageScales[slot])*fit;
            icon.transform.localPosition=storagePositions[slot]+Vector3.up*shift;
        }
        /// <summary>Canvas point and proxy size of <paramref name="sprite"/> resting in a storage slot.</summary>
        private Vector3 StoragePoint(int slot, Sprite sprite, out Vector2 size)
        {
            var rt=storageTargets[slot];float fit=StorageFit(slot,sprite,out float shift);
            size=rt.rect.size*fit;
            if(storagePositions==null||slot>=storagePositions.Length||!rt.parent)return CanvasPoint(rt);
            return canvas.transform.InverseTransformPoint(rt.parent.TransformPoint(storagePositions[slot]+Vector3.up*shift));
        }
        public void ResetCargoPresentation(GameManager owner)
        {
            cargoEndingPanel=null;CancelEffects();ending=false;quietUntil=0;cargoOwner=owner;
            cargoSession=owner.PresentationSession;acceptedReceipt=0;presentationTime=0;
            PresentedCargoRoutes=StorageRouteEvents=StorageToOrderEvents=0;
            PrepareOrderVisuals();RefreshCargoState(owner);
        }
        public void PresentCargo(GameManager owner,CargoRoute route)
        {
            if(!owner||route==null||owner!=cargoOwner||route.session!=owner.PresentationSession||route.session!=cargoSession||route.receipt<=acceptedReceipt)return;
            acceptedReceipt=route.receipt;
            if(route.destination==CargoDestination.Order)DeliveryEvents++;
            if(route.destination==CargoDestination.Storage)StorageRouteEvents++;
            if(route.sourceSlot>=0)StorageToOrderEvents++;
            if(!settings||!canvas)return;
            cargoQueue.Enqueue(route);quietUntil=Time.unscaledTime+.6f;
            if(activeCargo==null)StartNextCargo();
        }
        private void DisplayOrder(CargoRequirement[] snapshot)
        {
            if(orderIcons==null||orderQuantities==null)return;
            ArrangeOrderTargets(snapshot?.Length??0);
            for(int i=0;i<orderIcons.Length;i++){
                bool visible=snapshot!=null&&i<snapshot.Length;
                if(orderIcons[i]){orderIcons[i].enabled=visible;if(visible&&productSprites!=null&&(uint)snapshot[i].type<productSprites.Length)orderIcons[i].sprite=productSprites[(int)snapshot[i].type];}
                if(i<orderQuantities.Length&&orderQuantities[i]){
                    if(visible)SetQuantity(i,snapshot[i].quantity);else{orderQuantities[i].text="";if(completionMarks!=null&&completionMarks[i])completionMarks[i].gameObject.SetActive(false);}
                }
            }
        }
        private void SetQuantity(int index,int quantity)
        {
            var label = orderQuantities[index];
            if (numberFontSizes != null)
            {
                label.enableAutoSizing = numberAutoSizing[index] || quantity >= 100;
                label.fontSize = numberFontSizes[index];
            }
            label.text=quantity>0?"x"+quantity:"";
            if(completionMarks!=null&&completionMarks[index])completionMarks[index].gameObject.SetActive(quantity==0);
        }
        private void RefreshStorage()
        {
            if(storageIcons==null)return;
            for(int i=0;i<storageIcons.Length;i++)if(storageIcons[i]){
                var stored=projectedStorage[i];storageIcons[i].enabled=stored!=null;storageIcons[i].sprite=stored?.sprite;
                ApplyStorageFit(i);
            }
        }
        public void RefreshCargoState(GameManager owner)
        {
            cargoOwner=owner;
            if(!HasPendingCargo&&owner){
                DisplayOrder(owner.GetOrderSnapshot());displayedOrder=owner.ActiveOrderIndex;
                for(int i=0;i<projectedStorage.Length;i++)projectedStorage[i]=owner.GetStored(i);
            }
            RefreshStorage();
        }
        private Vector3 CanvasPoint(RectTransform target) => canvas.transform.InverseTransformPoint(target.position);
        private RectTransform CargoTarget(CargoRoute route)
        {
            if(route.destination==CargoDestination.Storage)return storageTargets!=null&&route.destinationSlot>=0&&route.destinationSlot<storageTargets.Length?storageTargets[route.destinationSlot]:null;
            return orderIcons!=null&&route.requirementIndex>=0&&route.requirementIndex<orderIcons.Length&&orderIcons[route.requirementIndex]?orderIcons[route.requirementIndex].rectTransform:null;
        }
        private void StartNextCargo()
        {
            if(cargoQueue.Count==0){cargoPhase=CargoPhase.Idle;RefreshCargoState(cargoOwner);ShowDeferredEnding();return;}
            activeCargo=cargoQueue.Dequeue();
            if(!cargoOwner||activeCargo.session!=cargoOwner.PresentationSession){CancelCargoAndReconcile(cargoOwner);return;}
            if(displayedOrder!=activeCargo.orderIndex){DisplayOrder(activeCargo.beforeSnapshot);displayedOrder=activeCargo.orderIndex;}
            if(activeCargo.sourceSlot<0)EnterPhase(CargoPhase.Match,Profile.match);
            else EnterPhase(CargoPhase.Anticipation,Profile.anticipation);
        }
        private void EnterPhase(CargoPhase phase,float duration)
        {
            cargoPhase=phase;cargoAge=0;phaseDuration=Mathf.Max(.01f,duration);
            if (phase == CargoPhase.Impact)
            {
                bool stored = activeCargo.destination == CargoDestination.Storage;
                int filled = 0;
                if (stored && projectedStorage != null)
                    foreach (var slot in projectedStorage) if (slot != null) filled++;
                bool nearlyFull = stored && cargoOwner && filled == cargoOwner.ActiveStorageCapacity - 1;
                if (nearlyFull)
                    CosmicCargo.Audio.GameAudio.PlayStorageWarning();
                // A direct match has already sounded. Only an automatic delivery from
                // storage needs a separate acknowledgment, unless the order is completing.
                else if (activeCargo.sourceSlot >= 0 && !activeCargo.orderComplete)
                    CosmicCargo.Audio.GameAudio.PlayDelivery();
            }
            else if (phase == CargoPhase.Complete && cargoOwner && !cargoOwner.IsGameOver && !HasQueuedOrderCompletion())
                CosmicCargo.Audio.GameAudio.PlayOrderComplete();
            CargoFeedback?.Invoke(activeCargo,phase,presentationTime);
        }

        // One acknowledgment at the end of a chain of deliveries. A terminal
        // chain gives the result phrase that role, even while its visuals finish.
        private bool HasQueuedOrderCompletion()
        {
            foreach (var route in cargoQueue)
                if (route.orderComplete) return true;
            return false;
        }
        private void BeginFlight()
        {
            if(activeCargo.sourceSlot>=0){projectedStorage[activeCargo.sourceSlot]=null;RefreshStorage();RestoreOrderVisuals();}
            cargoEffect=Free(ui);
            if(cargoEffect!=null){
                cargoEffect.active=cargoEffect.cargo=true;cargoEffect.unscaled=false;cargoEffect.age=0;
                cargoEffect.ui.sprite=activeCargo.sprite;cargoEffect.ui.color=Color.white;
                cargoEffect.ui.rectTransform.localScale=Vector3.one;cargoEffect.ui.gameObject.SetActive(!settings.reducedMotion);PositionCargo(0);
            }
            var target=CargoTarget(activeCargo);
            float distance=target?Vector3.Distance(CargoSource(activeCargo),CanvasPoint(target)):0;
            float height=((RectTransform)canvas.transform).rect.height;
            float duration=Mathf.Lerp(Profile.flightMin,Profile.flightMax,Mathf.Clamp01(distance/Mathf.Max(1,height*.65f)));
            EnterPhase(CargoPhase.Flight,settings.reducedMotion?.04f:duration);
        }
        private Vector3 CargoSource(CargoRoute route)
        {
            if(route.sourceSlot>=0&&storageTargets!=null&&route.sourceSlot<storageTargets.Length)return StoragePoint(route.sourceSlot,route.sprite,out _);
            Vector2 local;var camera=Camera.main;if(!camera)return Vector3.zero;var screen=camera.WorldToScreenPoint(route.sourceWorld);
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)canvas.transform,screen,canvas.renderMode==RenderMode.ScreenSpaceOverlay?null:canvas.worldCamera,out local);return local;
        }
        private void PositionCargo(float t)
        {
            if(cargoEffect==null||!cargoEffect.ui||activeCargo==null)return;var target=CargoTarget(activeCargo);if(!target)return;
            Vector2 endSize=target.rect.size;
            Vector3 end=activeCargo.destination==CargoDestination.Storage?StoragePoint(activeCargo.destinationSlot,activeCargo.sprite,out endSize):CanvasPoint(target);
            var position=Vector3.Lerp(CargoSource(activeCargo),end,MotionRuntime.Ease(t,MotionEase.InOutSine));position.y+=Mathf.Sin(t*Mathf.PI)*settings.delivery.offset;
            cargoEffect.ui.rectTransform.localPosition=position;
            // Read the actual destination rectangle on every presentation tick; resizing
            // Storage or Order must not leave a proxy ending at an obsolete size.
            Vector2 startSize=new Vector2(125,140);
            if(activeCargo.sourceSlot>=0&&storageTargets[activeCargo.sourceSlot])StoragePoint(activeCargo.sourceSlot,activeCargo.sprite,out startSize);
            cargoEffect.ui.rectTransform.sizeDelta=Vector2.Lerp(startSize,endSize,MotionRuntime.Ease(t,MotionEase.InOutSine));
            cargoEffect.ui.rectTransform.localScale=Vector3.one;
        }
        private TMP_Text ActiveQuantity => activeCargo!=null&&orderQuantities!=null&&activeCargo.requirementIndex>=0&&activeCargo.requirementIndex<orderQuantities.Length?orderQuantities[activeCargo.requirementIndex]:null;
        private Image ActiveOrderIcon => activeCargo!=null&&orderIcons!=null&&activeCargo.requirementIndex>=0&&activeCargo.requirementIndex<orderIcons.Length?orderIcons[activeCargo.requirementIndex]:null;
        private void TickCargo(float delta)
        {
            if (extraStorageSlot && extraStorageSlot.gameObject.activeSelf) PositionExtraStorageSlot();
            if(activeCargo==null||delta<=0)return;
            if(!cargoOwner||cargoOwner.PresentationSession!=cargoSession){CancelCargoAndReconcile(cargoOwner);return;}
            if(cargoOwner.PresentationPaused)return;
            cargoAge+=delta;presentationTime+=delta;float t=PhaseProgress;
            float pulse=settings.reducedMotion?0:Mathf.Sin(t*Mathf.PI);
            switch(cargoPhase){
                case CargoPhase.Anticipation:
                    int slot=activeCargo.sourceSlot;
                    if(storageIcons!=null&&slot>=0&&slot<storageIcons.Length&&storageIcons[slot])storageIcons[slot].transform.localScale=storageScales[slot]*StoredFit(slot)*(1+(ShelfVisualStandard.SlotPulse-1f)*pulse);
                    if(t>=1)BeginFlight();break;
                case CargoPhase.Match:
                    if(t>=1)BeginFlight();break;
                case CargoPhase.Flight:
                    PositionCargo(t);
                    if(t>=1){
                        if(activeCargo.destination==CargoDestination.Storage){projectedStorage[activeCargo.destinationSlot]=new StoredCargo{token=activeCargo.token,type=activeCargo.type,sprite=activeCargo.sprite};RefreshStorage();}
                        EnterPhase(CargoPhase.Impact,Profile.impact);
                    }break;
                case CargoPhase.Impact:
                    var icon=ActiveOrderIcon;
                    if(icon){int i=activeCargo.requirementIndex;icon.transform.localScale=iconScales[i]*(1+Profile.iconPulse*pulse);icon.color=Color.Lerp(iconColors[i],settings.rewardColor,.4f*pulse);}
                    if(cargoEffect!=null){cargoEffect.ui.color=new Color(1,1,1,1-t);cargoEffect.ui.rectTransform.localScale=Vector3.one*(1-.3f*t);}
                    if(t>=1){
                        if(cargoEffect!=null)Release(cargoEffect);cargoEffect=null;RestoreOrderVisuals();
                        if(activeCargo.destination==CargoDestination.Storage)FinishReceipt();else BeginCount();
                    }break;
                case CargoPhase.Count:
                    var q=ActiveQuantity;
                    if(q){
                        int i=activeCargo.requirementIndex;float ease=MotionRuntime.Ease(t,MotionEase.OutCubic);
                        q.transform.localPosition=numberPositions[i]-Vector3.up*Profile.numberOffset*(1-ease);
                        q.transform.localScale=numberScales[i]*(1+.06f*pulse);
                        var c=numberColors[i];c.a*=Mathf.Clamp01((t-.15f)/.65f);q.color=c;
                        if(completionMarks[i]){var tint=completionColors[i];tint.a*=c.a;completionMarks[i].color=tint;}
                        var old=outgoingNumbers[i];if(old){old.transform.localPosition=outgoingPositions[i]+Vector3.up*Profile.numberOffset*ease;c=outgoingColors[i];c.a*=Mathf.Clamp01(1-t/.6f);old.color=c;}
                    }
                    // Partial confirmation overlaps the count's final .14 seconds.
                    if(ActiveOrderIcon){int i=activeCargo.requirementIndex;float partialT=Mathf.Clamp01((cargoAge-phaseDuration+Profile.partial)/Mathf.Max(.01f,Profile.partial));ActiveOrderIcon.transform.localScale=iconScales[i]*(1+(settings.reducedMotion?0:.035f*Mathf.Sin(partialT*Mathf.PI)));}
                    if(t>=1){RestoreOrderVisuals();if(activeCargo.orderComplete)EnterPhase(CargoPhase.Complete,Profile.complete);else FinishReceipt();}break;
                case CargoPhase.Complete:
                    for(int i=0;i<orderIcons.Length;i++)if(orderIcons[i]&&orderIcons[i].enabled){orderIcons[i].color=Color.Lerp(iconColors[i],settings.rewardColor,.65f*Mathf.Sin(t*Mathf.PI));orderIcons[i].transform.localScale=iconScales[i]*(1+.10f*pulse);}
                    if(t>=1){RestoreOrderVisuals();FinishReceipt();}break;
                case CargoPhase.Transition:
                    float alpha=t<.5f?1-2*t:2*t-1;
                    if(t>=.5f&&displayedOrder!=incomingOrderIndex){DisplayOrder(incomingOrder);displayedOrder=incomingOrderIndex;}
                    for(int i=0;i<orderIcons.Length;i++)if(orderIcons[i]){var c=iconColors[i];c.a*=alpha;orderIcons[i].color=c;if(i<quantityBadges.Length&&quantityBadges[i]){var tint=badgeColors[i];tint.a*=alpha;quantityBadges[i].color=tint;}orderIcons[i].transform.localPosition=iconPositions[i]+Vector3.up*(settings.reducedMotion?0:(t<.5f?16*t:-16*(1-t)));}
                    for(int i=0;i<orderQuantities.Length;i++)if(orderQuantities[i]){var c=numberColors[i];c.a*=alpha;orderQuantities[i].color=c;if(completionMarks[i]){var tint=completionColors[i];tint.a*=alpha;completionMarks[i].color=tint;}}
                    if(t>=1){RestoreOrderVisuals();EnterPhase(CargoPhase.Recognition,Profile.recognition);}break;
                case CargoPhase.Recognition:
                    if(t>=1)AdvancePresentation();break;
            }
        }
        private void BeginCount()
        {
            var q=ActiveQuantity;
            if(q){
                int i=activeCargo.requirementIndex;var old=outgoingNumbers[i];
                if (old)
                {
                    old.text = "x" + activeCargo.previousQuantity;
                    old.transform.localPosition = outgoingPositions[i];
                    old.transform.localScale = outgoingScales[i];
                    old.color = outgoingColors[i];
                    old.gameObject.SetActive(true);
                }
                SetQuantity(i,activeCargo.newQuantity);q.color=new Color(q.color.r,q.color.g,q.color.b,0);
                if(completionMarks[i]){var tint=completionColors[i];tint.a=0;completionMarks[i].color=tint;}
            }
            EnterPhase(CargoPhase.Count,Profile.count);
        }
        private void FinishReceipt()
        {
            PresentedCargoRoutes++;
            if (cargoOwner) cargoOwner.NotifyCargoAcknowledged(activeCargo);
            CargoFeedback?.Invoke(activeCargo,CargoPhase.Acknowledged,presentationTime);
            if(activeCargo.orderComplete&&activeCargo.orderIndex+1<cargoOwner.OrderCount){
                var next=cargoQueue.Count>0?cargoQueue.Peek():null;
                incomingOrder=next!=null?next.beforeSnapshot:cargoOwner.GetOrderSnapshot();
                incomingOrderIndex=activeCargo.orderIndex+1;
                EnterPhase(CargoPhase.Transition,Profile.transition);return;
            }
            AdvancePresentation();
        }
        private void AdvancePresentation()
        {
            activeCargo=null;StartNextCargo();
        }
        public void ShowCargoEnding(GameObject panel)
        {
            cargoEndingPanel=panel;if(!HasPendingCargo)ShowDeferredEnding();
        }
        private void ShowDeferredEnding() {var panel=cargoEndingPanel;cargoEndingPanel=null;if(panel&&cargoOwner&&cargoOwner.PresentationSession==cargoSession)panel.SetActive(true);}
        private void ClearCargoProjection()
        {
            bool pending=HasPendingCargo;cargoQueue.Clear();activeCargo=null;cargoPhase=CargoPhase.Idle;
            if(cargoEffect!=null)Release(cargoEffect);cargoEffect=null;RestoreOrderVisuals();
            // Ending UI is a presentation callback only. Cancellation must never show an old panel.
            cargoEndingPanel=null;
            if(pending&&cargoOwner)RefreshCargoState(cargoOwner);
        }
        public void CancelCargoAndReconcile(GameManager owner)
        {
            cargoOwner=owner;cargoEndingPanel=null;CancelEffects();RefreshCargoState(owner);
        }
    }
}
