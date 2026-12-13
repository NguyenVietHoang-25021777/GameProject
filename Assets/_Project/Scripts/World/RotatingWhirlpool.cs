using UnityEngine;

namespace GameProject.World
{
    /// <summary>
    /// Smoothly rotates concentric vortex rings or pulses emissive world landmarks (e.g., O'Hima whirlpool).
    /// </summary>
    public class RotatingWhirlpool : MonoBehaviour
    {
        [SerializeField] private float rotationSpeedDegrees = 42f;
        [SerializeField] private float bobAmplitude = 0.25f;
        [SerializeField] private float bobSpeed = 1.6f;

        private Vector3 _baseLocalPosition;

        private void Awake()
        {
            _baseLocalPosition = transform.localPosition;
        }

        private void Update()
        {
            transform.Rotate(Vector3.up, rotationSpeedDegrees * Time.deltaTime, Space.Self);
            if (bobAmplitude > 0.001f)
            {
                Vector3 pos = _baseLocalPosition;
                pos.y += Mathf.Sin(Time.time * bobSpeed) * bobAmplitude;
                transform.localPosition = pos;
            }
        }
    }
}
