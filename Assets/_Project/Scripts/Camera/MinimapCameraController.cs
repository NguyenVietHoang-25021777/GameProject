using UnityEngine;

namespace GameProject.CameraSystem
{
    /// <summary>
    /// Top-down orthographic camera following the Player and rendering into a RenderTexture for the Minimap.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class MinimapCameraController : MonoBehaviour
    {
        [Header("Follow Target")]
        [SerializeField] private Transform target;
        [SerializeField] private float fixedHeight = 220f;

        [Header("Zoom")]
        [SerializeField] private float defaultOrthoSize = 72f;
        [SerializeField] private float minOrthoSize = 32f;
        [SerializeField] private float maxOrthoSize = 150f;
        [SerializeField] private float zoomStep = 16f;
        [SerializeField] private float zoomSmoothSpeed = 10f;

        private Camera _camera;
        private float _targetOrthoSize;

        public Camera MinimapCamera => _camera;
        public float CurrentOrthoSize => _camera != null ? _camera.orthographicSize : defaultOrthoSize;
        public float TargetOrthoSize => _targetOrthoSize;

        private void Awake()
        {
            _camera = GetComponent<Camera>();
            _camera.orthographic = true;
            _targetOrthoSize = Mathf.Clamp(defaultOrthoSize, minOrthoSize, maxOrthoSize);
            _camera.orthographicSize = _targetOrthoSize;
            transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        }

        private void Start()
        {
            ResolveTarget();
            SnapToTarget();
        }

        private void LateUpdate()
        {
            if (target == null)
            {
                ResolveTarget();
                if (target == null)
                {
                    return;
                }
            }

            Vector3 pos = target.position;
            transform.position = new Vector3(pos.x, fixedHeight, pos.z);
            transform.rotation = Quaternion.Euler(90f, 0f, 0f);

            if (_camera != null)
            {
                _camera.orthographicSize = Mathf.Lerp(
                    _camera.orthographicSize,
                    _targetOrthoSize,
                    Mathf.Clamp01(Time.unscaledDeltaTime * zoomSmoothSpeed));
            }
        }

        public void SetTarget(Transform followTarget)
        {
            target = followTarget;
            SnapToTarget();
        }

        public void ZoomIn()
        {
            _targetOrthoSize = Mathf.Clamp(_targetOrthoSize - zoomStep, minOrthoSize, maxOrthoSize);
        }

        public void ZoomOut()
        {
            _targetOrthoSize = Mathf.Clamp(_targetOrthoSize + zoomStep, minOrthoSize, maxOrthoSize);
        }

        public void SetOrthoSize(float size)
        {
            _targetOrthoSize = Mathf.Clamp(size, minOrthoSize, maxOrthoSize);
            if (_camera != null)
            {
                _camera.orthographicSize = _targetOrthoSize;
            }
        }

        private void ResolveTarget()
        {
            if (target != null)
            {
                return;
            }

            GameObject player = GameObject.Find("Player");
            if (player != null)
            {
                target = player.transform;
            }
        }

        private void SnapToTarget()
        {
            if (target == null)
            {
                return;
            }

            Vector3 pos = target.position;
            transform.position = new Vector3(pos.x, fixedHeight, pos.z);
            transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        }
    }
}
