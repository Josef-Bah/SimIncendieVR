using UnityEngine;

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
    }

    void Update()
    {
        float step = doorSpeed * Time.deltaTime;
        if (leftDoor != null) leftDoor.localRotation = Quaternion.Slerp(leftDoor.localRotation, IsOpen ? leftOpen : leftClosed, step);
        if (rightDoor != null) rightDoor.localRotation = Quaternion.Slerp(rightDoor.localRotation, IsOpen ? rightOpen : rightClosed, step);
    }

    public void Toggle()
    {
        IsOpen = !IsOpen;
        if (contents != null) contents.SetActive(IsOpen);
    }
}
