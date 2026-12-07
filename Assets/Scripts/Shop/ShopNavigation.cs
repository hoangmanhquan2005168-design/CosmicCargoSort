using UnityEngine;
using UnityEngine.SceneManagement;

namespace CosmicCargo.Shop
{
    public sealed class ShopNavigation : MonoBehaviour
    {
        private bool loading;
        public void OpenShop() { Open("Shop"); }
        public void OpenHome() { Open("Home"); }
        private void Open(string scene)
        {
            if (loading || SceneManager.GetActiveScene().name == scene) return;
            loading = CosmicCargo.Motion.UiSceneTransition.Navigate(scene);
        }
    }
}
