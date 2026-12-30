using TMPro;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// A person trapped in the flooding building. They wait for the alarm (or leave on their own once the
/// water reaches their knees), swim slowly through deep water to the nearest reachable high ground and
/// may panic briefly or drown.
/// </summary>
[RequireComponent(typeof(NavMeshAgent))]
public class Evacuee : MonoBehaviour
{
    public enum State { Waiting, Evacuating, Panicked, Safe, Drowned }

    [Header("Behaviour")]
    public bool frightened;              // panics briefly in deep water
    public float baseSpeed = 2.2f;
    public float selfRescueDepth = 0.45f;   // water at the knees: leave without waiting for the alarm
    public float swimDepth = 0.9f;
    public float panicDepth = 0.9f;
    public float drownDepth = 1.5f;
    public float drownTime = 12f;

    [Header("Waiting behaviour (wander)")]
    public float wanderRadius = 4f;
    public float wanderSpeed = 1.1f;

    [Header("Optional visuals")]
    public TMP_Text helpLabel;           // "HELP! 7" above the head

    [Header("State (read-only)")]
    public State state = State.Waiting;
    public float drownTimer;

    NavMeshAgent agent;
    NavMeshPath path;
    CharacterAnim anim;
    VisionSensor sensor;
    Vector3 home;
    float nextWander;
    RefugeZone[] refuges;
    RefugeZone currentTarget;
    bool announcedPanic;
    bool rescuedWithLifeJacket;
    float nextPanicRun;

    public bool CanReceiveLifeJacket =>
        state != State.Safe && state != State.Drowned && !rescuedWithLifeJacket && (frightened || state == State.Panicked);

    void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        path = new NavMeshPath();
        anim = GetComponentInChildren<CharacterAnim>();
        sensor = GetComponent<VisionSensor>();
        agent.avoidancePriority = Random.Range(30, 61);          // crowd avoidance: lower number = more important
        agent.angularSpeed = 720f;
        agent.acceleration = 18f;
        agent.autoBraking = true;
        agent.updateRotation = false;
        if (helpLabel != null) helpLabel.gameObject.SetActive(false);
        agent.speed = baseSpeed;
    }

    void Start() { home = transform.position; nextWander = Time.time + Random.Range(0.5f, 3f); }

    // Called by the GameManager when the alarm is pulled (or by the evacuee itself when the water arrives)
    public void StartEvacuation()
    {
        if (state != State.Waiting) return;
        state = State.Evacuating;
        if (agent.isOnNavMesh) agent.ResetPath();
        refuges = FindObjectsByType<RefugeZone>();
        InvokeRepeating(nameof(ChooseRefuge), 0f, 0.25f);
    }

    void Update()
    {
        if (state == State.Safe)
        {
            agent.speed = baseSpeed;
            anim?.SetSpeed(agent.enabled && agent.isOnNavMesh ? agent.velocity.magnitude : 0f);
            return;
        }
        if (state == State.Drowned)
        {
            transform.position += Vector3.down * 0.25f * Time.deltaTime;     // sinks
            return;
        }

        float depth = FloodManager.Instance != null ? FloodManager.Instance.GetDepth(transform.position.y) : 0f;

        // 1) before the alarm: wander around, but save yourself if you see a burst drain or the water reaches your knees
        if (state == State.Waiting)
        {
            if (depth > selfRescueDepth) StartEvacuation();
            else if (sensor != null && sensor.visibleLeak != null && sensor.visibleLeak.Strength >= 1.3f)   // a big burst scares them
            {
                GameManager.Instance.Log($"{name} saw a burst drain and ran for high ground.");
                StartEvacuation();
            }
            else Wander();
        }

        // 2) wading / swimming is slow
        float mult = Mathf.Lerp(1f, 0.35f, Mathf.Clamp01(depth / 1.4f));
        agent.speed = (state == State.Waiting ? wanderSpeed : baseSpeed) * mult;

        // 3) frightened person panics downstairs with hands up until given a life jacket
        if (state == State.Evacuating && frightened && !rescuedWithLifeJacket && depth > panicDepth) EnterPanic();
        if (state == State.Panicked) PanicRunDownstairs();

        // 4) drowning timer
        if (depth > drownDepth && !rescuedWithLifeJacket) drownTimer += Time.deltaTime;
        else drownTimer = Mathf.Max(0f, drownTimer - 2f * Time.deltaTime);
        if (drownTimer >= drownTime) { Drown(); return; }

        if (helpLabel != null && helpLabel.gameObject.activeSelf)
            helpLabel.text = $"HELP! {Mathf.CeilToInt(drownTime - drownTimer)}";

        if (agent.enabled && agent.velocity.sqrMagnitude > 0.04f)
        {
            Vector3 flatVel = new Vector3(agent.velocity.x, 0f, agent.velocity.z);
            if (flatVel.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(flatVel), 720f * Time.deltaTime);
        }

        if (anim != null)
        {
            anim.SetSpeed(agent.enabled ? agent.velocity.magnitude : 0f);
            anim.SetBool("Swimming", depth > swimDepth);
            anim.SetBool("Panic", state == State.Panicked);
        }
    }

    /// <summary>The surge briefly frightens people who cannot swim.</summary>
    public void ForcePanic()
    {
        if (state == State.Waiting && frightened) StartEvacuation();
        if (state == State.Evacuating && frightened && !announcedPanic) EnterPanic();
    }

    /// <summary>Waiting behaviour: stroll to random walkable points around the starting position.</summary>
    void Wander()
    {
        if (!agent.isOnNavMesh) return;
        agent.speed = wanderSpeed;
        if (Time.time < nextWander || agent.pathPending || agent.remainingDistance > agent.stoppingDistance + 0.1f) return;

        Vector3 random = home + Random.insideUnitSphere * wanderRadius;
        if (NavMesh.SamplePosition(random, out NavMeshHit hit, 2f, NavMesh.AllAreas)) agent.SetDestination(hit.position);
        nextWander = Time.time + Random.Range(2f, 5f);
    }

    void EnterPanic()
    {
        state = State.Panicked;
        if (agent.isOnNavMesh)
        {
            agent.isStopped = false;
            agent.ResetPath();
        }
        nextPanicRun = 0f;
        if (helpLabel != null) helpLabel.gameObject.SetActive(true);
        if (!announcedPanic)
        {
            announcedPanic = true;
            GameManager.Instance.Say("Someone is panicking downstairs! Bring them a life jacket!", 5f);
            if (AudioManager.Instance != null) AudioManager.Instance.PlaySplash();
        }
    }

    void PanicRunDownstairs()
    {
        if (!agent.isOnNavMesh) return;
        if (Time.time < nextPanicRun && !agent.pathPending && agent.remainingDistance > agent.stoppingDistance + 0.2f) return;

        for (int i = 0; i < 6; i++)
        {
            Vector3 random = new Vector3(Random.Range(-11f, 11f), 0f, Random.Range(-6.5f, 4.5f));
            if (NavMesh.SamplePosition(random, out NavMeshHit hit, 2.5f, NavMesh.AllAreas) && hit.position.y < 1.0f)
            {
                agent.SetDestination(hit.position);
                break;
            }
        }
        nextPanicRun = Time.time + Random.Range(1.5f, 2.8f);
    }

    public bool GiveLifeJacket()
    {
        if (!CanReceiveLifeJacket) return false;
        rescuedWithLifeJacket = true;
        frightened = false;
        drownTimer = 0f;
        state = State.Evacuating;
        currentTarget = null;
        if (agent.isOnNavMesh)
        {
            agent.isStopped = false;
            agent.ResetPath();
        }
        if (helpLabel != null) helpLabel.gameObject.SetActive(false);
        anim?.SetBool("Panic", false);
        anim?.Trigger("Rescued");
        if (AudioManager.Instance != null) AudioManager.Instance.PlayRescue();
        GameManager.Instance.Log($"{name} received a life jacket and ran upstairs.");
        GameManager.Instance.Say("Life jacket given! They are heading upstairs!", 4f);
        ChooseRefuge();
        return true;
    }

    void ChooseRefuge()
    {
        if (state != State.Evacuating || !agent.isOnNavMesh) return;
        bool surge = GameManager.Instance.surgeActive;

        // If the current path became blocked or incomplete, forget the target
        if (currentTarget != null && !agent.pathPending && agent.pathStatus != NavMeshPathStatus.PathComplete)
            currentTarget = null;

        // If the target just got blocked by the surge debris, forget it too
        if (currentTarget != null && currentTarget.blockedBySurge && surge)
            currentTarget = null;

        float best = float.MaxValue;
        RefugeZone bestZone = null;
        Vector3 bestPoint = Vector3.zero;

        foreach (RefugeZone z in refuges)
        {
            if (z == null) continue;
            if (z.blockedBySurge && surge) continue;                 // skip blocked refuge
            if (!z.TryGetStandPoint(out Vector3 stand)) continue;
            if (!NavMesh.CalculatePath(transform.position, stand, NavMesh.AllAreas, path)) continue;
            if (path.status != NavMeshPathStatus.PathComplete) continue;

            float len = PathLength(path);
            if (len < best) { best = len; bestZone = z; bestPoint = stand; }
        }

        if (bestZone != null && bestZone != currentTarget)
        {
            currentTarget = bestZone;
            agent.ResetPath();
            agent.SetDestination(bestPoint);
        }
    }

    float PathLength(NavMeshPath p)
    {
        float total = 0f;
        for (int i = 1; i < p.corners.Length; i++)
            total += Vector3.Distance(p.corners[i - 1], p.corners[i]);
        return total;
    }

    /// <summary>Entered a high-ground zone.</summary>
    public void ReachSafety(RefugeZone zone = null)
    {
        if (state == State.Safe || state == State.Drowned) return;
        state = State.Safe;
        CancelInvoke();
        if (agent.isOnNavMesh)
        {
            agent.ResetPath();
            // do not stop on the edge of the zone (that is the top of the stairs: it would block everybody behind):
            // walk on to a free spot deeper on the high ground
            Vector3 spot;
            RefugeZone z = zone != null ? zone : currentTarget;
            if (z != null && z.TryGetStandPoint(out spot)) { agent.isStopped = false; agent.SetDestination(spot); }
            else agent.isStopped = true;
        }
        if (helpLabel != null) helpLabel.gameObject.SetActive(false);
        anim?.SetBool("Swimming", false);
        anim?.SetBool("Panic", false);
        anim?.Trigger("Cheer");
        GameManager.Instance.OnEvacuated();
    }

    void Drown()
    {
        if (state == State.Drowned) return;
        state = State.Drowned;
        CancelInvoke();
        agent.enabled = false;
        gameObject.tag = "Untagged";
        foreach (Collider c in GetComponentsInChildren<Collider>()) c.enabled = false;
        if (helpLabel != null) helpLabel.gameObject.SetActive(false);
        anim?.SetBool("Drowning", true);
        GameManager.Instance.OnEvacueeLost();
        Destroy(gameObject, 4f);                                              // destruction
    }
}
