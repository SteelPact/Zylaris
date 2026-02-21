using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using FishNet.Object;

public class WeaponController : NetworkBehaviour
{
    [Header("Inventory Setup")]
    public Transform weaponHolder;
    public Camera mainCamera; // Drag your actual Camera component here
    public int maxWeapons = 2; 
    
    [Header("Realism Settings")]
    public float swapDelay = 0.65f;
    public float dropForce = 5f;

    [Header("Current Loadout")]
    public List<GameObject> equippedWeapons = new List<GameObject>();
    public TacticalFirearm currentWeapon; 
    private int currentWeaponIndex = 0;
    private bool isSwapping = false;

    [Header("Inventory Inputs")]
    public InputActionReference scrollInput;     
    public InputActionReference dropInput;       
    public InputActionReference slot1Input;      
    public InputActionReference slot2Input;      

    [Header("Weapon Inputs")]
    public InputActionReference fireInput;
    public InputActionReference aimInput;
    public InputActionReference reloadInput;
    public InputActionReference lookInput;
    public InputActionReference moveInput;
    public InputActionReference toggleFireModeInput;
    public InputActionReference cycleZeroUpInput;
    public InputActionReference cycleZeroDownInput;

    [Header("FOV & Visual Recoil")]
    public float baseFOV = 60f;
    public float fovTransitionSpeed = 10f;
    public float recoilSnappiness = 15f;
    public float recoilReturnSpeed = 7f;
    [Tooltip("How aggressively the gun kicks back into the camera.")]
    public float visualGunKickMultiplier = 2.5f; 
    
    private Vector2 targetRecoil;
    private Vector2 currentRecoil;

    [Header("Sway & Bob Settings")]
    public float aimSpeed = 15f;
    public float swayMultiplier = 0.5f;
    public float maxSwayAmount = 4f;
    public float swaySmoothness = 10f;
    public float swayAimMultiplier = 0.1f;
    public float bobSpeed = 10f;
    public float bobAmount = 0.05f;
    public float bobAimMultiplier = 0.2f;

    private Quaternion initialHolderRotation;
    private float bobTimer = 0f;
    private bool isAiming;
    private HealthManager healthManager;

    public override void OnStartClient()
    {
        base.OnStartClient();

        // Only the owner should run weapon logic and inputs
        if (!base.IsClientStarted)
        {
            // Disable all input actions for non-owners
            DisableAllInputs();
            this.enabled = false;
            return;
        }
    }

    private void Start()
    {
        initialHolderRotation = weaponHolder.localRotation;
        
        if (mainCamera != null) baseFOV = mainCamera.fieldOfView;
        if (baseFOV == 0f) baseFOV = 60f; // Failsafe
        
        healthManager = GetComponentInParent<HealthManager>();

        // Only the owner should lock the cursor
        if (IsSpawned && base.IsClientStarted)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        foreach (Transform child in weaponHolder)
        {
            if (equippedWeapons.Count < maxWeapons)
            {
                equippedWeapons.Add(child.gameObject);
                child.gameObject.SetActive(false); 
            }
        }

        if (equippedWeapons.Count > 0) EquipWeapon(0); 
    }

    private void OnEnable()
    {
        // Safety check: Don't enable inputs if FishNet hasn't assigned ownership yet
        if (!IsSpawned || !base.IsOwner) return;

        scrollInput?.action.Enable(); dropInput?.action.Enable(); 
        slot1Input?.action.Enable(); slot2Input?.action.Enable();
        fireInput?.action.Enable(); aimInput?.action.Enable(); reloadInput?.action.Enable();
        lookInput?.action.Enable(); moveInput?.action.Enable(); toggleFireModeInput?.action.Enable();
        cycleZeroUpInput?.action.Enable(); cycleZeroDownInput?.action.Enable();
    }

    private void OnDisable()
    {
        DisableAllInputs();
    }

    private void DisableAllInputs()
    {
        scrollInput?.action.Disable(); dropInput?.action.Disable(); 
        slot1Input?.action.Disable(); slot2Input?.action.Disable();
        fireInput?.action.Disable(); aimInput?.action.Disable(); reloadInput?.action.Disable();
        lookInput?.action.Disable(); moveInput?.action.Disable(); toggleFireModeInput?.action.Disable();
        cycleZeroUpInput?.action.Disable(); cycleZeroDownInput?.action.Disable();
    }

    private void Update()
    {
        if (!base.IsOwner) return; // ONLY THE OWNER CAN CONTROL WEAPONS
        if (Time.timeScale == 0f) return; // Do nothing while paused
        
        // If dead, we can't do anything with weapons
        if (healthManager != null && healthManager.isDead.Value)
        {
            isAiming = false;
            HandleWeaponMotion(); // Still update motion to return to hip position smoothly
            return;
        }

        HandleInventoryInputs();
        
        if (!isSwapping && currentWeapon != null) HandleWeaponInputs();
        else isAiming = false; 

        HandleWeaponMotion();
        HandleGunRecoil();
    }

    private void HandleInventoryInputs()
    {
        if (isSwapping || equippedWeapons.Count == 0) return;

        if (scrollInput != null && equippedWeapons.Count > 1)
        {
            Vector2 scrollDelta = scrollInput.action.ReadValue<Vector2>();
            if (scrollDelta.y > 0) StartCoroutine(SwapRoutine((currentWeaponIndex + 1) % equippedWeapons.Count));
            else if (scrollDelta.y < 0) StartCoroutine(SwapRoutine((currentWeaponIndex - 1 + equippedWeapons.Count) % equippedWeapons.Count));
        }

        if (slot1Input != null && slot1Input.action.WasPressedThisFrame() && equippedWeapons.Count > 0 && currentWeaponIndex != 0) StartCoroutine(SwapRoutine(0));
        if (slot2Input != null && slot2Input.action.WasPressedThisFrame() && equippedWeapons.Count > 1 && currentWeaponIndex != 1) StartCoroutine(SwapRoutine(1));
        if (dropInput != null && dropInput.action.WasPressedThisFrame() && currentWeapon != null) DropCurrentWeapon();
    }

    private IEnumerator SwapRoutine(int newIndex)
    {
        isSwapping = true;
        currentWeapon = null; 

        if (equippedWeapons.Count > 0 && equippedWeapons[currentWeaponIndex] != null) equippedWeapons[currentWeaponIndex].SetActive(false);

        yield return new WaitForSeconds(swapDelay);

        EquipWeapon(newIndex);
        isSwapping = false;
    }

    private void EquipWeapon(int index)
    {
        if (equippedWeapons.Count == 0) return;

        for (int i = 0; i < equippedWeapons.Count; i++)
        {
            if (equippedWeapons[i] != null) equippedWeapons[i].SetActive(false);
        }

        equippedWeapons[index].SetActive(true);
        currentWeaponIndex = index;
        currentWeapon = equippedWeapons[index].GetComponent<TacticalFirearm>();
    }

    private void DropCurrentWeapon()
    {
        GameObject weaponToDrop = equippedWeapons[currentWeaponIndex];
        weaponToDrop.transform.SetParent(null);
        
        Rigidbody rb = weaponToDrop.GetComponent<Rigidbody>();
        if (rb == null) rb = weaponToDrop.AddComponent<Rigidbody>();
        rb.isKinematic = false;
        
        Collider coll = weaponToDrop.GetComponent<Collider>();
        if (coll != null) coll.enabled = true;

        if (mainCamera != null) rb.AddForce(mainCamera.transform.forward * dropForce, ForceMode.Impulse);
        rb.AddTorque(Random.insideUnitSphere * dropForce);

        equippedWeapons.RemoveAt(currentWeaponIndex);
        currentWeapon = null;

        if (equippedWeapons.Count > 0)
        {
            currentWeaponIndex = Mathf.Clamp(currentWeaponIndex, 0, equippedWeapons.Count - 1);
            EquipWeapon(currentWeaponIndex);
        }
    }

    public bool PickUpWeapon(GameObject newWeapon)
    {
        if (equippedWeapons.Count >= maxWeapons) return false;

        Rigidbody rb = newWeapon.GetComponent<Rigidbody>();
        if (rb != null) rb.isKinematic = true;
        Collider coll = newWeapon.GetComponent<Collider>();
        if (coll != null) coll.enabled = false;

        newWeapon.transform.SetParent(weaponHolder);
        newWeapon.transform.localPosition = Vector3.zero;
        newWeapon.transform.localRotation = Quaternion.identity;

        equippedWeapons.Add(newWeapon);
        StartCoroutine(SwapRoutine(equippedWeapons.Count - 1));

        return true;
    }

    private void HandleWeaponInputs()
    {
        isAiming = aimInput != null && aimInput.action.IsPressed();

        if (fireInput != null)
        {
            if (currentWeapon.currentFireMode == TacticalFirearm.FireMode.Auto && fireInput.action.IsPressed()) TryFireWeapon();
            else if (currentWeapon.currentFireMode == TacticalFirearm.FireMode.Semi && fireInput.action.WasPressedThisFrame()) TryFireWeapon();
        }

        if (reloadInput != null && reloadInput.action.WasPressedThisFrame()) currentWeapon.TryReload();
        if (toggleFireModeInput != null && toggleFireModeInput.action.WasPressedThisFrame()) currentWeapon.ToggleFireMode();
        if (cycleZeroUpInput != null && cycleZeroUpInput.action.WasPressedThisFrame()) currentWeapon.CycleZeroing(1);
        if (cycleZeroDownInput != null && cycleZeroDownInput.action.WasPressedThisFrame()) currentWeapon.CycleZeroing(-1);
    }

    private void TryFireWeapon()
    {
        // Failsafe 1: Is there actually a weapon equipped?
        if (currentWeapon == null)
        {
            Debug.LogError("[CONTROLLER FAILED] No weapon is currently equipped!");
            return;
        }

        // Failsafe 2: Do we have a camera?
        if (mainCamera == null) 
        {
            mainCamera = Camera.main; // Tries to find a camera with the "MainCamera" tag
            
            if (mainCamera == null) 
            {
                Debug.LogError("[CONTROLLER FAILED] mainCamera is NULL! Click your camera in the hierarchy and make sure its Tag is set to 'MainCamera'.");
                return;
            }
        }

        // Try to fire!
        if (currentWeapon.Fire(mainCamera.transform))
        {
            float hRecoil = Random.Range(-currentWeapon.currentStats.horizontalVariability, currentWeapon.currentStats.horizontalVariability);
            float vRecoil = currentWeapon.currentStats.verticalKick;

            targetRecoil += new Vector2(hRecoil, -vRecoil);

            PlayerCamera pCam = GetComponent<PlayerCamera>();
            if (pCam != null)
            {
                pCam.ApplyRecoil(vRecoil, hRecoil);
            }
        }
    }

    private void HandleGunRecoil()
    {
        // Smoothly interpolate recoil values
        currentRecoil = Vector2.Lerp(currentRecoil, targetRecoil, recoilSnappiness * Time.deltaTime);
        targetRecoil = Vector2.Lerp(targetRecoil, Vector2.zero, recoilReturnSpeed * Time.deltaTime);
    }

    private void HandleWeaponMotion()
    {
        Vector3 targetBasePosition = Vector3.zero;
        Vector3 targetADSRotation = Vector3.zero;
        float targetFOV = baseFOV;

        if (currentWeapon != null)
        {
            targetBasePosition = isAiming ? currentWeapon.currentStats.adsPosition : currentWeapon.currentStats.hipPosition;
            targetADSRotation = isAiming ? currentWeapon.currentStats.adsRotation : Vector3.zero;
            targetFOV = isAiming ? currentWeapon.currentStats.adsZoomFOV : baseFOV;
        }

        // Apply FOV Zoom
        if (mainCamera != null)
        {
            mainCamera.fieldOfView = Mathf.Lerp(mainCamera.fieldOfView, targetFOV, Time.deltaTime * fovTransitionSpeed);
        }

        // Sway
        Quaternion swayRotation = initialHolderRotation;
        if (lookInput != null)
        {
            Vector2 look = lookInput.action.ReadValue<Vector2>();
            float currentSwayMultiplier = isAiming ? (swayMultiplier * swayAimMultiplier) : swayMultiplier;
            float swayX = Mathf.Clamp(look.x * currentSwayMultiplier, -maxSwayAmount, maxSwayAmount);
            float swayY = Mathf.Clamp(look.y * currentSwayMultiplier, -maxSwayAmount, maxSwayAmount);
            
            swayRotation = Quaternion.Euler(swayY + targetADSRotation.x, -swayX + targetADSRotation.y, targetADSRotation.z) * initialHolderRotation;
        }

        // Bob
        Vector3 bobOffset = Vector3.zero;
        if (moveInput != null)
        {
            float speed = moveInput.action.ReadValue<Vector2>().magnitude;
            if (speed > 0.1f)
            {
                bobTimer += Time.deltaTime * bobSpeed;
                float currentBobAmount = isAiming ? (bobAmount * bobAimMultiplier) : bobAmount;
                bobOffset = new Vector3(Mathf.Cos(bobTimer / 2) * currentBobAmount, Mathf.Sin(bobTimer) * currentBobAmount, 0f);
            }
            else
            {
                bobTimer = 0f;
            }
        }

        // Calculate visual physical kick on the gun itself
        Vector3 visualKickPosition = new Vector3(0, 0, currentRecoil.y * 0.01f * visualGunKickMultiplier); // Kicks gun backwards
        Quaternion visualKickRotation = Quaternion.Euler(-currentRecoil.y * visualGunKickMultiplier, currentRecoil.x * visualGunKickMultiplier, 0f); // Tips muzzle up

        float currentSpeed = isAiming ? aimSpeed : swaySmoothness;
        
        // Apply to Weapon Holder
        weaponHolder.localPosition = Vector3.Lerp(weaponHolder.localPosition, targetBasePosition + bobOffset + visualKickPosition, Time.deltaTime * currentSpeed);
        weaponHolder.localRotation = Quaternion.Slerp(weaponHolder.localRotation, swayRotation * visualKickRotation, Time.deltaTime * currentSpeed);
    }

    /// <summary>
    /// Clears active recoil and aiming states. Useful for respawning.
    /// </summary>
    public void ResetState()
    {
        targetRecoil = Vector2.zero;
        currentRecoil = Vector2.zero;
        isAiming = false;

        if (currentWeapon != null)
        {
            currentWeapon.CancelReload();
        }
        
        PlayerCamera pCam = GetComponent<PlayerCamera>();
        if (pCam != null)
        {
            // Reset the camera recoil too if we can find the fields
            // Assuming we'll add a ResetRecoil method to PlayerCamera
            pCam.ResetRecoil();
        }
    }
}