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

    [Header("Rescue equipment")]
    public GameObject lifeJacketModel;
    public float lifeJacketScale = 0.65f;
    public bool wearingLifeJacket;
    public int spareLifeJackets;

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
    float xrVerticalVelocity;
    float pitch;
    Sandbag held;
    bool jumpRequested;

    // input actions
    InputActionMap map;
    InputAction move, look, jump, sprint, dive, fire, interact, toggleLifeJacket, toggleFlashlight, dropTool, help, restart, mute, menu;
    GameObject wornLifeJacket;
    FlashlightPickup flashlight;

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
        toggleLifeJacket = map.FindAction("ToggleLifeJacket", true);
        toggleFlashlight = map.FindAction("ToggleFlashlight", true);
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
        toggleLifeJacket.performed += OnToggleLifeJacket;
        toggleFlashlight.performed += OnToggleFlashlight;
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
        toggleLifeJacket.performed -= OnToggleLifeJacket;
        toggleFlashlight.performed -= OnToggleFlashlight;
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

                float surface = FloodManager.Instance != null ? FloodManager.Instance.waterY + 0.18f : 0f;
                float headY = cameraTransform != null ? cameraTransform.position.y : xrFeetY + 1.6f;

                if (wearingLifeJacket && FloodManager.Instance != null && headY < surface)
                {
                    xrVerticalVelocity = 0f;
                    float riseSpeed = Mathf.Clamp((surface - headY) * 2.5f, 0.35f, 1.6f);
                    xrCharacterController.Move(Vector3.up * riseSpeed * Time.fixedDeltaTime);
                }
                else if (swimming && FloodManager.Instance != null)
                {
                    float vy;
                    if (jump.IsPressed()) vy = 2.5f;
                    else if (dive.IsPressed()) vy = -2.5f;
                    else vy = -0.6f;
                    if (headY > surface && vy > 0f) vy = Mathf.Min(vy, (surface - headY) * 3f);
                    xrVerticalVelocity = vy;
                    xrCharacterController.Move(Vector3.up * vy * Time.fixedDeltaTime);
                }
                else
                {
                    if (grounded && xrVerticalVelocity < 0f) xrVerticalVelocity = -2f;
                    if (jumpRequested && grounded) xrVerticalVelocity = jumpSpeed;
                    xrVerticalVelocity += Physics.gravity.y * Time.fixedDeltaTime;
                    xrCharacterController.Move(Vector3.up * xrVerticalVelocity * Time.fixedDeltaTime);
                }
            }
            else if (wearingLifeJacket) ApplyLifeJacketBuoyancy();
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
            speed = swimSpeed + (wearingLifeJacket ? 0.5f : 0f);
            float headY = cameraTransform.position.y;
            float surface = FloodManager.Instance.waterY + 0.15f;
            float vy;

            if (wearingLifeJacket) vy = Mathf.Clamp((surface - headY) * 3f, -2f, 2f);
            else if (jump.IsPressed()) vy = 2.5f;                                    // swim up
            else if (dive.IsPressed()) vy = -2.5f;                                  // dive
            else vy = -0.6f;                                                        // slowly sinks

            if (headY > surface && vy > 0f) vy = Mathf.Min(vy, (surface - headY) * 3f); // stay near the surface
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

    void ApplyLifeJacketBuoyancy()
    {
        if (!wearingLifeJacket || FloodManager.Instance == null || cameraTransform == null) return;
        float surface = FloodManager.Instance.waterY + 0.18f;
        float headY = cameraTransform.position.y;
        if (headY >= surface) return;

        float riseSpeed = Mathf.Clamp((surface - headY) * 2.5f, 0.35f, 1.6f);
        if (xrCharacterController != null)
            xrCharacterController.Move(Vector3.up * riseSpeed * Time.fixedDeltaTime);
        else if (rb != null && !rb.isKinematic)
            rb.AddForce(Vector3.up * riseSpeed, ForceMode.Acceleration);
    }

    void UpdateOxygen()
    {
        bool headUnder = FloodManager.Instance != null && FloodManager.Instance.IsUnderwater(cameraTransform.position);
        if (headUnder)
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
            Evacuee ev = hit.collider.GetComponentInParent<Evacuee>();
            if (ev != null && ev.CanReceiveLifeJacket)
                prompt = (spareLifeJackets > 0 || wearingLifeJacket) ? "[F] Give life jacket" : "Needs a life jacket (check Emergency Locker)";
            else if (hit.collider.GetComponentInParent<Sandbag>() != null && held == null) prompt = "[F] Take a sandbag";
            else if (hit.collider.GetComponentInParent<LifeJacketPickup>() != null) prompt = "[F] Take and wear a life jacket";
            else if (hit.collider.GetComponentInParent<FlashlightPickup>() != null) prompt = "[F] Take the flashlight";
            else if (hit.collider.GetComponentInParent<AlarmButton>() != null) prompt = "[F] Sound the flood alarm";
            else
            {
                EmergencyLocker locker = hit.collider.GetComponentInParent<EmergencyLocker>();
                if (locker != null) prompt = locker.IsOpen ? "[F] Close emergency locker" : "[F] Open emergency locker";
            }
        }

        if (HUDController.Instance != null)
        {
            HUDController.Instance.SetPrompt(prompt);
            HUDController.Instance.SetTool(held != null ? "Sandbag   [LMB] place/throw at a burst pipe   [G] drop" : "");
            HUDController.Instance.SetRescueGear(spareLifeJackets, wearingLifeJacket, flashlight != null && flashlight.IsOn);
        }
    }

    void OnInteract(InputAction.CallbackContext ctx)
    {
        if (GameManager.Instance.gameOver || !RayHit(out RaycastHit hit)) return;

        Evacuee ev = hit.collider.GetComponentInParent<Evacuee>();
        if (ev != null && ev.CanReceiveLifeJacket)
        {
            if (spareLifeJackets > 0)
            {
                if (ev.GiveLifeJacket()) spareLifeJackets--;
            }
            else if (wearingLifeJacket)
            {
                if (ev.GiveLifeJacket())
                {
                    wearingLifeJacket = false;
                    if (wornLifeJacket != null) wornLifeJacket.SetActive(false);
                }
            }
            else GameManager.Instance.Say("Grab a life jacket from the Emergency Locker first!", 3f);
            return;
        }

        Sandbag bag = hit.collider.GetComponentInParent<Sandbag>();
        AlarmButton btn = hit.collider.GetComponentInParent<AlarmButton>();
        EmergencyLocker locker = hit.collider.GetComponentInParent<EmergencyLocker>();
        LifeJacketPickup jacket = hit.collider.GetComponentInParent<LifeJacketPickup>();
        FlashlightPickup light = hit.collider.GetComponentInParent<FlashlightPickup>();

        if (bag != null && held == null) { bag.PickUp(handPoint); held = bag; }
        else if (jacket != null) jacket.Collect(this);
        else if (light != null) light.Collect(this);
        else if (btn != null) btn.Press();
        else if (locker != null) locker.Toggle();
    }

    void OnJump(InputAction.CallbackContext ctx) { jumpRequested = true; }

    void OnDropTool(InputAction.CallbackContext ctx)
    {
        if (held == null) return;
        held.Drop();
        held = null;
    }

    public bool AcquireLifeJacket()
    {
        if (lifeJacketModel == null)
        {
            Debug.LogError("[PlayerController] No imported life-jacket model is assigned.");
            return false;
        }

        if (wearingLifeJacket)
        {
            spareLifeJackets++;
            GameManager.Instance.Say("Spare life jacket collected. Right-click to change your worn jacket.", 4f);
            return true;
        }

        if (wornLifeJacket == null)
        {
            Transform bodyParent = cameraTransform != null ? cameraTransform : transform;
            wornLifeJacket = new GameObject("Worn Life Jacket");
            wornLifeJacket.transform.SetParent(bodyParent, false);
            wornLifeJacket.transform.localPosition = new Vector3(0f, -0.48f, 0f);
            wornLifeJacket.transform.localRotation = Quaternion.identity;

            GameObject visual = Instantiate(lifeJacketModel, wornLifeJacket.transform);
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;
            foreach (Collider itemCollider in visual.GetComponentsInChildren<Collider>())
                itemCollider.enabled = false;

            Renderer[] renderers = visual.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length > 0)
            {
                Bounds b = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
                float maxDim = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
                if (maxDim > 0.001f)
                {
                    float fit = (0.42f * lifeJacketScale) / maxDim;
                    visual.transform.localScale *= fit;
                    b = renderers[0].bounds;
                    for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
                    visual.transform.localPosition -= wornLifeJacket.transform.InverseTransformPoint(b.center);
                }
            }
        }
        else wornLifeJacket.SetActive(true);

        wearingLifeJacket = true;
        GameManager.Instance.Say("Life jacket equipped. It will help keep your head above the flood.", 4f);
        return true;
    }

    public bool EquipFlashlight(FlashlightPickup item)
    {
        if (flashlight != null && flashlight != item)
        {
            GameManager.Instance.Say("You already have the flashlight.", 3f);
            return false;
        }
        flashlight = item;
        return true;
    }

    public void RegisterFlashlight(FlashlightPickup item)
    {
        if (flashlight == null) flashlight = item;
    }

    void OnToggleLifeJacket(InputAction.CallbackContext ctx)
    {
        if (GameManager.Instance.gameOver) return;
        if (wearingLifeJacket)
        {
            wearingLifeJacket = false;
            spareLifeJackets++;
            if (wornLifeJacket != null) wornLifeJacket.SetActive(false);
        }
        else if (spareLifeJackets > 0 && wornLifeJacket != null)
        {
            wearingLifeJacket = true;
            spareLifeJackets--;
            wornLifeJacket.SetActive(true);
        }
    }

    void OnToggleFlashlight(InputAction.CallbackContext ctx)
    {
        if (GameManager.Instance.gameOver || flashlight == null) return;
        flashlight.SetOn(!flashlight.IsOn);
    }

    // ---------------------------------------------------------------- game keys

    void OnHelp(InputAction.CallbackContext ctx) { if (HUDController.Instance != null) HUDController.Instance.ToggleHelp(); }
    void OnRestart(InputAction.CallbackContext ctx) { GameManager.Instance.Restart(); }
    void OnMute(InputAction.CallbackContext ctx) { AudioListener.volume = AudioListener.volume > 0f ? 0f : PlayerPrefs.GetFloat("volume", 1f); }
    void OnMenu(InputAction.CallbackContext ctx) { GameManager.Instance.GoToMenu(); }
}
