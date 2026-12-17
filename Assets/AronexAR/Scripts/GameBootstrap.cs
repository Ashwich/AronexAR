using UnityEngine;

namespace Aronex
{
    /// <summary>Put on one GameObject in the scene. Creates every game system.</summary>
    public class GameBootstrap : MonoBehaviour
    {
        void Awake()
        {
            Application.targetFrameRate = 60;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;

            gameObject.AddComponent<ARRig>();
            gameObject.AddComponent<GameManager>();
            gameObject.AddComponent<World>();
            Sfx.Init(gameObject);
            gameObject.AddComponent<PlayerHealth>();
            gameObject.AddComponent<PlayerWeapon>();
            gameObject.AddComponent<NetGame>();
            gameObject.AddComponent<UIManager>();
        }
    }
}
