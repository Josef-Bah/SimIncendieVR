using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public class FlashlightPickup : MonoBehaviour
{
    public Light beam;
    public Vector3 handPosition = new Vector3(0.18f, -0.14f, 0.38f);
    public Vector3 handRotation = Vector3.zero;

    public bool IsCollected { get; private set; }
    public bool IsOn { get; private set; }

    void Awake()
    {
        var interactable = GetComponent<XRBaseInteractable>();
        if (interactable != null)
            interactable.selectEntered.AddListener(OnXrSelect);
    }

    void OnXrSelect(SelectEnterEventArgs _)
    {
        if (!IsCollected)
        {
            PlayerController player = FindAnyObjectByType<PlayerController>();
            if (player != null) Collect(player);
        }
        else
        {
            SetOn(!IsOn);
        }
    }

    public bool Collect(PlayerController player)
    {
        if (IsCollected || player == null) return false;
        if (!player.EquipFlashlight(this)) return false;

        IsCollected = true;
        foreach (Collider itemCollider in GetComponentsInChildren<Collider>())
            itemCollider.enabled = false;
        var interactable = GetComponent<XRBaseInteractable>();
        if (interactable != null) interactable.enabled = false;
        transform.SetParent(player.handPoint, false);
        transform.localPosition = handPosition;
        transform.localRotation = Quaternion.Euler(handRotation);
        SetOn(true);
        return true;
    }

    public void SetOn(bool on)
    {
        IsOn = on;
        if (beam != null) beam.enabled = on;
    }
}
