using UnityEngine;
using GameProject.Skills;

namespace GameProject.World
{
    /// <summary>
    /// Shows or hides a target GameObject (such as the Hidden Secret Manual Pedestal in Zone_AncientRuins)
    /// based on a WorldStateManager key/value or flag condition, reacting live to OnWorldStateChanged.
    /// Place this component on an active parent/controller object so it stays subscribed even while targetObject is hidden.
    /// </summary>
    public class WorldConditionVisibility : MonoBehaviour
    {
        [Header("Condition")]
        [SerializeField] private string requiredKey = "traveler_saved";
        [SerializeField] private int requiredValue = 1;
        [SerializeField] private bool acceptMatchingFlag = true;

        [Header("Target")]
        [SerializeField] private GameObject targetObject;
        [SerializeField] private bool playRevealVfx = true;

        private WorldStateManager _worldState;
        private bool _isSubscribed;
        private bool _wasVisible;

        public GameObject TargetObject => targetObject;
        public string RequiredKey => requiredKey;
        public int RequiredValue => requiredValue;

        private void OnEnable()
        {
            Subscribe();
            EvaluateAndApply(allowVfx: false);
        }

        private void Start()
        {
            Subscribe();
            EvaluateAndApply(allowVfx: false);
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        private void OnDestroy()
        {
            Unsubscribe();
        }

        public bool IsConditionMet()
        {
            WorldStateManager state = _worldState != null ? _worldState : WorldStateManager.Resolve();
            if (state == null || string.IsNullOrEmpty(requiredKey))
            {
                return false;
            }

            if (state.GetInt(requiredKey, 0) == requiredValue)
            {
                return true;
            }

            return acceptMatchingFlag && requiredValue == 1 && state.HasFlag(requiredKey);
        }

        public void EvaluateAndApply(bool allowVfx = true)
        {
            if (targetObject == null)
            {
                return;
            }

            if (targetObject == gameObject)
            {
                Debug.LogWarning($"[WorldConditionVisibility] '{name}' targets itself; place this component on an active parent controller instead.");
                return;
            }

            bool shouldBeVisible = IsConditionMet();
            bool revealedNow = shouldBeVisible && !_wasVisible && allowVfx;

            if (targetObject.activeSelf != shouldBeVisible)
            {
                targetObject.SetActive(shouldBeVisible);
            }

            _wasVisible = shouldBeVisible;

            if (revealedNow && playRevealVfx)
            {
                SkillVisualEffect.SpawnHighLeapRing(targetObject.transform.position);
            }
        }

        private void Subscribe()
        {
            WorldStateManager resolved = WorldStateManager.Resolve();
            if (_isSubscribed && _worldState == resolved)
            {
                return;
            }

            Unsubscribe();

            _worldState = resolved;
            if (_worldState != null)
            {
                _worldState.OnWorldStateChanged += HandleWorldStateChanged;
                _isSubscribed = true;
            }
        }

        private void Unsubscribe()
        {
            if (_worldState != null && _isSubscribed)
            {
                _worldState.OnWorldStateChanged -= HandleWorldStateChanged;
            }

            _worldState = null;
            _isSubscribed = false;
        }

        private void HandleWorldStateChanged(string key, int value)
        {
            if (key == requiredKey || key == "_world_state_loaded")
            {
                EvaluateAndApply(allowVfx: key == requiredKey);
            }
        }
    }
}
