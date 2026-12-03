using UnityEngine;
using UnityEngine.SceneManagement;

namespace RubberbandRacing.Core
{
    /// <summary>Entry scene: one-time setup, then loads the floor (lobby/throw) scene.</summary>
    public class BootLoader : MonoBehaviour
    {
        public string firstScene = "Floor";

        void Start()
        {
            Application.targetFrameRate = -1;
            SceneManager.LoadScene(firstScene);
        }
    }
}
