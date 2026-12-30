using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Thin, safe wrapper around the Animator of an imported character.
/// Parameters expected in the controller (all optional, missing ones are ignored):
///   float Speed | bool Swimming | bool Panic | bool Drowning | trigger Rescued | trigger Cheer
/// The "Tools > Flood > Characters" menu builds such a controller from any imported character.
///
/// On top of the clips it adds a small procedural layer (geometric transformations, course "Rigidbody &amp; Collisions"):
///   * Swimming: the model leans forward and floats with its shoulders at the water surface (it bobs with the waves)
///   * Drowning: the model tips face-down and sinks
/// The NavMeshAgent / collider on the root are not touched: only the "Model" child moves.
/// </summary>
public class CharacterAnim : MonoBehaviour
{
    public Animator animator;
    [Header("Water pose")]
    public float swimPitch = 62f;          // degrees the body leans forward while swimming
    public float drownPitch = 88f;         // face down
    public float pivotHeight = 0.9f;       // the body rotates around the hips
    public float swimStartDepth = 0.9f;    // same as Evacuee.swimDepth
    public float turnSpeed = 4f;

    readonly HashSet<string> names = new HashSet<string>();
    Transform model;
    Vector3 basePos;
    Quaternion baseRot;
    bool swimming, drowning, panic;
    float pitch, lift;

    void Awake()
    {
        if (animator == null) animator = GetComponentInChildren<Animator>();
        model = transform.Find("Model");
        if (model != null) { basePos = model.localPosition; baseRot = model.localRotation; }
        if (animator == null) return;
        animator.applyRootMotion = false;                 // movement comes from the NavMeshAgent / Rigidbody
        foreach (AnimatorControllerParameter p in animator.parameters) names.Add(p.name);
    }

    public void SetSpeed(float v) { if (animator != null && names.Contains("Speed")) animator.SetFloat("Speed", v, 0.04f, Time.deltaTime); }

    public void SetBool(string n, bool v)
    {
        if (n == "Swimming") swimming = v;
        else if (n == "Drowning") drowning = v;
        else if (n == "Panic") panic = v;
        if (animator != null && names.Contains(n)) animator.SetBool(n, v);
    }

    public void Trigger(string n) { if (animator != null && names.Contains(n)) animator.SetTrigger(n); }

    void LateUpdate()
    {
        if (model == null) return;

        float depth = FloodManager.Instance != null ? FloodManager.Instance.GetDepth(transform.position.y) : 0f;
        // a frozen (panicking) person stands upright on the floor, waving for help: only real swimmers lean and float
        bool swimPose = swimming && !panic && !drowning && depth > swimStartDepth;
        float targetPitch = drowning ? drownPitch : (swimPose ? swimPitch : 0f);
        // swimmers float: their hips stay just under the surface (the NavMeshAgent keeps walking on the floor)
        float targetLift = swimPose
            ? Mathf.Max(0f, depth - pivotHeight - 0.1f) + 0.04f * Mathf.Sin(Time.time * 2.3f + transform.position.x)
            : 0f;

        float k = 1f - Mathf.Exp(-turnSpeed * Time.deltaTime);
        pitch = Mathf.Lerp(pitch, targetPitch, k);
        lift = Mathf.Lerp(lift, targetLift, k);

        Quaternion tilt = Quaternion.Euler(pitch, 0f, 0f);
        Vector3 pivot = Vector3.up * pivotHeight;
        model.localRotation = tilt * baseRot;
        model.localPosition = basePos + (pivot - tilt * pivot) + Vector3.up * lift;     // rotate around the hips, not the feet
    }
}
