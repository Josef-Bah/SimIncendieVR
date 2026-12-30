using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public class LifeJacketPickup : MonoBehaviour
{
    void Awake()
    {
        var interactable = GetComponent<XRBaseInteractable>();
        if (interactable != null)
            interactable.selectEntered.AddListener(OnXrSelect);
    }

    void OnXrSelect(SelectEnterEventArgs _)
    {
        PlayerController player = FindAnyObjectByType<PlayerController>();
        if (player != null) Collect(player);
    }

    public bool Collect(PlayerController player)
    {
        if (player == null || !player.AcquireLifeJacket()) return false;
        Destroy(gameObject);
        return true;
    }
}
