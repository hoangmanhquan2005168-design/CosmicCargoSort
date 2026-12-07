using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using System.Collections;

namespace CosmicCargo.Motion
{
    public sealed class UiMotion : MonoBehaviour,IPointerDownHandler,IPointerUpHandler,IPointerExitHandler,ICancelHandler
    {
        public bool entrance,popup,winning,buttonFeedback;
        public bool panelFeedback;
        public float entranceDelay;
        public float entranceOffset;
        private Vector3 neutralPosition;
        private Coroutine closing;
        private CanvasGroup group;
        private Vector3 neutralScale;
        private float age,duration,amplitude,delay,press;
        private bool initialized,appearing,down;
        private float neutralAlpha=1;
        public bool IsAnimating => appearing||age<duration||press!=0;
        public float Age => age;
        private void Awake() { Initialize(); }
        public void Initialize()
        {
            if(initialized)return;neutralScale=transform.localScale;neutralPosition=transform.localPosition;group=GetComponent<CanvasGroup>();neutralAlpha=group?group.alpha:1;initialized=true;
        }
        private void Start() { if(entrance)PlayEntrance(); }
        private void OnEnable()
        {
            if(!Application.isPlaying)return;Initialize();
            if(popup||panelFeedback) PlayEntrance();
            if(popup&&MotionRuntime.Director)MotionRuntime.Director.Ending(winning,transform as RectTransform);
        }
        public void PlayEntrance() => PlayEntrance(null, null);

        internal void PlayEntrance(float? seconds, float? scale)
        {
            Initialize();if(closing!=null){StopCoroutine(closing);closing=null;}if(group){group.interactable=true;group.blocksRaycasts=true;}var s=MotionRuntime.Settings;if(!s)return;
            appearing=true;age=0;delay=entranceDelay;var cue=popup||panelFeedback?s.popup:s.entrance;duration=seconds??cue.duration;amplitude=scale??cue.scale;Tick(0);
        }
        public void Pulse(float scale,float seconds)
        {
            Initialize();if(appearing)return;age=0;delay=0;duration=Mathf.Max(.01f,seconds);amplitude=scale;
            if(MotionRuntime.Reduced)Cancel();
        }
        private bool CanPress()
        {
            var b=GetComponent<Button>();return buttonFeedback&&b&&b.IsActive()&&b.IsInteractable();
        }
        public void OnPointerDown(PointerEventData e) { if(e!=null&&e.button!=PointerEventData.InputButton.Left)return;if(CanPress()){appearing=false;age=duration;down=true;} }
        public void OnPointerUp(PointerEventData e) { down=false; }
        public void OnPointerExit(PointerEventData e) { down=false; }
        public void OnCancel(BaseEventData e) { Cancel(); }
        private void Update() { Tick(Time.unscaledDeltaTime); }
        public void Tick(float unscaledDelta)
        {
            if(!initialized||closing!=null)return;var s=MotionRuntime.Settings;if(!s||MotionRuntime.Reduced){Cancel();return;}
            if(!appearing&&age>=duration&&press==0&&!down)return;
            if(buttonFeedback&&!CanPress())down=false;
            float dt=Mathf.Max(0,unscaledDelta);age+=dt;
            press=Mathf.MoveTowards(press,down?1:0,dt/Mathf.Max(.01f,s.button.duration));
            float t=Mathf.Clamp01((age-delay)/Mathf.Max(.01f,duration));
            float scale=appearing?1-amplitude*(1-MotionRuntime.Ease(t,MotionEase.OutCubic)):1+Mathf.Sin(t*Mathf.PI)*amplitude;
            if(appearing&&(popup||panelFeedback))scale=MotionRuntime.PopupScale(t);
            transform.localScale=neutralScale*(scale*(1-press*s.button.scale));
            if(entranceOffset!=0&&appearing)transform.localPosition=neutralPosition-Vector3.up*entranceOffset*(1-MotionRuntime.Ease(t,MotionEase.OutCubic));
            if(group&&appearing)group.alpha=Mathf.Lerp(.35f*neutralAlpha,neutralAlpha,MotionRuntime.Ease(t,MotionEase.OutCubic));
            if(t>=1){appearing=false;if(group)group.alpha=neutralAlpha;if(press==0)transform.localScale=neutralScale;if(entranceOffset!=0)transform.localPosition=neutralPosition;}
        }
        public void Hide()
        {
            Initialize();if(closing!=null)StopCoroutine(closing);appearing=false;down=false;
            if(MotionRuntime.Reduced){gameObject.SetActive(false);return;}closing=StartCoroutine(CloseAnimation());
        }
        private IEnumerator CloseAnimation()
        {
            float elapsed=0;float alpha=group?group.alpha:1;Vector3 scale=transform.localScale;
            if(group)group.interactable=false;
            while(elapsed<.14f&&!MotionRuntime.Reduced){elapsed+=Time.unscaledDeltaTime;float t=MotionRuntime.Ease(elapsed/.14f,MotionEase.InOutSine);if(group)group.alpha=Mathf.Lerp(alpha,0,t);transform.localScale=Vector3.Lerp(scale,neutralScale*.97f,t);yield return null;}
            closing=null;gameObject.SetActive(false);
        }
        public void Cancel()
        {
            if(closing!=null){StopCoroutine(closing);closing=null;}appearing=down=false;press=0;age=duration=0;if(initialized){transform.localScale=neutralScale;if(entranceOffset!=0)transform.localPosition=neutralPosition;}if(group){group.alpha=neutralAlpha;group.interactable=true;}
        }
        private void OnDisable() { Cancel(); }
    }
}
