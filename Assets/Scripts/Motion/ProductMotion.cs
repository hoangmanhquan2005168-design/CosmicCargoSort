using UnityEngine;

namespace CosmicCargo.Motion
{
    public sealed class ProductMotion : MonoBehaviour
    {
        private Transform visual;
        private SpriteRenderer sprite;
        private Vector3 neutralPosition,neutralScale,flight;
        private Quaternion neutralRotation;
        private Color neutralColor;
        private Item item;
        private SpriteRenderer shadow;
        private Color shadowColor;
        private Color shadowTargetColor,shadowStartColor;
        private Vector3 standingBase;
        private ModularCargoCabinet cabinet;
        private BoxCollider frontHitbox;
        private Vector3 originalHitboxCenter;
        private Vector3 originalHitboxSize;
        public Vector3 StandingBaseWorld => visual?visual.TransformPoint(standingBase):transform.position;
        public Vector3 FloorSupportWorld {get;private set;}
        private Vector3 depthPosition,depthScale,depthStartPosition,depthStartScale;
        private Color depthColor,depthStartColor;
        private int depth=-1,neutralOrder;
        private float depthAge,promotionDuration;
        private MotionEase promotionEase;
        private bool depthTransition;
        private float age,duration,amplitude,selection;
        private bool held,initialized,resting=true;
        private bool returning;
        private float boosterAnticipation;
        private Vector3 returnPosition,returnScale;
        private Quaternion returnRotation;
        private Color returnColor;
        private const float ReturnDuration=.18f;
        public bool IsAnimating => held || !resting || depthTransition;
        public int PresentationDepth => depth;
        public bool IsDepthTransitioning => depthTransition;
        public Vector3 NeutralScale => neutralScale;
        public Transform Visual => visual;
        private void Awake() { Initialize(); }
        public void Initialize()
        {
            if(initialized)return;
            foreach(var sr in GetComponentsInChildren<SpriteRenderer>(true))
                if(sr.name=="ProductContactShadow")shadow=sr;else if(!sprite)sprite=sr;
            if(!sprite)return;
            visual=sprite.transform;neutralPosition=visual.localPosition;neutralScale=visual.localScale;
            neutralRotation=visual.localRotation;neutralColor=sprite.color;neutralOrder=sprite.sortingOrder;
            item=GetComponent<Item>();if(item){neutralScale=Vector3.one*ShelfVisualStandard.FrontScale(item.Type);standingBase=ShelfVisualStandard.StandingBase(sprite.sprite,item.Type);}
            cabinet=FindFirstObjectByType<ModularCargoCabinet>();frontHitbox=GetComponent<BoxCollider>();
            if(frontHitbox){originalHitboxCenter=frontHitbox.center;originalHitboxSize=frontHitbox.size;}
            if(shadow)shadowColor=shadow.color;shadowTargetColor=shadowColor;
            depthPosition=neutralPosition;depthScale=neutralScale;depthColor=neutralColor;initialized=true;
        }
        // Presentation only. Cell owns all progression, matching and reveal-lock decisions.
        public void SetShelfDepth(int delta,Vector3? previousVisualWorld=null)
        {
            Initialize();if(!initialized)return;
            var style = ShelfDepthPresentation.Current;
            bool changed = depth != delta;
            bool wasRendered = style.Renders(depth);
            bool transition = style.Renders(delta) && depth >= 0 && delta < depth &&
                item && item.currentCell && item.currentCell.IsRevealing;
            depth=delta;
            bool preview = delta == 1;
            float scale = style.frontScale * (preview ? style.previewScale : 1f);
            float brightness = preview ? style.previewBrightness : 1f;
            depthScale=neutralScale*scale;
            depthColor=new Color(neutralColor.r*brightness,neutralColor.g*brightness,neutralColor.b*brightness,
                neutralColor.a * (preview ? style.previewOpacity : 1f));
            depthPosition=neutralPosition;
            if(cabinet&&item&&item.currentCell&&item.currentSpawn&&style.Renders(delta)){
                if (sprite.sprite && cabinet.artView && cabinet.artView.TryGetShelfSurface(out _, out _))
                    depthScale = ShelfVisualStandard.NormalShelfDisplayScale(sprite.sprite, item.Type,
                        cabinet.artView.NormalShelfSizingDepth, cabinet.artView.NormalShelfSizingFraction) * scale;
                else if (sprite.sprite && cabinet.artView && cabinet.artView.TryGetSteppedFloorWalls(item.currentCell, out _))
                    depthScale = ShelfVisualStandard.NormalShelfDisplayScale(sprite.sprite, item.Type,
                        ShelfVisualStandard.NormalShelfSurfaceDepth, ShelfVisualStandard.DefaultGroundFraction) * scale;
                FloorSupportWorld=ShelfVisualStandard.SupportWorld(cabinet,item.currentCell,item.currentSpawn,0);
                if (preview && sprite.sprite)
                {
                    var footprint = ShelfVisualStandard.ProductFootprint(sprite.sprite, item.Type);
                    Vector3 SideVector(float x) =>
                        transform.TransformVector(neutralRotation * new Vector3(x * depthScale.x, 0f, 0f));
                    FloorSupportWorld = ShelfVisualStandard.PreviewSupport(cabinet, item.currentCell, FloorSupportWorld,
                        SideVector(footprint.xMin), SideVector(footprint.xMax),
                        style.previewOffsetX, style.previewOffsetY);
                }
                // Scale around the authored standing base, never around a floating sprite center.
                depthPosition=transform.InverseTransformPoint(FloorSupportWorld)-neutralRotation*Vector3.Scale(standingBase,depthScale);
                if (delta == 0 && frontHitbox)
                {
                    // Keep the active collider under the painted front item.
                    // The logical SpawnPoint remains untouched, while the
                    // rendered item may sit on the deeper/new shelf floor.
                    var hitboxSupport = FloorSupportWorld;
                    var hitboxBase = sprite.sprite ? ShelfVisualStandard.StandingBase(sprite.sprite, item.Type, trimCosmicPadding: false) : standingBase;
                    frontHitbox.center = originalHitboxCenter + transform.InverseTransformPoint(hitboxSupport)
                        - neutralRotation * Vector3.Scale(hitboxBase, neutralScale) - neutralPosition;
                }
            }
            shadowTargetColor=shadowColor;shadowTargetColor.a*=ShelfVisualStandard.ShadowAlpha(delta);
            // Cùng độ sâu nhưng điểm đỡ có thể đã đổi (tủ dựng lại → lệch sàn từng ô đổi): món đồ đang đứng yên phải đứng lên điểm đỡ mới,
            // nếu không sẽ giữ vị trí cũ và trông chìm/nổi so với mặt ván. Đang có animation thì vòng Tick tự dùng depthPosition mới.
            if(!changed){if(resting&&!depthTransition&&!held&&visual)Restore();return;}
            sprite.sortingOrder=ShelfOrder;
            if(transition&&!MotionRuntime.Reduced){
                returning=false;
                depthStartPosition = wasRendered
                    ? (previousVisualWorld.HasValue ? transform.InverseTransformPoint(previousVisualWorld.Value) : visual.localPosition)
                    : depthPosition;
                depthStartScale = wasRendered ? visual.localScale : depthScale;
                depthStartColor = wasRendered ? sprite.color : new Color(depthColor.r, depthColor.g, depthColor.b, 0f);
                promotionDuration = style.PromotionSeconds;
                promotionEase = style.promotionEase;
                depthAge=0;depthTransition=true;resting=false;
                visual.localPosition=depthStartPosition;
                visual.localScale=depthStartScale;
                visual.localRotation=neutralRotation;
                sprite.color=depthStartColor;
                shadowStartColor=shadow?shadow.color:shadowTargetColor;if(!wasRendered)shadowStartColor.a=0;
                UpdateContactShadow(shadowStartColor);
            }else Restore();
        }
        public void Pickup()
        {
            Initialize();if(!initialized)return;
            Cancel();held=true;resting=false;sprite.sortingOrder=12;
        }
        public void ReturnFromDrag(Vector3 releasePosition)
        {
            if(!initialized||MotionRuntime.Reduced){Cancel();return;}
            held=false;selection=0;resting=false;returning=true;age=0;duration=ReturnDuration;
            visual.position=releasePosition;
            returnPosition=visual.localPosition;
            returnScale=visual.localScale;
            returnRotation=visual.localRotation;
            returnColor=sprite.color;
            sprite.sortingOrder=12;
            UpdateContactShadow(shadowTargetColor);
        }
        public void Place(Vector3 previousRootPosition)
        {
            Initialize();if(!initialized||!MotionRuntime.Settings)return;
            held=false;returning=false;selection=0;resting=false;age=0;duration=MotionRuntime.Settings.placement.duration;
            flight=transform.InverseTransformVector(previousRootPosition-transform.position);
            amplitude=MotionRuntime.Settings.placement.scale;
            sprite.sortingOrder=12;
            if(MotionRuntime.Reduced){Cancel();return;}
            Tick(0);
        }
        internal void PlayBoosterTravel(Vector3 previousVisualWorld, float seconds, bool shuffle)
        {
            if (!initialized || MotionRuntime.Reduced) return;
            Vector3 offset = transform.InverseTransformPoint(previousVisualWorld) - depthPosition;
            if (offset.sqrMagnitude < .000001f) return;
            flight = offset;
            duration = Mathf.Max(.01f, seconds);
            age = 0;
            resting = false;
            amplitude = .045f;
            boosterAnticipation = shuffle ? .12f : 0f;
            Tick(0);
        }
        public void Reveal()
        {
            Initialize();if(!initialized||held||!MotionRuntime.Settings)return;
            // Cell.ApplyLayer already prepared a continuous rear-to-front transition.
            if(depthTransition)return;
            returning=false;resting=false;age=0;duration=MotionRuntime.Settings.reveal.duration;amplitude=-MotionRuntime.Settings.reveal.scale;
            var camera=Camera.main;flight=camera?transform.InverseTransformVector(-camera.transform.up*MotionRuntime.Settings.reveal.offset):Vector3.zero;
            if(MotionRuntime.Reduced)Cancel();else Tick(0);
        }
        public void Confirm()
        {
            Initialize();if(!initialized||!MotionRuntime.Settings)return;
            held=false;returning=false;selection=0;resting=false;age=0;duration=MotionRuntime.Settings.match.duration;amplitude=MotionRuntime.Settings.match.scale;flight=Vector3.zero;
        }
        private void Update() { Tick(Time.deltaTime); }
        public void Tick(float scaledDelta)
        {
            if(!initialized||!visual)return;
            if(resting&&!depthTransition)return;
            var cfg=MotionRuntime.Settings;
            if(!cfg||MotionRuntime.Reduced){Cancel();return;}
            float dt=Mathf.Max(0,scaledDelta);age=Mathf.Min(duration,age+dt);
            if(returning){
                float p=MotionRuntime.Ease(age/ReturnDuration,MotionEase.OutCubic);
                visual.localPosition=Vector3.LerpUnclamped(returnPosition,depthPosition,p);
                visual.localScale=Vector3.LerpUnclamped(returnScale,depthScale,p);
                visual.localRotation=Quaternion.SlerpUnclamped(returnRotation,neutralRotation,p);
                sprite.color=Color.LerpUnclamped(returnColor,depthColor,p);
                UpdateContactShadow(shadowTargetColor);
                if(age>=ReturnDuration)Restore();
                return;
            }
            if(depthTransition){
                // Pause freezes presentation along with the existing Cell safety lock.
                depthAge=Mathf.Min(promotionDuration,depthAge+dt);float p=MotionRuntime.Ease(depthAge/promotionDuration,promotionEase);
                visual.localPosition=Vector3.LerpUnclamped(depthStartPosition,depthPosition,p);
                visual.localScale=Vector3.LerpUnclamped(depthStartScale,depthScale,p);
                sprite.color=Color.LerpUnclamped(depthStartColor,depthColor,p);
                UpdateContactShadow(Color.LerpUnclamped(shadowStartColor,shadowTargetColor,p));
                if(depthAge>=promotionDuration){depthTransition=false;Restore();}return;
            }
            selection=Mathf.MoveTowards(selection,held?1:0,dt/Mathf.Max(.01f,cfg.pickup.duration));
            float t=duration>0?Mathf.Clamp01(age/duration):1;
            float travel = boosterAnticipation > 0 ? Mathf.Clamp01((t - boosterAnticipation) / (1 - boosterAnticipation)) : t;
            float pulse=Mathf.Sin(t*Mathf.PI)*amplitude;
            Vector3 up=Camera.main?transform.InverseTransformVector(Camera.main.transform.up):Vector3.forward;
            visual.localPosition=depthPosition+flight*(1-MotionRuntime.Ease(travel,cfg.placement.easing))+up*(selection*cfg.pickup.offset+Mathf.Sin(travel*Mathf.PI)*cfg.placement.offset);
            visual.localScale=depthScale*(1+selection*cfg.pickup.scale+pulse);
            visual.localRotation=neutralRotation*Quaternion.Euler(0,0,selection*cfg.pickup.rotation);
            sprite.color=Color.Lerp(depthColor,Color.white,selection*.1f*cfg.pickup.intensity);
            UpdateContactShadow(shadowTargetColor);
            if(!held&&t>=1&&selection==0)Restore();
        }
        private void Restore()
        {
            boosterAnticipation = 0f;
            resting=true;returning=false;depthTransition=false;if(!visual)return;visual.localPosition=depthPosition;visual.localScale=depthScale;visual.localRotation=neutralRotation;if(sprite)sprite.color=depthColor;
            RefreshInputCollider();
            UpdateContactShadow(shadowTargetColor);
            if(sprite)sprite.sortingOrder=ShelfOrder;
            if(item)item.RefreshDepthInteraction();
        }
        private void RefreshInputCollider()
        {
            if(!frontHitbox||!sprite||!sprite.sprite||!visual||depth!=0)return;
            var style=ShelfDepthPresentation.Current;
            var world=sprite.bounds;
            var min=new Vector3(float.PositiveInfinity,float.PositiveInfinity,float.PositiveInfinity);
            var max=new Vector3(float.NegativeInfinity,float.NegativeInfinity,float.NegativeInfinity);
            for(int x=0;x<2;x++)for(int y=0;y<2;y++)for(int z=0;z<2;z++)
            {
                var corner=transform.InverseTransformPoint(world.min+new Vector3(x==0?0:world.size.x,y==0?0:world.size.y,z==0?0:world.size.z));
                min=Vector3.Min(min,corner);max=Vector3.Max(max,corner);
            }
            float width=Mathf.Max(originalHitboxSize.x,max.x-min.x+style.InputPadding*2f);
            float height=Mathf.Max(originalHitboxSize.z,max.z-min.z+style.InputPadding*2f);
            width=Mathf.Min(width,ShelfVisualStandard.DisplayPointSpacing*style.InputWidthLimit);
            height=Mathf.Min(height,ShelfVisualStandard.RowPitch*style.InputHeightLimit);
            // Clamp the expanded volume to this lane's ownership region. The
            // sprite may have a different pivot/transparent padding, but its
            // collider must never overlap the neighboring lane's collider.
            float laneCenter=transform.InverseTransformPoint(FloorSupportWorld).x;
            float laneHalf=ShelfVisualStandard.DisplayPointSpacing*.5f-ShelfVisualStandard.InputLaneMargin;
            float laneMin=laneCenter-laneHalf, laneMax=laneCenter+laneHalf;
            width=Mathf.Min(width,laneMax-laneMin);
            float centerX=Mathf.Clamp((min.x+max.x)*.5f,laneMin+width*.5f,laneMax-width*.5f);
            frontHitbox.center=new Vector3(centerX,originalHitboxCenter.y,(min.z+max.z)*.5f);
            frontHitbox.size=new Vector3(width,Mathf.Max(originalHitboxSize.y,style.InputDepth),height);
        }
        private void UpdateContactShadow(Color color)
        {
            if(!shadow||!shadow.sprite||!cabinet||!item)return;
            var support=cabinet.transform.InverseTransformPoint(StandingBaseWorld);support.y=cabinet.planeHeight+ShelfVisualStandard.ShadowLift;
            shadow.transform.position=cabinet.transform.TransformPoint(support);
            float ratio=neutralScale.x!=0?visual.localScale.x/neutralScale.x:1;
            var bounds=shadow.sprite.bounds.size;
            shadow.transform.localScale=new Vector3(ShelfVisualStandard.FootprintWidth(item.Type)*ratio/bounds.x,ShelfVisualStandard.ShadowDepth*ratio/bounds.y,1);
            shadow.sortingOrder=ShelfOrder-1;shadow.color=color;
        }
        private int ShelfOrder => neutralOrder - (depth > 0 ? 4 : 0);
        public void Cancel() { held=false;selection=0;age=duration=0;flight=Vector3.zero;Restore(); }
        private void OnDisable() { Cancel(); }
    }
}
