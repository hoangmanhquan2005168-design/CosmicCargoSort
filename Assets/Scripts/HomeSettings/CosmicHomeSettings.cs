using System;
using System.Collections;
using System.Collections.Generic;
using CosmicCargo.Motion;
using CosmicCargo.Popups;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CosmicCargo.Home
{
    public sealed class CosmicHomeSettings : MonoBehaviour
    {
        [Serializable] public sealed class LocalizedLabel { public string key; public TMP_Text label; }
        [Serializable] private sealed class Entry { public string key; public string en; public string vi; }
        [Serializable] private sealed class Catalog { public Entry[] entries; }
        public TextAsset translations;
        public GameObject modal, preferencesGroup, generalGroup, submenu, languageChoices;
        public RectTransform card, safeRegion;
        [SerializeField, Tooltip("Invisible left/right margins of the settings frame in card units.")]
        private Vector2 headerFrameInsets;
        [Header("Home UI proportions (1080 x 1920 design units)")]
        public float moreHeight = 930;
        public float submenuHeight = 1160;
        public float instructionsHeight = 1550;
        public CanvasGroup modalFade;
        public Toggle soundToggle, musicToggle, vibrationToggle;
        public Image[] switchTracks;
        public Sprite switchOnSprite, switchOffSprite;
        public Sprite languageSelectedSprite, languageUnselectedSprite;
        public GameObject moreButton, moreBackButton;
        [SerializeField] private Button modalClose;
        public RectTransform[] switchThumbs;
        public TMP_Text[] switchStates;
        public TMP_Text currentLanguage, submenuTitle, submenuBody, versionLabel;
        public LocalizedLabel[] labels;
        [Tooltip("Leave blank until the publisher supplies a real destination.")]
        public string privacyUrl, termsUrl, contactEmail;
        private readonly Dictionary<string, Entry> catalog = new Dictionary<string, Entry>();
        private CosmicPreferences prefs;
        private Coroutine transition;
        private bool closing;
        private string currentPage;
        private bool showingMore;
        private bool initialized;
        private Vector2 authoredCardSize;
        private GameObject previousSelection;
        private readonly float[] thumbPositions = new float[3];

        private void Awake()
        {
            prefs = CosmicPreferences.Instance;
            if (translations != null)
            {
                var data = JsonUtility.FromJson<Catalog>(translations.text);
                if (data != null && data.entries != null)
                    foreach (var item in data.entries) catalog[item.key] = item;
            }
            prefs.Changed += Refresh;
            authoredCardSize = card.sizeDelta;
            foreach (var cancel in modal.GetComponentsInChildren<PopupBackHandler>(true)) cancel.Dismiss = Close;
            initialized = true;
            modal.SetActive(false);
            Refresh();
        }

        private void OnDestroy() { if (prefs != null) prefs.Changed -= Refresh; }
        public string Translate(string key)
        {
            return catalog.TryGetValue(key, out var entry) ? (prefs.Language == "vi" ? entry.vi : entry.en) : key;
        }

        private void Refresh()
        {
            if (!initialized) return;
            foreach (var item in labels) if (item.label != null) item.label.text = Translate(item.key);
            soundToggle.SetIsOnWithoutNotify(prefs.Sound);
            musicToggle.SetIsOnWithoutNotify(prefs.Music);
            vibrationToggle.SetIsOnWithoutNotify(prefs.Vibration);
            currentLanguage.text = prefs.Language == "vi" ? "Tiếng Việt" : "English";
            versionLabel.text = "Cosmic Cargo Sort  ·  " + Application.version;
            bool[] stateValues = { prefs.Sound, prefs.Music, prefs.Vibration };
            for (int i = 0; i < stateValues.Length; i++)
            {
                switchStates[i].text = Translate(stateValues[i] ? "on" : "off");
                switchStates[i].rectTransform.anchoredPosition = new Vector2(stateValues[i] ? -37 : 37, 0);
            }
            if (!string.IsNullOrEmpty(currentPage)) SetPageContent();
            else { submenuTitle.text = string.Empty; submenuBody.text = string.Empty; }
            if (!modal.activeSelf) UpdateSwitches(true);
        }

        public void Open()
        {
            if (modal.activeSelf && !closing) return;
            if (!modal.activeSelf && EventSystem.current) previousSelection = EventSystem.current.currentSelectedGameObject;
            closing=false;
            currentPage = null;
            showingMore = false;
            ShowMainSections();
            modal.SetActive(true); modal.transform.SetAsLastSibling();
            CosmicCargo.Audio.GameAudio.PlayPopupOpen();
            modalFade.blocksRaycasts = true; modalFade.interactable = true;
            KeepModalFocus();
            Refresh(); UpdateSwitches(true); FitCard();
            if (transition != null) StopCoroutine(transition);
            transition = StartCoroutine(ShowAnimation());
        }

        private IEnumerator ShowAnimation()
        {
            float t = 0;
            if (!CosmicCargo.Motion.PopupAnimator.Play(modal, true, out _)) // có PopupAnimator: animator vẽ, controller đặt ngay trạng thái nghỉ
            while (t < .28f && !CosmicCargo.Motion.MotionRuntime.Reduced)
            {
                t += Time.unscaledDeltaTime;
                float k = MotionRuntime.Ease(t / .28f, MotionEase.OutCubic);
                modalFade.alpha = k; card.localScale = Vector3.one * CosmicCargo.Motion.MotionRuntime.PopupScale(t / .28f);
                yield return null;
            }
            modalFade.alpha = 1; card.localScale = Vector3.one; transition = null;
        }

        public void Close()
        {
            if (!modal.activeSelf || closing) return;
            if (transition != null) { StopCoroutine(transition); transition = null; }
            closing=true;modalFade.interactable=false;
            transition=StartCoroutine(HideAnimation());
        }
        private IEnumerator HideAnimation()
        {
            float elapsed=0,start=modalFade.alpha;Vector3 scale=card.localScale;
            if (CosmicCargo.Motion.PopupAnimator.Play(modal, false, out var animatedHide)) yield return animatedHide; else
            while(elapsed<.14f&&!CosmicCargo.Motion.MotionRuntime.Reduced){elapsed+=Time.unscaledDeltaTime;float t=Mathf.Clamp01(elapsed/.14f);modalFade.alpha=Mathf.Lerp(start,0,t);card.localScale=Vector3.Lerp(scale,Vector3.one*.97f,t);yield return null;}
            modal.SetActive(false);modalFade.alpha=0;modalFade.blocksRaycasts=false;card.localScale=Vector3.one;closing=false;transition=null;
            if (EventSystem.current && previousSelection && previousSelection.activeInHierarchy)
                EventSystem.current.SetSelectedGameObject(previousSelection);
            previousSelection = null;
        }
        private void OnDisable(){if(transition!=null){StopCoroutine(transition);transition=null;}closing=false;previousSelection=null;if(modal){modal.SetActive(false);modalFade.alpha=0;modalFade.blocksRaycasts=false;card.localScale=Vector3.one;}}

        private void Update()
        {
            if (!initialized || !modal.activeSelf) return;
            FitCard(); UpdateSwitches(false);
            if (!closing) KeepModalFocus();
        }

        private void KeepModalFocus()
        {
            var events = EventSystem.current;
            if (!modalClose || !events) return;
            var selection = events.currentSelectedGameObject;
            if (!selection || !selection.activeInHierarchy || !selection.transform.IsChildOf(modal.transform))
                events.SetSelectedGameObject(modalClose.gameObject);
        }

        private void FitCard()
        {
            float desiredHeight = string.IsNullOrEmpty(currentPage)
                ? (showingMore ? moreHeight : authoredCardSize.y)
                : (currentPage == "how" ? instructionsHeight : submenuHeight);
            card.sizeDelta = new Vector2(authoredCardSize.x, Mathf.Max(1f, Mathf.Min(desiredHeight, safeRegion.rect.height - 80)));
        }

        private void UpdateSwitches(bool instant)
        {
            for (int i = 0; i < 3; i++)
            {
                bool value=i==0?prefs.Sound:i==1?prefs.Music:prefs.Vibration;
                float target = value ? 1 : 0;
                thumbPositions[i] = instant||CosmicCargo.Motion.MotionRuntime.Reduced ? target : Mathf.MoveTowards(thumbPositions[i], target, Time.unscaledDeltaTime * 8);
                switchTracks[i].sprite = value ? switchOnSprite : switchOffSprite;
                switchTracks[i].color = Color.white;
                switchThumbs[i].anchoredPosition = new Vector2(Mathf.Lerp(-54, 54, thumbPositions[i]), 0);
                switchStates[i].text = Translate(value ? "on" : "off");
                switchStates[i].rectTransform.anchoredPosition = new Vector2(value ? -37 : 37, 0);
            }
        }

        public void SoundChanged(bool value) { prefs.SetSound(value); if (value) ToggleSound(); }
        public void MusicChanged(bool value) { prefs.SetMusic(value); ToggleSound(); }
        public void VibrationChanged(bool value) { prefs.SetVibration(value); ToggleSound(); }
        public void ShowLanguage() { ShowPage("language"); }
        public void English() { prefs.SetLanguage("en"); }
        public void Vietnamese() { prefs.SetLanguage("vi"); }
        public void ShowHowToPlay() { ShowPage("how"); }
        public void ShowAbout() { ShowPage("about"); }
        public void ShowMore()
        {
            showingMore = true; currentPage = null;
            ShowMainSections(); FitCard();
        }
        private void ShowMainSections()
        {
            preferencesGroup.SetActive(!showingMore);
            generalGroup.SetActive(showingMore);
            submenu.SetActive(false);
            if (moreButton != null) moreButton.SetActive(!showingMore);
            if (moreBackButton != null) moreBackButton.SetActive(showingMore);
            versionLabel.gameObject.SetActive(false);
        }
        private void ShowPage(string key)
        {
            currentPage = key; preferencesGroup.SetActive(false); generalGroup.SetActive(false);
            if (moreButton != null) moreButton.SetActive(false);
            if (moreBackButton != null) moreBackButton.SetActive(false);
            submenu.SetActive(true); languageChoices.SetActive(key == "language"); SetPageContent();
            FitCard();
        }
        private void SetPageContent()
        {
            var bodyLayout = submenuBody.GetComponent<UnityEngine.UI.LayoutElement>();
            if (bodyLayout != null)
            {
                bodyLayout.minHeight = 120;
                bodyLayout.preferredHeight = currentPage == "language" ? 150 : -1;
                bodyLayout.flexibleHeight = currentPage == "language" ? 0 : 1;
            }
            var spacer = submenu.transform.Find("SubmenuContent/ActionSpacer");
            if (spacer != null) spacer.GetComponent<LayoutElement>().flexibleHeight = currentPage == "language" ? 1 : 0;
            if (languageSelectedSprite != null && languageUnselectedSprite != null)
            {
                var english = languageChoices.transform.Find("EnglishButton").GetComponent<Image>();
                var vietnamese = languageChoices.transform.Find("VietnameseButton").GetComponent<Image>();
                english.sprite = prefs.Language == "en" ? languageSelectedSprite : languageUnselectedSprite;
                vietnamese.sprite = prefs.Language == "vi" ? languageSelectedSprite : languageUnselectedSprite;
            }
            submenuTitle.text = Translate(currentPage);
            if (currentPage == "language") submenuBody.text = Translate("languageBody");
            else if (currentPage == "how") submenuBody.text = Translate("howBody");
            else if (currentPage == "about")
                submenuBody.text = "Cosmic Cargo Sort\n" + Translate("version") + " " + Application.version + "\n\n" + Translate("aboutBody");
        }
        public void Back()
        {
            if (currentPage == null && showingMore) showingMore = false;
            currentPage = null; ShowMainSections(); FitCard();
        }
        public void Privacy() { OpenConfiguredUrl(privacyUrl); }
        public void Terms() { OpenConfiguredUrl(termsUrl); }
        private void OpenConfiguredUrl(string url)
        {
            if (Uri.TryCreate(url, UriKind.Absolute, out var parsed) && (parsed.Scheme == "https" || parsed.Scheme == "http"))
                Application.OpenURL(parsed.AbsoluteUri);
        }
        public void Contact()
        {
            if (!string.IsNullOrWhiteSpace(contactEmail) && contactEmail.Contains("@") && !contactEmail.Contains("\n") && !contactEmail.Contains("\r"))
                Application.OpenURL("mailto:" + Uri.EscapeDataString(contactEmail));
        }
        private void ToggleSound() { CosmicCargo.Audio.GameAudio.PlaySettingsToggle(); }
    }
}
