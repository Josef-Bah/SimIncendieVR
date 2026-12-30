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
    public bool IsXrGrabbed { get; private set; }

    XRGrabInteractable grab;
    Rigidbody rb;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        grab = GetComponent<XRGrabInteractable>();
        if (grab != null)
        {
            grab.selectEntered.AddListener(OnXrGrab);
            grab.selectExited.AddListener(OnXrRelease);
            grab.activated.AddListener(OnXrActivate);
        }
    }

    void OnXrGrab(SelectEnterEventArgs _)
    {
        IsXrGrabbed = true;
        if (rb != null) { rb.isKinematic = false; rb.useGravity = true; }
        PlayerController player = FindAnyObjectByType<PlayerController>();
        if (player != null) player.RegisterFlashlight(this);
        SetOn(true);
    }

    void OnXrRelease(SelectExitEventArgs _)
    {
        IsXrGrabbed = false;
    }

    void OnXrActivate(ActivateEventArgs _)
    {
        SetOn(!IsOn);
    }

    public bool Collect(PlayerController player)
    {
        if (IsCollected || player == null) return false;
        if (!player.EquipFlashlight(this)) return false;

        IsCollected = true;
        IsXrGrabbed = false;
        if (grab != null) grab.enabled = false;
        if (rb != null) { rb.isKinematic = true; rb.useGravity = false; }
        foreach (Collider itemCollider in GetComponentsInChildren<Collider>())
            itemCollider.enabled = false;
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
