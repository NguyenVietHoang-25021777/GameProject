using UnityEngine;

namespace GameProject.Feedback
{
    /// <summary>
    /// Flashes a dynamic Point Light on skill impact/cast and smoothly fades it to zero
    /// (with optional flicker for flame/energy bursts).
    /// </summary>
    [RequireComponent(typeof(Light))]
    public class LightFlashFade : MonoBehaviour
    {
        [SerializeField] private float peakIntensity = 14f;
        [SerializeField] private float duration = 0.55f;
        [SerializeField] private float flickerAmplitude = 0f;
        [SerializeField] private float flickerSpeed = 28f;

        private Light _light;
        private float _elapsed;

        private void Awake()
        {
            _light = GetComponent<Light>();
        }

        private void OnEnable()
        {
            _elapsed = 0f;
            if (_light != null)
            {
                _light.enabled = true;
                _light.intensity = peakIntensity;
            }
        }

        private void Update()
        {
            if (_light == null || !_light.enabled)
            {
                return;
            }

            _elapsed += Time.deltaTime;
            float safeDuration = Mathf.Max(0.02f, duration);
            if (_elapsed >= safeDuration)
            {
                _light.intensity = 0f;
                _light.enabled = false;
                return;
            }

            float remain = 1f - (_elapsed / safeDuration);
            float easeOut = remain * remain;
            float flicker = flickerAmplitude > 0.001f
                ? 1f + Mathf.Sin(_elapsed * flickerSpeed) * flickerAmplitude
                : 1f;
            _light.intensity = Mathf.Max(0f, peakIntensity * easeOut * flicker);
        }

        public void Configure(float intensity, float fadeDuration, Color color, float range, float flicker = 0f)
        {
            peakIntensity = intensity;
            duration = fadeDuration;
            flickerAmplitude = flicker;

            if (_light == null) _light = GetComponent<Light>();
            if (_light != null)
            {
                _light.color = color;
                _light.range = range;
                _light.intensity = intensity;
            }
        }
    }
}
