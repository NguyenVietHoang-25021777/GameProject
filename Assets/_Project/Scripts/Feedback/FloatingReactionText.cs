using UnityEngine;

namespace GameProject.Feedback
{
    /// <summary>
    /// Crisp world-space floating text popup for Elemental Reactions ("TAN CHẢY!", "QUÁ TẢI!", etc.)
    /// that billboards toward Camera.main, rises smoothly with punchy scale-in, and destroys itself cleanly.
    /// </summary>
    public class FloatingReactionText : MonoBehaviour
    {
        private TextMesh _textMesh;
        private Color _baseColor;
        private float _elapsed;
        private float _duration = 1.15f;
        private float _riseSpeed = 1.65f;
        private Vector3 _baseScale;

        public static FloatingReactionText Spawn(Vector3 worldPos, string text, Color color, float scale = 1f)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            GameObject go = new GameObject($"ReactionPopup_{text}");
            go.transform.position = worldPos + new Vector3(Random.Range(-0.3f, 0.3f), 0.15f, Random.Range(-0.3f, 0.3f));

            TextMesh tm = go.AddComponent<TextMesh>();
            tm.text = text;
            tm.alignment = TextAlignment.Center;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.fontSize = 48;
            tm.characterSize = 0.085f * Mathf.Max(0.6f, scale);
            tm.fontStyle = FontStyle.Bold;
            tm.color = color;

            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }

            FloatingReactionText popup = go.AddComponent<FloatingReactionText>();
            popup._textMesh = tm;
            popup._baseColor = color;
            popup._baseScale = Vector3.one * Mathf.Max(0.6f, scale);
            go.transform.localScale = popup._baseScale * 0.4f;
            return popup;
        }

        private void LateUpdate()
        {
            _elapsed += Time.unscaledDeltaTime;
            if (_elapsed >= _duration)
            {
                Destroy(gameObject);
                return;
            }

            transform.position += Vector3.up * (_riseSpeed * Time.unscaledDeltaTime);

            Camera cam = Camera.main;
            if (cam != null)
            {
                transform.rotation = Quaternion.LookRotation(transform.position - cam.transform.position, Vector3.up);
            }

            float t = _elapsed / _duration;
            float popScale = t < 0.14f
                ? Mathf.Lerp(0.55f, 1.22f, t / 0.14f)
                : Mathf.Lerp(1.22f, 0.95f, (t - 0.14f) / 0.86f);
            transform.localScale = _baseScale * popScale;

            if (_textMesh != null)
            {
                float alpha = t < 0.62f ? 1f : Mathf.Clamp01(1f - (t - 0.62f) / 0.38f);
                _textMesh.color = new Color(_baseColor.r, _baseColor.g, _baseColor.b, alpha);
            }
        }
    }
}
