using UnityEngine;

namespace GameProject.Feedback
{
    /// <summary>
    /// Cleanly destroys a multi-layer VFX root GameObject after its total lifetime expires.
    /// </summary>
    public class VfxAutoDestroy : MonoBehaviour
    {
        [SerializeField] private float lifetime = 2.6f;

        private float _elapsed;

        public void SetLifetime(float seconds)
        {
            lifetime = Mathf.Max(0.1f, seconds);
            _elapsed = 0f;
        }

        private void Update()
        {
            _elapsed += Time.deltaTime;
            if (_elapsed >= lifetime)
            {
                Destroy(gameObject);
            }
        }
    }
}
