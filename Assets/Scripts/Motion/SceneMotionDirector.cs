using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace CosmicCargo.Motion
{
    // Plays gameplay effects (match, cargo flights to Orders and Storage, reveals); it never changes game state.
    [DefaultExecutionOrder(-100)]
    public sealed partial class SceneMotionDirector : MonoBehaviour
    {
        public MotionSettings settings;
        public Canvas canvas;
        public Image rocketOrder,oxygenOrder;
        public int MatchEvents { get; private set; }
        public int DeliveryEvents { get; private set; }
        public int RevealEvents { get; private set; }
        public int DroppedVisuals { get; private set; }
        public int PeakEffects { get; private set; }
        public int ActiveEffects { get; private set; }
        private bool ending;
        private float quietUntil;
        private readonly Dictionary<SpawnPoint,Item> fronts=new Dictionary<SpawnPoint,Item>(45);
        private sealed class Effect
        {
            public SpriteRenderer world;public Image ui;
            public bool active,unscaled,cargo;public float age,duration;
            public Vector3 start,end,scale;public Color color;
        }
        private Effect[] world,ui;
        private void Awake() { Initialize(); }
        private void OnEnable() { if(Application.isPlaying)Initialize(); }
        public void Initialize()
        {
            MotionRuntime.Director=this;
            if(world!=null||!settings)return;
            world=new Effect[settings.worldEffectBudget];ui=new Effect[settings.uiEffectBudget];
            for(int i=0;i<world.Length;i++){
                var go=new GameObject("Motion_WorldSnapshot_"+i,typeof(SpriteRenderer));go.transform.SetParent(transform,false);var sr=go.GetComponent<SpriteRenderer>();go.SetActive(false);world[i]=new Effect{world=sr};
            }
            if(!canvas)canvas=GetComponentInParent<Canvas>();
            for(int i=0;i<ui.Length;i++){
                var go=new GameObject("Motion_UISnapshot_"+i,typeof(RectTransform),typeof(Image));go.transform.SetParent(canvas?canvas.transform:transform,false);var im=go.GetComponent<Image>();im.raycastTarget=false;im.preserveAspect=true;go.SetActive(false);ui[i]=new Effect{ui=im};
            }
        }
        private Effect Free(Effect[] pool)
        {
            if(pool==null)return null;
            for(int i=0;i<pool.Length;i++)if(!pool[i].active)return pool[i];
            DroppedVisuals++;return null;
        }
        public int LayerRevealEvents { get; private set; }
        public void RevealShelfLayer(Cell cell)
        {
            LayerRevealEvents++;
            foreach(var point in cell.GetSpawnPoints()){
                var item=point.TopItem;fronts[point]=item;
                if(!item)continue;var motion=item.GetComponent<ProductMotion>();
                if(motion){motion.Reveal();RevealEvents++;}
            }
        }
        private static SpriteRenderer MainSprite(Item item)
        {
            if(!item)return null;
            foreach(var sr in item.GetComponentsInChildren<SpriteRenderer>(true))if(sr.name!="ProductContactShadow")return sr;
            return null;
        }
        public void MatchConfirmed(Item[] items,Item survivor)
        {
            if(!survivor||!settings)return;MatchEvents++;quietUntil=Time.unscaledTime+.5f;
            var pm=survivor.GetComponent<ProductMotion>();if(pm)pm.Confirm();
            if(settings.reducedMotion||ending)return;
            var representative=MainSprite(survivor);
            for(int i=0;i<items.Length;i++){
                if(!items[i])continue;
                var sr=MainSprite(items[i]);var e=Free(world);if(!sr||e==null)continue;
                e.active=true;e.age=0;e.duration=Mathf.Min(.18f,settings.match.duration);e.start=sr.transform.position;e.end=representative?representative.transform.position:survivor.transform.position;e.scale=sr.transform.lossyScale;e.color=sr.color;
                e.world.sprite=sr.sprite;e.world.sharedMaterial=sr.sharedMaterial;e.world.sortingLayerID=sr.sortingLayerID;e.world.sortingOrder=sr.sortingOrder+2;e.world.transform.SetPositionAndRotation(e.start,sr.transform.rotation);e.world.transform.localScale=e.scale;e.world.color=e.color;e.world.gameObject.SetActive(true);
                // These two logical items have already been removed and are retired by MatchSystem this frame.
                sr.enabled=false;
            }
            var source=representative;
            if(source&&settings.sparkle)for(int i=0;i<4;i++){
                var e=Free(world);if(e==null)break;float angle=(i*90+30)*Mathf.Deg2Rad;var cam=Camera.main;
                e.active=true;e.unscaled=false;e.age=0;e.duration=settings.match.duration;e.start=survivor.transform.position;
                e.end=e.start+((cam?cam.transform.right:Vector3.right)*Mathf.Cos(angle)+(cam?cam.transform.up:Vector3.forward)*Mathf.Sin(angle))*settings.match.offset;
                e.scale=Vector3.one*(settings.worldSparkleScale*Mathf.Clamp(settings.match.intensity,0,2));e.color=settings.rewardColor;
                e.world.sprite=settings.sparkle;e.world.sharedMaterial=source.sharedMaterial;e.world.sortingLayerID=source.sortingLayerID;e.world.sortingOrder=source.sortingOrder+3;e.world.transform.SetPositionAndRotation(e.start,source.transform.rotation);e.world.transform.localScale=e.scale;e.world.color=e.color;e.world.gameObject.SetActive(true);
            }
        }
        public void Delivered(Item item)
        {
            if(!item||!settings)return;DeliveryEvents++;quietUntil=Time.unscaledTime+.4f;
            var target=item.Type==ItemType.Cake?rocketOrder:item.Type==ItemType.Cookie?oxygenOrder:null;
            if(!target)return;
            var pulse=target.GetComponent<UiMotion>();if(pulse)pulse.Pulse(settings.delivery.scale,settings.delivery.duration);
            if(settings.reducedMotion||ending||!canvas)return;
            var sr=MainSprite(item);var e=Free(ui);if(!sr||e==null)return;
            Vector3 screen=Camera.main.WorldToScreenPoint(sr.transform.position);Vector2 local;
            var cam=canvas.renderMode==RenderMode.ScreenSpaceOverlay?null:canvas.worldCamera;
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)canvas.transform,screen,cam,out local);
            e.active=true;e.unscaled=false;e.age=0;e.duration=settings.delivery.duration;e.start=local;e.end=canvas.transform.InverseTransformPoint(target.transform.position);e.scale=new Vector3(74,92,1);e.color=Color.white;e.ui.sprite=sr.sprite;e.ui.rectTransform.sizeDelta=e.scale;e.ui.color=Color.white;e.ui.gameObject.SetActive(true);
        }
        public void Burst(RectTransform target)
        {
            if(!settings||settings.reducedMotion||!target||!canvas)return;quietUntil=Time.unscaledTime+.45f;
            Vector3 origin=canvas.transform.InverseTransformPoint(target.position);
            for(int i=0;i<4;i++){
                var e=Free(ui);if(e==null)break;float angle=(i*90+35)*Mathf.Deg2Rad;
                e.active=true;e.unscaled=true;e.age=0;e.duration=settings.star.duration;e.start=origin;e.end=origin+new Vector3(Mathf.Cos(angle),Mathf.Sin(angle),0)*settings.star.offset;e.scale=new Vector3(settings.uiSparkleSize,settings.uiSparkleSize,1);e.color=settings.rewardColor;e.ui.sprite=settings.sparkle;e.ui.rectTransform.sizeDelta=e.scale;e.ui.color=e.color;e.ui.gameObject.SetActive(true);
            }
        }
        public void Ending(bool won,RectTransform panel)
        {
            ending=true;CancelEffects();quietUntil=float.PositiveInfinity;
            var products=FindObjectsByType<ProductMotion>(FindObjectsSortMode.None);foreach(var p in products)p.Cancel();
            if(won)Burst(panel);
        }
        public bool AmbientAllowed => !ending && !MotionRuntime.Reduced && ActiveEffects==0 && Time.unscaledTime>quietUntil;
        private void Update() { Tick(Time.deltaTime,Time.unscaledDeltaTime); }
        public void Tick(float scaledDelta,float unscaledDelta)
        {
            if(!settings)return;
            
            TickCargo(Mathf.Max(0,scaledDelta));
            int count=0;UpdatePool(world,false,scaledDelta,unscaledDelta,ref count);UpdatePool(ui,true,scaledDelta,unscaledDelta,ref count);ActiveEffects=count;PeakEffects=Mathf.Max(PeakEffects,count);
        }
        private void UpdatePool(Effect[] pool,bool overlay,float scaled,float unscaled,ref int count)
        {
            if(pool==null)return;
            for(int i=0;i<pool.Length;i++){
                var e=pool[i];if(!e.active)continue;e.age+=Mathf.Max(0,e.unscaled?unscaled:scaled);
                if(e.cargo){count++;continue;}
                float t=Mathf.Clamp01(e.age/Mathf.Max(.01f,e.duration));float eased=MotionRuntime.Ease(t,MotionEase.InOutSine);
                if(t>=1){Release(e);continue;}count++;
                Color color=e.color;color.a*=1-t*t;
                Vector3 position=Vector3.Lerp(e.start,e.end,eased);
                if(overlay){position.y+=Mathf.Sin(t*Mathf.PI)*(e.unscaled?settings.star.offset*.23f:settings.delivery.offset);e.ui.rectTransform.localPosition=position;e.ui.rectTransform.localScale=Vector3.one*Mathf.Lerp(1,.8f,t);e.ui.color=color;}
                else{e.world.transform.position=position;e.world.transform.localScale=e.scale*(1+.04f*Mathf.Sin(t*Mathf.PI));e.world.color=color;}
            }
        }
        private static void Release(Effect e)
        {
            e.active=false;e.cargo=false;e.age=0;if(e.world){e.world.gameObject.SetActive(false);e.world.sprite=null;}if(e.ui){e.ui.gameObject.SetActive(false);e.ui.sprite=null;e.ui.rectTransform.localScale=Vector3.one;}
        }
        public void CancelEffects()
        {
            var deferredEnding=cargoEndingPanel;
            ClearCargoProjection();
            if(world!=null)foreach(var e in world)Release(e);if(ui!=null)foreach(var e in ui)Release(e);ActiveEffects=0;
            if(deferredEnding&&cargoOwner&&cargoOwner.HasWon)deferredEnding.SetActive(true);
        }
        public void SetReducedMotion(bool reduced)
        {
            if(settings)settings.reducedMotion=reduced;
            if(reduced){
                // Accessibility changes remove spatial motion, never committed receipts.
                if(world!=null)foreach(var e in world)Release(e);
                if(ui!=null)foreach(var e in ui)if(!e.cargo)Release(e);
                if(cargoEffect!=null)cargoEffect.ui.gameObject.SetActive(false);
                foreach(var p in FindObjectsByType<ProductMotion>(FindObjectsSortMode.None))p.Cancel();
                foreach(var p in FindObjectsByType<UiMotion>(FindObjectsSortMode.None))p.Cancel();
            }
        }
        private void OnDisable() { cargoEndingPanel=null;CancelEffects();fronts.Clear();if(MotionRuntime.Director==this)MotionRuntime.Director=null; }
        private void OnDestroy() { if(ui!=null)foreach(var e in ui)if(e.ui){if(Application.isPlaying)Destroy(e.ui.gameObject);else DestroyImmediate(e.ui.gameObject);} }
    }
}
