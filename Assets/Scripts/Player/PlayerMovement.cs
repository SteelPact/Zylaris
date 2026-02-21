using FishNet.Object;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(CharacterController))]
public class PlayerMovement : NetworkBehaviour // Inheriting from your base Player class
{
    [Header("Speed & Inertia")]
    public float walkSpeed = 2.5f;
    public float sprintSpeed = 5.5f;
    public float crouchSpeed = 1.2f;
    [Tooltip("How quickly the player reaches target speed.")]
    public float acceleration = 15f;
    [Tooltip("How quickly the player stops when releasing input.")]
    public float deceleration = 25f;
    [Tooltip("Friction applied when moving against current momentum.")]
    public float directionalFriction = 30f;

    [Header("Air Dynamics (Strict Realism)")]
    public float gravity = -18f;
    public float jumpHeight = 1.0f;
    [Tooltip("Set to 0 for realistic 'no air-strafing'.")]
    [Range(0f, 1f)] public float airControl = 0f;
    public float airDrag = 1f;

    [Header("Stance & Crouching")]
    public float standingHeight = 1.8f;
    public float crouchHeight = 0.9f;
    public float stanceTransitionSpeed = 8f;

    [Header("Physical Leaning")]
    [Tooltip("Assign an upper body bone or a pivot transform to physically lean the model.")]
    public Transform leanPivot;
    public float maxLeanAngle = 25f;
    public float maxLeanOffset = 0.4f;
    public float leanSpeed = 12f;
    public float leanReturnSpeed = 15f;

    [Header("Input Actions")]
    public InputActionReference moveInput;
    public InputActionReference jumpInput;
    public InputActionReference sprintInput;
    public InputActionReference crouchInput;
    public InputActionReference leanInput; // 1D Axis (-1 to 1)

    private CharacterController controller;
    
    // Physics tracking
    private Vector3 horizontalVelocity;
    private float verticalVelocity;
    private bool isGrounded;
    private bool isCrouching;

    // Lean tracking
    private float currentLeanAngle;
    private float currentLeanOffset;
    private float targetHeight;
    private HealthManager healthManager;

    void Start()
    {
        controller = GetComponent<CharacterController>();
        targetHeight = standingHeight;
        healthManager = GetComponentInParent<HealthManager>();
    }

    private void OnEnable()
    {
        // Don't enable inputs until FishNet has assigned ownership
        if (!IsSpawned || !base.IsOwner) return;

        moveInput?.action.Enable();
        jumpInput?.action.Enable();
        sprintInput?.action.Enable();
        crouchInput?.action.Enable();
        leanInput?.action.Enable();
    }

    private void OnDisable()
    {
        moveInput?.action.Disable();
        jumpInput?.action.Disable();
        sprintInput?.action.Disable();
        crouchInput?.action.Disable();
        leanInput?.action.Disable();
    }

    public override void OnStartClient()
    {
        base.OnStartClient();
        if (!base.IsOwner)
        {
            // If we don't own this character, turn off its CharacterController so 
            // the FishNet NetworkTransform can move it smoothly without physics interference.
            GetComponent<CharacterController>().enabled = false;
            this.enabled = false;
        }
    }

    void Update()
    {
        if (!base.IsOwner) return; // Only process movement inputs if this is OUR player

        // If dead, we cannot move
        if (healthManager != null && healthManager.isDead.Value) return;

        HandleStance();
        HandleLeaning();
        HandleMovementPhysics();
    }

    private void HandleMovementPhysics()
    {
        // SAFETY: Don't move or fall if the map isn't built yet
        if (MasterCQBGenerator.Instance != null && !MasterCQBGenerator.Instance.IsMapReady)
        {
            verticalVelocity = 0f;
            return;
        }

        isGrounded = controller.isGrounded;

        if (isGrounded && verticalVelocity < 0)
        {
            verticalVelocity = -2f; // Keep planted on slopes
        }

        // 1. Read Input
        Vector2 input = moveInput != null ? moveInput.action.ReadValue<Vector2>() : Vector2.zero;
        
        // Prevent sprinting while crouching or moving backwards/strafing heavily
        bool attemptSprint = sprintInput != null && sprintInput.action.IsPressed();
        bool canSprint = attemptSprint && !isCrouching && input.y > 0.5f;

        float targetSpeed = isCrouching ? crouchSpeed : (canSprint ? sprintSpeed : walkSpeed);
        if (input.magnitude == 0) targetSpeed = 0f;

        // 2. Calculate Target Horizontal Velocity based on player rotation
        Vector3 inputDirection = (transform.right * input.x + transform.forward * input.y).normalized;
        Vector3 targetVelocity = inputDirection * targetSpeed;

        // 3. Apply Inertia and Momentum (Ground vs Air)
        if (isGrounded)
        {
            if (input.magnitude > 0)
            {
                // Moving: Are we changing direction? Apply extra friction if turning sharply.
                float dot = Vector3.Dot(horizontalVelocity.normalized, inputDirection);
                float currentAccel = dot < 0 ? directionalFriction : acceleration;
                
                horizontalVelocity = Vector3.Lerp(horizontalVelocity, targetVelocity, currentAccel * Time.deltaTime);
            }
            else
            {
                // Stopping: Apply deceleration
                horizontalVelocity = Vector3.Lerp(horizontalVelocity, Vector3.zero, deceleration * Time.deltaTime);
            }
        }
        else
        {
            // Mid-air: Restrict input changes heavily based on airControl variable
            Vector3 airTarget = Vector3.Lerp(horizontalVelocity, targetVelocity, airControl);
            horizontalVelocity = Vector3.Lerp(horizontalVelocity, airTarget, acceleration * Time.deltaTime);
            
            // Apply air drag so you don't float forever
            horizontalVelocity = Vector3.Lerp(horizontalVelocity, Vector3.zero, airDrag * Time.deltaTime);
        }

        // 4. Handle Jumping
        if (jumpInput != null && jumpInput.action.WasPressedThisFrame() && isGrounded && !isCrouching)
        {
            verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
        }

        // 5. Apply Gravity
        verticalVelocity += gravity * Time.deltaTime;

        // 6. Move Character
        Vector3 finalVelocity = horizontalVelocity + (Vector3.up * verticalVelocity);
        controller.Move(finalVelocity * Time.deltaTime);
    }

    private void HandleStance()
    {
        if (crouchInput != null && crouchInput.action.WasPressedThisFrame())
        {
            isCrouching = !isCrouching;
        }

        targetHeight = isCrouching ? crouchHeight : standingHeight;
        
        if (Mathf.Abs(controller.height - targetHeight) > 0.01f)
        {
            controller.height = Mathf.Lerp(controller.height, targetHeight, stanceTransitionSpeed * Time.deltaTime);
            controller.center = Vector3.down * (standingHeight - controller.height) / 2.0f;
        }
    }

    private void HandleLeaning()
    {
        if (leanPivot == null || leanInput == null) return;

        float leanVal = leanInput.action.ReadValue<float>(); // -1 (Left), 0 (Center), 1 (Right)

        // Determine if we are leaning in or returning to center to apply different speeds
        float activeSpeed = (leanVal != 0) ? leanSpeed : leanReturnSpeed;

        float targetAngle = leanVal * -maxLeanAngle;
        float targetOffset = leanVal * maxLeanOffset;

        currentLeanAngle = Mathf.Lerp(currentLeanAngle, targetAngle, activeSpeed * Time.deltaTime);
        currentLeanOffset = Mathf.Lerp(currentLeanOffset, targetOffset, activeSpeed * Time.deltaTime);

        // Apply physical transformation to the lean pivot
        leanPivot.localRotation = Quaternion.Euler(0f, 0f, currentLeanAngle);
        leanPivot.localPosition = new Vector3(currentLeanOffset, leanPivot.localPosition.y, leanPivot.localPosition.z);
    }
}