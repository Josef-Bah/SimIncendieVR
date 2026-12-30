using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;

/// <summary>
/// First person player. Inputs come from the new Input System (FloodControls.inputactions):
/// the script subscribes to the Actions instead of asking "is key X pressed?".
/// Physics is applied in FixedUpdate with AddForce.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class PlayerController : MonoBehaviour
{
    [Header("Input")]
    public InputActionAsset actions;            // FloodControls.inputactions

    [Header("Movement")]
    public float moveSpeed = 5f;
    public float sprintMultiplier = 1.5f;
    public float swimSpeed = 2.6f;
    public float jumpSpeed = 6.5f;
    public float mouseSensitivity = 1.5f;
    public float interactRange = 3.2f;
    public Transform cameraTransform;
    public Transform handPoint;
    [Tooltip("Use the XR Origin and tracked headset for movement and look instead of this legacy first-person controller.")]
    public bool xrMode;

    [Header("Water")]
    public float swimDepth = 1.1f;          // water above the feet at which you have to swim
    public float maxOxygen = 100f;
    public float oxygenDrain = 9f;          // per second with the head under water
    public float oxygenRecover = 30f;
    public float drownDamage = 14f;

    [Header("Lifebuoy")]
    public GameObject lifebuoyPrefab;
    public GameObject wornRing;             // visual ring around the body
    public float lifebuoyThrowSpeed = 16f;
    public int lifebuoys;
    public bool wearingLifebuoy;

    [Header("State (read-only)")]
    public float oxygen = 100f;
    public float depth;
    public bool swimming;
    public bool grounded;

    Rigidbody rb;
    Collider col;
    CharacterController xrCharacterController;
    ContinuousMoveProvider xrMoveProvider;
    float xrWalkMoveSpeed;
    float pitch;
    Sandbag held;
    bool jumpRequested;

    // input actions
    InputActionMap map;
    InputAction move, look, jump, sprint, dive, fire, interact, throwBuoy, wearBuoy, dropTool, help, restart, mute, menu;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        xrCharacterController = xrMode ? GetComponentInParent<CharacterController>() : null;
        xrMoveProvider = xrMode ? transform.root.GetComponentInChildren<ContinuousMoveProvider>(true) : null;
        if (xrMoveProvider != null) xrWalkMoveSpeed = xrMoveProvider.moveSpeed;
        col = xrMode && xrCharacterController != null ? xrCharacterController : GetComponent<Collider>();
        map = actions.FindActionMap("Player", true);
        move = map.FindAction("Move", true);
        look = map.FindAction("Look", true);
        jump = map.FindAction("Jump", true);
        sprint = map.FindAction("Sprint", true);
        dive = map.FindAction("Dive", true);
        fire = map.FindAction("Fire", true);
        interact = map.FindAction("Interact", true);
        throwBuoy = map.FindAction("ThrowLifebuoy", true);
        wearBuoy = map.FindAction("WearLifebuoy", true);
        dropTool = map.FindAction("DropTool", true);
        help = map.FindAction("ToggleHelp", true);
        restart = map.FindAction("Restart", true);
        mute = map.FindAction("Mute", true);
        menu = map.FindAction("Menu", true);
    }

    void OnEnable()
    {
        map.Enable();
        jump.performed += OnJump;
        interact.performed += OnInteract;
        throwBuoy.performed += OnThrowBuoy;
        wearBuoy.performed += OnWearBuoy;
        dropTool.performed += OnDropTool;
        help.performed += OnHelp;
        restart.performed += OnRestart;
        mute.performed += OnMute;
        menu.performed += OnMenu;
    }

    void OnDisable()
    {
        jump.performed -= OnJump;
        interact.performed -= OnInteract;
        throwBuoy.performed -= OnThrowBuoy;
        wearBuoy.performed -= OnWearBuoy;
        dropTool.performed -= OnDropTool;
        help.performed -= OnHelp;
        restart.performed -= OnRestart;
        mute.performed -= OnMute;
        menu.performed -= OnMenu;
        map.Disable();
    }

    void Start()
    {
        rb.freezeRotation = true;
        oxygen = maxOxygen;
        mouseSensitivity = PlayerPrefs.GetFloat("mouseSensitivity", mouseSensitivity);   // set in the Options menu
        if (!xrMode) Cursor.lockState = CursorLockMode.Locked;
        if (wornRing != null) wornRing.SetActive(false);
    }

    // ---------------------------------------------------------------- Update: look, prompts, oxygen

    void Update()
    {
        if (xrMode && xrMoveProvider == null)
        {
            xrMoveProvider = transform.root.GetComponentInChildren<ContinuousMoveProvider>(true);
            if (xrMoveProvider != null) xrWalkMoveSpeed = xrMoveProvider.moveSpeed;
        }

        if (xrMode && xrMoveProvider != null)
        {
            var keyboard = Keyboard.current;
            bool keyboardSprint = keyboard != null && keyboard.leftShiftKey.isPressed;
            xrMoveProvider.moveSpeed = xrWalkMoveSpeed * (keyboardSprint ? sprintMultiplier : 1f);
        }

        if (GameManager.Instance.gameOver) return;

        if (!xrMode)
        {
            Vector2 lookDelta = look.ReadValue<Vector2>() * mouseSensitivity;
            transform.Rotate(0f, lookDelta.x, 0f);
            pitch = Mathf.Clamp(pitch - lookDelta.y, -80f, 80f);
            cameraTransform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        }

        UpdatePrompt();
        if (held != null && fire.WasPressedThisFrame())
        {
            Sandbag bag = held;
            held = null;
            bag.Drop((cameraTransform.forward + Vector3.up * 0.08f).normalized * 8f);
        }
        UpdateOxygen();
    }

    // ---------------------------------------------------------------- FixedUpdate: physics

    void FixedUpdate()
    {
        if (xrMode)
        {
            // Keyboard movement for Editor/Desktop testing uses the same CharacterController
            // as XR locomotion, so it cannot move the camera through scene colliders.
            if (xrCharacterController != null && Keyboard.current != null)
            {
                var keyboard = Keyboard.current;
                float horizontal = (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed ? 1f : 0f)
                    - (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed ? 1f : 0f);
                float vertical = (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed ? 1f : 0f)
                    - (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed ? 1f : 0f);
                Vector2 keyboardInput = Vector2.ClampMagnitude(new Vector2(horizontal, vertical), 1f);
                if (keyboardInput.sqrMagnitude > 0f)
                {
                    float yaw = cameraTransform != null ? cameraTransform.eulerAngles.y : transform.root.eulerAngles.y;
                    Vector3 direction = Quaternion.Euler(0f, yaw, 0f) * new Vector3(keyboardInput.x, 0f, keyboardInput.y);
                    float keyboardSpeed = xrMoveProvider != null ? xrMoveProvider.moveSpeed : moveSpeed;
                    xrCharacterController.Move(direction * keyboardSpeed * Time.fixedDeltaTime);
                }
            }

            if (xrCharacterController != null)
            {
                float xrFeetY = xrCharacterController.bounds.min.y;
                depth = FloodManager.Instance != null ? FloodManager.Instance.GetDepth(xrFeetY) : 0f;
                swimming = depth > swimDepth;
                grounded = xrCharacterController.isGrounded;
            }
            jumpRequested = false;
            return;
        }

        if (GameManager.Instance.gameOver)
        {
            rb.AddForce(new Vector3(-rb.linearVelocity.x, 0f, -rb.linearVelocity.z), ForceMode.VelocityChange);   // stop
            return;
        }

        float feetY = col.bounds.min.y;
        depth = FloodManager.Instance != null ? FloodManager.Instance.GetDepth(feetY) : 0f;
        swimming = depth > swimDepth;
        grounded = Physics.Raycast(col.bounds.center, Vector3.down, col.bounds.extents.y + 0.15f, ~0, QueryTriggerInteraction.Ignore);

        rb.useGravity = !swimming;
        Vector2 input = move.ReadValue<Vector2>();
        Vector3 wish = transform.TransformDirection(new Vector3(input.x, 0f, input.y));
        if (wish.sqrMagnitude > 1f) wish.Normalize();
        float speed;

        if (swimming)
        {
            speed = swimSpeed + (wearingLifebuoy ? 0.5f : 0f);
            float headY = cameraTransform.position.y;
            float surface = FloodManager.Instance.waterY + 0.15f;
            float vy;

            if (jump.IsPressed()) vy = 2.5f;                                         // swim up
            else if (dive.IsPressed() && !wearingLifebuoy) vy = -2.5f;               // dive
            else vy = wearingLifebuoy ? Mathf.Clamp((surface - headY) * 3f, -2f, 2f) : -0.6f;   // ring floats, otherwise slowly sinks

            if (headY > surface && vy > 0f) vy = Mathf.Min(vy, (surface - headY) * 3f);       // can not fly out of the water
            rb.AddForce(Vector3.up * (vy - rb.linearVelocity.y), ForceMode.VelocityChange);
        }
        else
        {
            float wade = 1f - 0.5f * Mathf.Clamp01(depth / swimDepth);          // water slows you down
            bool run = sprint.IsPressed() && depth < 0.5f;
            speed = moveSpeed * wade * (run ? sprintMultiplier : 1f);

            if (jumpRequested && grounded)
            {
                float v = jumpSpeed * (1f - 0.4f * Mathf.Clamp01(depth / swimDepth));
                rb.AddForce(Vector3.up * v * rb.mass, ForceMode.Impulse);        // jump = instantaneous push
            }
        }
        jumpRequested = false;

        // accelerate towards the wanted horizontal velocity
        Vector3 wanted = wish * speed;
        Vector3 delta = new Vector3(wanted.x - rb.linearVelocity.x, 0f, wanted.z - rb.linearVelocity.z);
        rb.AddForce(delta, ForceMode.VelocityChange);
    }

    void UpdateOxygen()
    {
        bool headUnder = FloodManager.Instance != null && FloodManager.Instance.IsUnderwater(cameraTransform.position);
        if (headUnder && !wearingLifebuoy)
        {
            oxygen -= oxygenDrain * Time.deltaTime;
            if (oxygen <= 0f)
            {
                oxygen = 0f;
                GameManager.Instance.DamagePlayer(drownDamage * Time.deltaTime, "You ran out of air and drowned.");
            }
        }
        else oxygen = Mathf.Min(maxOxygen, oxygen + oxygenRecover * Time.deltaTime);
    }

    // ---------------------------------------------------------------- interaction

    bool RayHit(out RaycastHit hit)
    {
        Ray ray = new Ray(cameraTransform.position, cameraTransform.forward);
        return Physics.Raycast(ray, out hit, interactRange, ~0, QueryTriggerInteraction.Ignore);
    }

    void UpdatePrompt()
    {
        string prompt = "";
        if (RayHit(out RaycastHit hit))
        {
            if (hit.collider.GetComponentInParent<Sandbag>() != null && held == null) prompt = "[E] Take a sandbag";
            else if (hit.collider.GetComponentInParent<AlarmButton>() != null) prompt = "[E] Sound the flood alarm";
            else if (hit.collider.GetComponentInParent<LifebuoyPickup>() != null) prompt = "[E] Take the lifebuoy";
        }

        if (HUDController.Instance != null)
        {
            HUDController.Instance.SetPrompt(prompt);
            HUDController.Instance.SetTool(held != null ? "Sandbag   [LMB] place/throw at a burst pipe   [G] drop" : "");
            HUDController.Instance.SetLifebuoys(lifebuoys, wearingLifebuoy);
        }
    }

    void OnInteract(InputAction.CallbackContext ctx)
    {
        if (GameManager.Instance.gameOver || !RayHit(out RaycastHit hit)) return;

        Sandbag bag = hit.collider.GetComponentInParent<Sandbag>();
        AlarmButton btn = hit.collider.GetComponentInParent<AlarmButton>();
        LifebuoyPickup ring = hit.collider.GetComponentInParent<LifebuoyPickup>();

        if (bag != null && held == null) { bag.PickUp(handPoint); held = bag; }
        else if (btn != null) btn.Press();
        else if (ring != null) ring.Collect(this);
    }

    void OnJump(InputAction.CallbackContext ctx) { jumpRequested = true; }

    void OnDropTool(InputAction.CallbackContext ctx)
    {
        if (held == null) return;
        held.Drop();
        held = null;
    }

    // ---------------------------------------------------------------- lifebuoys

    public void AddLifebuoy(int n)
    {
        lifebuoys += n;
        GameManager.Instance.Say("Lifebuoy: [RMB] throw to someone in the water, [F] put it on yourself.", 4f);
    }

    // [F]: put the lifebuoy on (you float and can not drown) or take it off
    void OnWearBuoy(InputAction.CallbackContext ctx)
    {
        if (GameManager.Instance.gameOver) return;
        if (wearingLifebuoy) { wearingLifebuoy = false; lifebuoys++; }
        else if (lifebuoys > 0) { wearingLifebuoy = true; lifebuoys--; }
        if (wornRing != null) wornRing.SetActive(wearingLifebuoy);
    }

    // [RMB]: throw it
    void OnThrowBuoy(InputAction.CallbackContext ctx)
    {
        if (GameManager.Instance.gameOver || lifebuoys <= 0 || lifebuoyPrefab == null) return;
        ThrowLifebuoy();
    }

    void ThrowLifebuoy()
    {
        Vector3 origin = cameraTransform.position + cameraTransform.forward * 0.8f;
        Vector3 dir = cameraTransform.forward;

        // soft aim assist: if somebody who needs help is in front of you, aim at their chest
        RaycastHit[] hits = Physics.SphereCastAll(cameraTransform.position, 1.2f, cameraTransform.forward, 14f, ~0, QueryTriggerInteraction.Ignore);
        float bestDist = float.MaxValue;
        foreach (RaycastHit h in hits)
        {
            Evacuee ev = h.collider.GetComponentInParent<Evacuee>();
            if (ev == null || ev.state == Evacuee.State.Safe || ev.state == Evacuee.State.Drowned) continue;
            if (h.distance < bestDist)
            {
                bestDist = h.distance;
                dir = (ev.transform.position + Vector3.up * 0.9f - origin).normalized;
            }
        }

        GameObject buoy = Instantiate(lifebuoyPrefab, origin, Quaternion.LookRotation(dir));       // instantiation
        Collider bc = buoy.GetComponent<Collider>();
        if (bc != null) foreach (Collider c in GetComponentsInChildren<Collider>()) Physics.IgnoreCollision(bc, c);
        buoy.GetComponent<Rigidbody>().AddForce((dir + Vector3.up * 0.1f) * lifebuoyThrowSpeed, ForceMode.VelocityChange);
        lifebuoys--;
    }

    // ---------------------------------------------------------------- game keys

    void OnHelp(InputAction.CallbackContext ctx) { if (HUDController.Instance != null) HUDController.Instance.ToggleHelp(); }
    void OnRestart(InputAction.CallbackContext ctx) { GameManager.Instance.Restart(); }
    void OnMute(InputAction.CallbackContext ctx) { AudioListener.volume = AudioListener.volume > 0f ? 0f : PlayerPrefs.GetFloat("volume", 1f); }
    void OnMenu(InputAction.CallbackContext ctx) { GameManager.Instance.GoToMenu(); }
}
