using UnityEngine;
using UnityEngine.UI;

namespace CosmicCargo.Audio
{
    [RequireComponent(typeof(Button))]
    [DisallowMultipleComponent]
    [AddComponentMenu("Cosmic Cargo/Audio/Button Feedback")]
    public sealed class AudioButtonFeedback : MonoBehaviour
    {
        [SerializeField, Tooltip("Tắt riêng âm thanh của button này.")] private bool playSound = true;
        [SerializeField, Tooltip("Chọn cue trong CosmicAudioCatalog.")] private AudioCue cue = AudioCue.Click;
        private Button button;

        private void Awake() => button = GetComponent<Button>();
        private void OnEnable() => button.onClick.AddListener(Play);
        private void OnDisable() { if (button) button.onClick.RemoveListener(Play); }
        private void Play() { if (playSound) GameAudio.Play(cue); }
    }
}
