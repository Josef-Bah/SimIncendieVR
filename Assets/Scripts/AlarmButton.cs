using UnityEngine;

public class AlarmButton : MonoBehaviour
{
    bool pressed;

    public void Press()
    {
        if (pressed) return;
        pressed = true;
        GetComponent<Renderer>().material.color = Color.green;
        GameManager.Instance.TriggerAlarm();
    }
}