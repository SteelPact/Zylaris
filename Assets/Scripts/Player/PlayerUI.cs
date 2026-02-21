using UnityEngine;
using UnityEngine.InputSystem;
using FishNet.Object;
using TMPro; // Needed for ammo text

public class PlayerUI : NetworkBehaviour
{
    [Header("UI Panels")]
    [Tooltip("Drag your Pause Menu UI panel here.")]
    public GameObject pauseMenuPanel;

    [Tooltip("Assign the Escape key or Start button here.")]
    public InputActionReference pauseInput;

    [Header("Ammo HUD")]
    [Tooltip("Drag your Ammo Text (TextMeshPro) here.")]
    public TextMeshProUGUI ammoText;
    
    [Tooltip("Drag a status text field (TMP) here (e.g. 'Generating Map...').")]
    public TextMeshProUGUI statusText;

    [Header("Health HUD")]
    [Tooltip("Drag your Health Text (TextMeshPro) here.")]
    public TextMeshProUGUI healthText;
    
    private WeaponController localWeaponController;
    private HealthManager localHealth;

    [Header("Map Generation")]
    [Tooltip("Auto-found at runtime if left empty. The CQB generator in the Game scene.")]
    public MasterCQBGenerator mapGenerator;

    private bool isPaused = false;

    public override void OnStartClient()
    {
        base.OnStartClient();

        // Only the owning player should control their own UI
        if (!base.IsOwner)
        {
            pauseInput?.action.Disable();
            this.gameObject.SetActive(false);
            this.enabled = false;
            return;
        }

        // Find OUR health and weapon controllers
        localWeaponController = GetComponentInParent<WeaponController>();
        localHealth = GetComponentInParent<HealthManager>();
    }

    private void Start()
    {
        // Ensure the menu is hidden when the game starts
        if (pauseMenuPanel != null) pauseMenuPanel.SetActive(false);
    }

    private void OnEnable()
    {
        if (!IsSpawned || !base.IsOwner) return;
        pauseInput?.action.Enable();
    }

    private void OnDisable()
    {
        pauseInput?.action.Disable();
    }

    private void Update()
    {
        if (!base.IsOwner) return; // ONLY THE OWNER CAN PAUSE

        if (pauseInput != null && pauseInput.action.WasPressedThisFrame())
        {
            TogglePause();
        }

        UpdateAmmoUI();
        UpdateStatusUI();
        UpdateHealthUI();
    }

    private void UpdateHealthUI()
    {
        if (healthText == null || localHealth == null) return;
        
        // Use string format for clean health display
        healthText.text = $"HP: {Mathf.CeilToInt(localHealth.currentHealth.Value)}";
        
        // Visual feedback: Red text when low health
        if (localHealth.currentHealth.Value < 30f) healthText.color = Color.red;
        else healthText.color = Color.white;
    }

    private void UpdateStatusUI()
    {
        if (statusText == null) return;

        // Use the static Instance for better reliability during runtime spawning
        if (MasterCQBGenerator.Instance != null && !MasterCQBGenerator.Instance.IsMapReady)
        {
            statusText.text = "Generating Map...";
            statusText.gameObject.SetActive(true);
        }
        else
        {
            statusText.gameObject.SetActive(false);
        }
    }

    private void UpdateAmmoUI()
    {
        if (ammoText == null || localWeaponController == null || localWeaponController.currentWeapon == null)
        {
            if (ammoText != null && (localWeaponController == null || localWeaponController.currentWeapon == null))
                ammoText.text = "-- / --";
            return;
        }

        TacticalFirearm gun = localWeaponController.currentWeapon;
        ammoText.text = $"{gun.currentAmmo.Value} / {gun.currentStats.magSize}";
    }

    public void TogglePause()
    {
        isPaused = !isPaused;
        
        // Show or hide the UI panel
        if (pauseMenuPanel != null) pauseMenuPanel.SetActive(isPaused);

        if (isPaused)
        {
            // DO NOT set Time.timeScale in multiplayer — it freezes the game for everyone.
            // Only toggle cursor visibility and UI panel for the local player.
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        else
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    /// <summary>
    /// Called by a UI button. Any player can request a new map.
    /// The generator handles the ServerRpc internally.
    /// </summary>
    public void RegenerateMap()
    {
        if (mapGenerator == null)
        {
            mapGenerator = FindFirstObjectByType<MasterCQBGenerator>();
            if (mapGenerator == null)
            {
                Debug.LogWarning("[PlayerUI] No MasterCQBGenerator found in scene!");
                return;
            }
        }

        mapGenerator.UI_RegenerateMapButton();
    }
}
