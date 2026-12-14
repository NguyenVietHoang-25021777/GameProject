using UnityEngine;

namespace GameProject.Feedback
{
    /// <summary>
    /// Animates 3D crystalline ice spikes erupting rapidly from the ground, holding briefly,
    /// and melting smoothly back down for VFX_FrostSlow.
    /// </summary>
    public class IceSpikeEruptAnimator : MonoBehaviour
    {
        [SerializeField] private float eruptDuration = 0.14f;
        [SerializeField] private float holdDuration = 0.85f;
        [SerializeField] private float meltDuration = 0.42f;

        private Vector3[] _targetScales;
        private Transform[] _children;
        private float _elapsed;

        private void Awake()
        {
            int count = transform.childCount;
            _children = new Transform[count];
            _targetScales = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                _children[i] = transform.GetChild(i);
                _targetScales[i] = _children[i].localScale;
                _children[i].localScale = new Vector3(_targetScales[i].x, 0.01f, _targetScales[i].z);
            }
        }

        private void Update()
        {
            if (_children == null || _children.Length == 0)
            {
                return;
            }

            _elapsed += Time.deltaTime;
            float factor;
            if (_elapsed < eruptDuration)
            {
                float t = Mathf.Clamp01(_elapsed / Mathf.Max(0.01f, eruptDuration));
                factor = 1f - (1f - t) * (1f - t) * (1f - t); // fast punchy ease-out
            }
            else if (_elapsed < eruptDuration + holdDuration)
            {
                factor = 1f;
            }
            else
            {
                float t = Mathf.Clamp01((_elapsed - eruptDuration - holdDuration) / Mathf.Max(0.01f, meltDuration));
                factor = Mathf.Max(0.001f, 1f - t * t);
            }

            for (int i = 0; i < _children.Length; i++)
            {
                if (_children[i] == null) continue;
                Vector3 baseScale = _targetScales[i];
                _children[i].localScale = new Vector3(
                    baseScale.x * Mathf.Lerp(0.45f, 1f, factor),
                    Mathf.Max(0.01f, baseScale.y * factor),
                    baseScale.z * Mathf.Lerp(0.45f, 1f, factor));
            }
        }
    }
}
