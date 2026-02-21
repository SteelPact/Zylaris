using System.Collections.Generic;
using FishNet.Object;
using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerCamera : NetworkBehaviour
 // Assuming Player is your base class
{
    [System.Serializable]
    public class CameraProfile
    {
        public string profileName;
        [Tooltip("Local position of the camera relative to its container.")]
        public Vector3 localPosition;
        public float fieldOfView = 90f;
        [Tooltip("Scales mouse sensitivity. Use lower values for ADS.")]
        [Range(0.1f, 1f)] public float sensitivityMultiplier = 1f;
    }

    [Header("Core References")]
    [Tooltip("The root of the player that will rotate horizontally.")]
    public Transform playerBody;
    [Tooltip("The pivot point for the head (should be a child of playerBody).")]
    public Transform headPivot;
    [Tooltip("The actual Camera object (relative to headYawPivot).")]
    public Camera playerCamera;
    [Tooltip("The pivot for head-only horizontal movement (child of headPivot).")]
    public Transform headYawPivot;

    [Header("Look Settings")]
    public float baseSensitivity = 0.15f;
    public float maxPitchUp = 85f;
    public float maxPitchDown = 85f;
    [Tooltip("Smooths out mouse movements. Set to 0 for raw, snappy input.")]
    public float lookSmoothing = 15f;

    [Header("Tactical Free Look")]
    [Tooltip("Max angle the head can turn left/right without moving the body.")]
    public float maxFreeLookYaw = 80f;
    public float freeLookReturnSpeed = 10f;

    [Header("Camera Profiles (Angles/States)")]
    public float profileTransitionSpeed = 12f;
    public List<CameraProfile> cameraProfiles = new List<CameraProfile>();
    private int currentProfileIndex = 0;

    [Header("Input Actions")]
    public InputActionReference lookInput;       // Vector2 (Mouse Delta)
    public InputActionReference freeLookInput;   // Button (e.g., Left Alt)
    public InputActionReference cycleProfileInput; // Button (e.g., Mouse 4 or V)

    [Header("Recoil Settings")]
    public float recoilSnappiness = 10f;
    public float recoilReturnSpeed = 5f;
    private Vector2 targetRecoil;
    private Vector2 currentRecoil;
    
    // Internal state
    private float pitch = 0f;
    private float headYaw = 0f;
    private Vector2 currentLookDelta;
    private HealthManager healthManager;
    
    private void Start()
    {
        if (cameraProfiles.Count == 0)
        {
            cameraProfiles.Add(new CameraProfile { profileName = "Default Hipfire" });
        }
        healthManager = GetComponentInParent<HealthManager>();
    }

    // --- NEW: FISHNET START CLIENT ---
    public override void OnStartClient()
    {
        base.OnStartClient();

        // If I do NOT own this character, turn off its camera and stop reading inputs
        if (!base.IsOwner)
        {
            // Disable camera, AudioListener, and inputs for non-owners
            playerCamera.gameObject.SetActive(false);

            // Also disable AudioListener if it exists on the camera
            AudioListener listener = playerCamera.GetComponent<AudioListener>();
            if (listener != null) listener.enabled = false;
            
            // Disable input actions for non-owners
            lookInput?.action.Disable();
            freeLookInput?.action.Disable();
            cycleProfileInput?.action.Disable();
            
            this.enabled = false; 
            return;
        }

        // If I DO own it, lock my mouse
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    private void OnEnable()
    {
        // Safety check: Don't enable inputs if FishNet hasn't assigned ownership yet, 
        // or if we aren't the owner.
        if (!IsSpawned || !base.IsOwner) return; 

        lookInput?.action.Enable();
        freeLookInput?.action.Enable();
        cycleProfileInput?.action.Enable();
    }

    private void OnDisable()
    {
        lookInput?.action.Disable();
        freeLookInput?.action.Disable();
        cycleProfileInput?.action.Disable();
    }

    private void Update()
    {
        if (!base.IsOwner || Time.timeScale == 0f) return; // ONLY THE OWNER CAN DO THIS

        // If dead, we don't switch profiles or update camera profiles
        if (healthManager != null && healthManager.isDead.Value) return;

        HandleProfileSwitching();
        HandleCameraProfiles();
    }

    private void LateUpdate()
    {
        if (!base.IsOwner || Time.timeScale == 0f) return; // ONLY THE OWNER CAN DO THIS

        // If dead, we can't look around
        if (healthManager != null && healthManager.isDead.Value) return;

        HandleLook();
    }
    public void ApplyRecoil(float vertical, float horizontal)
    {
        targetRecoil += new Vector2(horizontal, -vertical); // -vertical pitches the camera up
    }

    private void HandleLook()
    {
        if (lookInput == null) return;

        // 1. Read and smooth input
        Vector2 targetLookDelta = lookInput.action.ReadValue<Vector2>();
        
        CameraProfile activeProfile = cameraProfiles[currentProfileIndex];
        targetLookDelta *= (baseSensitivity * activeProfile.sensitivityMultiplier);

        if (lookSmoothing > 0)
        {
            currentLookDelta = Vector2.Lerp(currentLookDelta, targetLookDelta, lookSmoothing * Time.deltaTime);
        }
        else
        {
            currentLookDelta = targetLookDelta;
        }

        // 2. Calculate Pitch (Up/Down)
        pitch -= currentLookDelta.y;
        pitch = Mathf.Clamp(pitch, -maxPitchUp, maxPitchDown);

        // 3. Handle Free Look (Left/Right)
        bool isFreeLooking = freeLookInput != null && freeLookInput.action.IsPressed();

        if (isFreeLooking)
        {
            headYaw += currentLookDelta.x;
            headYaw = Mathf.Clamp(headYaw, -maxFreeLookYaw, maxFreeLookYaw);
        }
        else
        {
            playerBody.Rotate(Vector3.up * currentLookDelta.x);

            if (Mathf.Abs(headYaw) > 0.1f)
            {
                headYaw = Mathf.Lerp(headYaw, 0f, freeLookReturnSpeed * Time.deltaTime);
            }
            else
            {
                headYaw = 0f;
            }
        }

        // 4. Handle Recoil Recovery
        currentRecoil = Vector2.Lerp(currentRecoil, targetRecoil, recoilSnappiness * Time.deltaTime);
        targetRecoil = Vector2.Lerp(targetRecoil, Vector2.zero, recoilReturnSpeed * Time.deltaTime);

        // 5. Apply Final Rotations (Decoupled!)
        // headPivot (PitchPivot) handles Up/Down and is parent to the Gun
        headPivot.localRotation = Quaternion.Euler(pitch + currentRecoil.y, 0f, 0f);

        // headYawPivot handles the extra free-look horizontal twist (child of headPivot)
        if (headYawPivot != null)
        {
            headYawPivot.localRotation = Quaternion.Euler(0f, headYaw + currentRecoil.x, 0f);
        }
    }

    private void HandleProfileSwitching()
    {
        if (cycleProfileInput != null && cycleProfileInput.action.WasPressedThisFrame())
        {
            currentProfileIndex++;
            if (currentProfileIndex >= cameraProfiles.Count)
            {
                currentProfileIndex = 0; 
            }
        }
    }

    private void HandleCameraProfiles()
    {
        // Notice we REMOVED the FOV changing here. 
        // We let the WeaponController handle FOV zooms so they don't fight.

        if (cameraProfiles.Count == 0 || playerCamera == null) return;

        CameraProfile targetProfile = cameraProfiles[currentProfileIndex];

        playerCamera.transform.localPosition = Vector3.Lerp(
            playerCamera.transform.localPosition, 
            targetProfile.localPosition, 
            profileTransitionSpeed * Time.deltaTime
        );
    }

    public void SetCameraProfile(int profileIndex)
    {
        if (profileIndex >= 0 && profileIndex < cameraProfiles.Count)
        {
            currentProfileIndex = profileIndex;
        }
    }

    /// <summary>
    /// Resets pitch and recoil to zero. Useful for respawning.
    /// </summary>
    public void ResetRecoil()
    {
        targetRecoil = Vector2.zero;
        currentRecoil = Vector2.zero;
        pitch = 0f;
        headYaw = 0f;
    }
}