using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public class EmergencyLocker : MonoBehaviour
{
    public Transform leftDoor;
    public Transform rightDoor;
    public GameObject contents;
    public float openAngle = 105f;
    public float doorSpeed = 5f;

    public bool IsOpen { get; private set; }

    Quaternion leftClosed;
    Quaternion rightClosed;
    Quaternion leftOpen;
    Quaternion rightOpen;
    float lastToggleTime = -1f;

    void Awake()
    {
        if (leftDoor != null)
        {
            leftClosed = leftDoor.localRotation;
            leftOpen = leftClosed * Quaternion.Euler(0f, -openAngle, 0f);
        }
        if (rightDoor != null)
        {
            rightClosed = rightDoor.localRotation;
            rightOpen = rightClosed * Quaternion.Euler(0f, openAngle, 0f);
        }
        if (contents != null) contents.SetActive(false);

        foreach (var interactable in GetComponentsInChildren<XRBaseInteractable>(true))
            interactable.selectEntered.AddListener(OnXrSelect);
    }

    void OnXrSelect(SelectEnterEventArgs _)
    {
        Toggle();
    }

    void Update()
    {
        float step = doorSpeed * Time.deltaTime;
        if (leftDoor != null) leftDoor.localRotation = Quaternion.Slerp(leftDoor.localRotation, IsOpen ? leftOpen : leftClosed, step);
        if (rightDoor != null) rightDoor.localRotation = Quaternion.Slerp(rightDoor.localRotation, IsOpen ? rightOpen : rightClosed, step);
    }

    public void Toggle()
    {
        if (Time.unscaledTime - lastToggleTime < 0.2f) return;
        lastToggleTime = Time.unscaledTime;
        IsOpen = !IsOpen;
        if (contents != null) contents.SetActive(IsOpen);
    }
}
