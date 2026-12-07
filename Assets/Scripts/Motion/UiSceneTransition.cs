using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace CosmicCargo.Motion
{
    // A single transient overlay, reused for all approved scene navigation routes.
    public sealed class UiSceneTransition : MonoBehaviour
    {
        private static UiSceneTransition instance;
        [SerializeField] private CanvasGroup fade;
        [SerializeField] private Image cover;
        private Coroutine operation;
        private UnityEngine.Events.UnityAction<Scene,LoadSceneMode> readyHandler;
        public static bool Busy => instance && instance.operation != null;
        public static float OverlayAlpha => instance && instance.fade ? instance.fade.alpha : 0;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { instance = null; }

        private void Awake()
        {
            if (!fade) return; // Direct entry to another scene still uses the shared fallback.
            if (instance && instance != this)
            {
                gameObject.SetActive(false);
                Destroy(gameObject);
                return;
            }
            instance = this;
            DontDestroyOnLoad(gameObject);
        }

        public static bool Navigate(string destination)
        {
            if (Busy || SceneManager.GetActiveScene().name == destination || !Application.CanStreamedLevelBeLoaded(destination)) return false;
            if (!instance)
            {
                var root = new GameObject("UI Scene Transition", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup), typeof(GraphicRaycaster), typeof(UiSceneTransition));
                instance = root.GetComponent<UiSceneTransition>();
                DontDestroyOnLoad(root);
                var canvas = root.GetComponent<Canvas>();canvas.renderMode = RenderMode.ScreenSpaceOverlay;canvas.sortingOrder = 32000;
                instance.fade = root.GetComponent<CanvasGroup>();instance.fade.alpha=0;
                var cover = new GameObject("Fade", typeof(RectTransform), typeof(Image));cover.transform.SetParent(root.transform,false);
                var rect = (RectTransform)cover.transform;rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;rect.offsetMin=rect.offsetMax=Vector2.zero;
                instance.cover=cover.GetComponent<Image>();instance.cover.color=new Color(.035f,.10f,.23f,1);
            }
            instance.operation=instance.StartCoroutine(instance.Load(destination));return true;
        }
        private IEnumerator Fade(float target,float seconds)
        {
            float start=fade.alpha,age=0;
            while(age<seconds){age+=Time.unscaledDeltaTime;fade.alpha=Mathf.Lerp(start,target,Mathf.SmoothStep(0,1,age/seconds));yield return null;}
            fade.alpha=target;
        }
        private IEnumerator Load(string destination)
        {
            cover.gameObject.SetActive(true);
            fade.blocksRaycasts=true;fade.interactable=true;
            // Render the accepted tap/selection BEFORE Unity begins scene integration.
            // LoadSceneAsync itself can do synchronous work before returning its handle.
            yield return null;
            var outgoing=SceneManager.GetActiveScene();
            bool menuSwitch=IsMenu(outgoing.name)&&IsMenu(destination);
            if(menuSwitch){
                // Input is already owned by the overlay. Retire the outgoing input
                // module before incoming OnEnable, rather than after sceneLoaded.
                foreach(var root in outgoing.GetRootGameObjects())
                    foreach(var input in root.GetComponentsInChildren<UnityEngine.EventSystems.EventSystem>())input.enabled=false;
            }
            // Single loading performs an asset/managed collection during every menu hop.
            // Load only the next menu, then retire the old scene; no scene cache is kept.
            UnityEngine.Events.UnityAction<Scene,LoadSceneMode> ready=null;
            if(menuSwitch){
                ready=(incoming,mode)=>{
                    if(incoming.name!=destination)return;
                    SceneManager.SetActiveScene(incoming);
                    foreach(var root in outgoing.GetRootGameObjects())root.SetActive(false);
                };
                SceneManager.sceneLoaded+=ready;
                readyHandler=ready;
            }
            var task=SceneManager.LoadSceneAsync(destination,menuSwitch?LoadSceneMode.Additive:LoadSceneMode.Single);
            // No artificial activation gate or pre-load fade wait.
            float age=0;
            while(task!=null&&!task.isDone){age+=Time.unscaledDeltaTime;fade.alpha=MotionRuntime.Reduced?0:Mathf.Lerp(0,.10f,Mathf.Clamp01(age/.07f));yield return null;}
            if(ready!=null)SceneManager.sceneLoaded-=ready;
            readyHandler=null;
            // Start/layout runs before the destination is revealed. Asset residency is
            // limited to the existing menu assets and released by the gameplay Single load.
            AsyncOperation retiring=null;
            if(menuSwitch&&outgoing.IsValid()&&outgoing.isLoaded)retiring=SceneManager.UnloadSceneAsync(outgoing);
            yield return Fade(0,MotionRuntime.Reduced?.02f:.09f);
            while(retiring!=null&&!retiring.isDone)yield return null;
            fade.blocksRaycasts=false;fade.interactable=false;cover.gameObject.SetActive(false);operation=null;
        }
        private static bool IsMenu(string scene) { return scene=="Home"||scene=="Shop"||scene=="Achievements"; }
        private void OnDisable(){if(readyHandler!=null)SceneManager.sceneLoaded-=readyHandler;readyHandler=null;if(operation!=null)StopCoroutine(operation);operation=null;if(fade){fade.alpha=0;fade.blocksRaycasts=false;fade.interactable=false;}if(cover)cover.gameObject.SetActive(false);}
        private void OnDestroy(){if(instance==this)instance=null;}
    }
}
