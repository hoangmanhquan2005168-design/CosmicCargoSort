using UnityEngine;
using TMPro;

namespace CosmicCargo.Motion
{
    [DefaultExecutionOrder(250)]
    public sealed class HudMotion : MonoBehaviour
    {
        public GameManager gameManager;
        public UiMotion clock;
        public TMP_Text timerText;
        public TMP_Text[] quantities;
        public UiMotion[] quantityMotion;
        private bool initialized;
        private string[] texts;
        private int second=-1;
        private void OnEnable() { if(Application.isPlaying&&quantities!=null)Initialize(); }
        private void Start() { Initialize(); }
        public void Initialize()
        {
            texts=new string[quantities.Length];for(int i=0;i<texts.Length;i++)texts[i]=quantities[i]?quantities[i].text:null;
            second=-1;initialized=true;
        }
        private void LateUpdate() { Tick(Time.deltaTime,Time.unscaledDeltaTime); }
        public void Tick(float scaled,float unscaled)
        {
            if(!initialized)return;var s=MotionRuntime.Settings;if(!s)return;
            for(int i=0;i<texts.Length;i++)if(quantities[i]&&texts[i]!=quantities[i].text){texts[i]=quantities[i].text;if(quantityMotion[i])quantityMotion[i].Pulse(s.delivery.scale,s.delivery.duration);}
            if(!gameManager)return;
            float time=gameManager.GetCurrentTime();int now=Mathf.CeilToInt(time);
            if(now!=second){second=now;if(time>0&&time<=s.warningSeconds&&now%2==0&&clock)clock.Pulse(time<=s.criticalSeconds?s.timer.scale:s.timer.scale*.5f,s.timer.duration);}
            if(timerText){Color target=time<=s.warningSeconds?new Color32(175,79,76,255):new Color32(41,67,87,255);timerText.color=MotionRuntime.Reduced?target:Color.Lerp(timerText.color,target,1-Mathf.Exp(-Mathf.Max(0,unscaled)*12));}
        }
        private void OnDisable() { initialized=false; }
    }
}
