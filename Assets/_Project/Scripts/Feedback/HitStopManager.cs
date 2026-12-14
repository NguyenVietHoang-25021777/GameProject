using UnityEngine;
using GameProject.UI;

namespace GameProject.Feedback
{
    /// <summary>
    /// Brief frame-freeze (hit-stop) feedback for heavy skill impacts (0.04-0.06s).
    /// Uses unscaled time and strictly respects PauseMenuController and GameOverController
    /// so it never conflicts with or unpauses Time.timeScale = 0 menus.
    /// </summary>
    public class HitStopManager : MonoBehaviour
    {
        public static HitStopManager Instance { get; private set; }

        private PauseMenuController _pauseMenu;
        private GameOverController _gameOver;

        private bool _isHitStopping;
        private float _remainingUnscaled;
        private float _previousTimeScale = 1f;

        public bool IsHitStopping => _isHitStopping;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }

            Instance = this;
        }

        private void OnDestroy()
        {
            RestoreTimeScaleIfSafe();
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void OnDisable()
        {
            RestoreTimeScaleIfSafe();
        }

        private void Update()
        {
            if (!_isHitStopping)
            {
                return;
            }

            if (IsHardPauseActive())
            {
                // Pause menu or Game Over took over while hit-stopping: abort cleanly and leave timeScale = 0
                _isHitStopping = false;
                _remainingUnscaled = 0f;
                return;
            }

            _remainingUnscaled -= Time.unscaledDeltaTime;
            if (_remainingUnscaled <= 0f)
            {
                RestoreTimeScaleIfSafe();
            }
        }

        public static void Trigger(float durationSeconds = 0.05f, float slowTimeScale = 0.04f)
        {
            HitStopManager mgr = ResolveOrCreate();
            mgr?.TriggerInternal(durationSeconds, slowTimeScale);
        }

        public static HitStopManager ResolveOrCreate()
        {
            if (Instance != null)
            {
                return Instance;
            }

            HitStopManager existing = FindAnyObjectByType<HitStopManager>();
            if (existing != null)
            {
                Instance = existing;
                return existing;
            }

            GameObject go = new GameObject("HitStopManager");
            Instance = go.AddComponent<HitStopManager>();
            return Instance;
        }

        public void TriggerInternal(float durationSeconds = 0.05f, float slowTimeScale = 0.04f)
        {
            if (durationSeconds <= 0f || IsHardPauseActive())
            {
                return;
            }

            if (!_isHitStopping && Time.timeScale <= 0.01f)
            {
                // External pause/freeze active — never override it
                return;
            }

            float clampedDuration = Mathf.Clamp(durationSeconds, 0.02f, 0.12f);
            float clampedScale = Mathf.Clamp(slowTimeScale, 0.01f, 0.25f);

            if (!_isHitStopping)
            {
                _previousTimeScale = Time.timeScale > 0.01f ? Time.timeScale : 1f;
                _isHitStopping = true;
            }

            _remainingUnscaled = Mathf.Max(_remainingUnscaled, clampedDuration);
            Time.timeScale = Mathf.Min(Time.timeScale, clampedScale);
        }

        private void RestoreTimeScaleIfSafe()
        {
            if (!_isHitStopping)
            {
                return;
            }

            _isHitStopping = false;
            _remainingUnscaled = 0f;

            if (!IsHardPauseActive())
            {
                Time.timeScale = _previousTimeScale > 0.01f ? _previousTimeScale : 1f;
            }
        }

        private bool IsHardPauseActive()
        {
            if (_pauseMenu == null) _pauseMenu = FindAnyObjectByType<PauseMenuController>();
            if (_pauseMenu != null && _pauseMenu.IsPaused)
            {
                return true;
            }

            if (_gameOver == null) _gameOver = FindAnyObjectByType<GameOverController>();
            if (_gameOver != null && _gameOver.IsGameOver)
            {
                return true;
            }

            return false;
        }
    }
}
