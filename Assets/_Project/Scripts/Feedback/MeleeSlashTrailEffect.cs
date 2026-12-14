using UnityEngine;

namespace GameProject.Feedback
{
    /// <summary>
    /// Sweeps an HDR TrailRenderer along a crisp melee sword arc in front of the Player.
    /// </summary>
    public class MeleeSlashTrailEffect : MonoBehaviour
    {
        [SerializeField] private Transform bladeTip;
        [SerializeField] private float arcRadius = 1.45f;
        [SerializeField] private float startAngleDeg = -75f;
        [SerializeField] private float endAngleDeg = 75f;
        [SerializeField] private float slashTiltDeg = -14f;
        [SerializeField] private float sweepDuration = 0.13f;
        [SerializeField] private float totalLifetime = 0.42f;

        private Transform _followTarget;
        private Vector3 _anchorOffset = new Vector3(0f, 1.05f, 0.25f);
        private Quaternion _baseRotation;
        private float _elapsed;

        public void Launch(Transform caster, bool flipDirection = false)
        {
            _followTarget = caster;
            if (caster != null)
            {
                _baseRotation = caster.rotation;
                transform.position = caster.position + caster.TransformDirection(_anchorOffset);
                transform.rotation = _baseRotation * Quaternion.Euler(0f, 0f, flipDirection ? -slashTiltDeg : slashTiltDeg);
            }

            if (flipDirection)
            {
                float tmp = startAngleDeg;
                startAngleDeg = endAngleDeg;
                endAngleDeg = tmp;
            }

            if (bladeTip == null)
            {
                bladeTip = transform.Find("BladeTip");
            }

            PositionTip(0f);
            TrailRenderer tr = GetComponentInChildren<TrailRenderer>();
            if (tr != null)
            {
                tr.Clear();
                tr.emitting = true;
            }
        }

        private void Update()
        {
            if (_followTarget != null)
            {
                transform.position = _followTarget.position + _followTarget.TransformDirection(_anchorOffset);
            }

            _elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(_elapsed / Mathf.Max(0.02f, sweepDuration));
            float eased = 1f - (1f - t) * (1f - t);
            PositionTip(eased);

            if (_elapsed >= sweepDuration)
            {
                TrailRenderer tr = GetComponentInChildren<TrailRenderer>();
                if (tr != null)
                {
                    tr.emitting = false;
                }
            }

            if (_elapsed >= totalLifetime)
            {
                Destroy(gameObject);
            }
        }

        private void PositionTip(float normalizedT)
        {
            if (bladeTip == null)
            {
                return;
            }

            float deg = Mathf.Lerp(startAngleDeg, endAngleDeg, normalizedT);
            float rad = deg * Mathf.Deg2Rad;
            bladeTip.localPosition = new Vector3(Mathf.Sin(rad) * arcRadius, 0f, Mathf.Cos(rad) * arcRadius);
        }
    }
}
