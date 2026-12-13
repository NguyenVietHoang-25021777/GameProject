using UnityEngine;
using GameProject.UI;
using GameProject.World;

namespace GameProject.Interaction
{
    /// <summary>
    /// Dock / Waystone interactable in World_Edoran. Pressing [E] unlocks this location
    /// for Fast Travel and opens the World Map (or directly ferries across a strait if configured).
    /// </summary>
    public class FastTravelPointInteractable : MonoBehaviour, IInteractable
    {
        [SerializeField] private string locationId = "xhalleah";
        [SerializeField] private string displayName = "Bến Tàu / Đá Dịch Chuyển";
        [SerializeField] private string directDestinationLocationId = "";

        public string InteractionName => displayName;
        public bool CanInteract => enabled && gameObject.activeInHierarchy;
        public Transform InteractionTransform => transform;

        public void Configure(string locId, string label, string directTargetId = "")
        {
            locationId = locId;
            displayName = label;
            directDestinationLocationId = directTargetId;
        }

        public void Interact(PlayerInteractor interactor)
        {
            EdoranWorldMapRegistry registry = EdoranWorldMapRegistry.Resolve();
            if (registry != null && !string.IsNullOrWhiteSpace(locationId))
            {
                registry.UnlockLocation(locationId, showNotification: true);
            }

            if (registry != null && !string.IsNullOrWhiteSpace(directDestinationLocationId))
            {
                WorldLocationInfo target = registry.FindLocationById(directDestinationLocationId);
                if (target != null)
                {
                    registry.UnlockLocation(target.id, showNotification: false);
                    registry.FastTravelTo(target);
                    return;
                }
            }

            WorldMapController worldMap = FindAnyObjectByType<WorldMapController>();
            if (worldMap != null)
            {
                worldMap.OpenMap(locationId);
            }
        }
    }
}
