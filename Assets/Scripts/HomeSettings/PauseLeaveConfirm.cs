using System.Collections;
using CosmicCargo.Motion;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CosmicCargo.Home
{
    /// <summary>
    /// Bước xác nhận "Rời ván chơi?" chen giữa nút THOÁT của popup Tạm dừng và GameplayPauseSettings.GoHome().
    /// Không đổi logic thoát: RỜI ĐI gọi đúng GoHome() có sẵn. Gắn trên SettingsSafeArea (bật/tắt cùng modal),
    /// nên mỗi lần mở Tạm dừng đều reset về panel Tạm dừng.
    /// </summary>
    public sealed class PauseLeaveConfirm : MonoBehaviour
    {
        [SerializeField] private GameplayPauseSettings pause;
        [SerializeField] private GameObject pausePanel;
        [SerializeField] private GameObject confirmRoot;
        [SerializeField] private RectTransform motion;
        [SerializeField] private CanvasGroup fade;
        [SerializeField] private Button stayButton;
        private Coroutine showing;

        // Đang chạy animation đóng = không còn hiện (chỉ dùng trong lớp này: Show/Stay/Leave).
        public bool IsShowing => confirmRoot && confirmRoot.activeSelf && !PopupAnimator.IsClosingOn(confirmRoot);

        private void OnEnable() => ResetToPause();

        private void OnDisable()
        {
            if (showing != null) StopCoroutine(showing);
            showing = null;
        }

        public void Show()
        {
            if (!pause || !pause.IsOpen || pause.IsClosing || IsShowing) return;
            pausePanel.SetActive(false);
            confirmRoot.SetActive(true);
            CosmicCargo.Audio.GameAudio.PlayPopupOpen();
            if (EventSystem.current && stayButton) EventSystem.current.SetSelectedGameObject(stayButton.gameObject);
            if (showing != null) StopCoroutine(showing);
            showing = StartCoroutine(Animate());
        }

        public void Stay()
        {
            if (!IsShowing) return;
            // Có PopupAnimator: chạy chuỗi đóng rồi mới quay lại panel Tạm dừng. Không có: như cũ (ngay lập tức).
            if (PopupAnimator.Play(confirmRoot, false, out var closing))
            {
                if (showing != null) StopCoroutine(showing);
                showing = StartCoroutine(StayAfter(closing));
                return;
            }
            ReturnToPause();
        }

        private IEnumerator StayAfter(IEnumerator closing)
        {
            yield return closing;
            showing = null;
            ReturnToPause();
        }

        private void ReturnToPause()
        {
            ResetToPause();
            // Panel Tạm dừng hiện lại với chuỗi mở (nền tối giữ nguyên); không có animator → không làm gì.
            if (pause) PopupAnimator.Replay(pause.modal, true);
            if (EventSystem.current && pause && pause.resumeButton)
                EventSystem.current.SetSelectedGameObject(pause.resumeButton.gameObject);
        }

        public void Leave()
        {
            if (IsShowing && pause) pause.GoHome();
        }

        private void ResetToPause()
        {
            if (showing != null) StopCoroutine(showing);
            showing = null;
            if (confirmRoot) confirmRoot.SetActive(false);
            if (pausePanel) pausePanel.SetActive(true);
            if (motion) motion.localScale = Vector3.one;
            if (fade) fade.alpha = 1;
        }

        private IEnumerator Animate()
        {
            const float duration = .2f;
            if (!PopupAnimator.Play(confirmRoot, true, out _))
            for (float t = 0; t < duration && !MotionRuntime.Reduced; t += Time.unscaledDeltaTime)
            {
                float k = 1 - Mathf.Pow(1 - t / duration, 3);
                motion.localScale = Vector3.one * Mathf.Lerp(.9f, 1, k);
                fade.alpha = k;
                yield return null;
            }
            motion.localScale = Vector3.one;
            fade.alpha = 1;
            showing = null;
        }
    }
}
