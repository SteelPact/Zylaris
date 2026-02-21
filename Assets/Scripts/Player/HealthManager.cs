using UnityEngine;
using FishNet.Object;
using FishNet.Object.Synchronizing;

public class HealthManager : NetworkBehaviour
{
    [Header("Health Stats")]
    // NEW FISHNET V4 SYNTAX:
    public readonly SyncVar<float> currentHealth = new SyncVar<float>(100f);
    public readonly SyncVar<bool> isDead = new SyncVar<bool>(false);

    public float maxHealth = 100f;

    private void Awake()
    {
        // Subscribe to the change event
        currentHealth.OnChange += OnHealthChanged;
    }

    public override void OnStartServer()
    {
        base.OnStartServer();
        currentHealth.Value = maxHealth;
        isDead.Value = false;
    }

    [Server]
    public void ApplyDamage(float finalDamage, string bodyPart)
    {
        if (isDead.Value) return;

        // Clamp health to prevent negative values
        float newHealth = currentHealth.Value - finalDamage;
        currentHealth.Value = Mathf.Max(0f, newHealth);
        
        Debug.Log($"[SERVER] Player {base.OwnerId} hit in {bodyPart}! Health: {currentHealth.Value}");

        if (currentHealth.Value <= 0f)
        {
            Die();
        }
    }

    [Server]
    public void Server_ResetHealth()
    {
        currentHealth.Value = maxHealth;
        isDead.Value = false;
        Debug.Log($"[SERVER] Player {base.OwnerId} health has been reset.");
    }

    [Server]
    private void Die()
    {
        if (isDead.Value) return; // Atomicity check
        isDead.Value = true;
        Debug.Log("Player has died!");

        if (GamePlayerManager.Instance != null)
        {
            GamePlayerManager.Instance.OnPlayerDied(this);
        }
    }

    // THIS WAS THE MISSING FUNCTION CAUSING YOUR ERROR
    private void OnHealthChanged(float prev, float next, bool asServer)
    {
        // 'prev' is the old health, 'next' is the new health
        // Use this to update your UI (health bars, etc.)
        if (base.IsOwner)
        {
            Debug.Log($"My health changed from {prev} to {next}");
        }
    }
}