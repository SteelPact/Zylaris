using System.Collections.Generic;
using UnityEngine;
using FishNet.Object;
using FishNet.Object.Synchronizing;

public class TacticalFirearm : NetworkBehaviour
{
    public enum FireMode { Semi, Auto, Burst }

    [System.Serializable]
    public class HitboxDamage
    {
        public float baseDamage = 35f;
        public float headMult = 2.5f;
        public float torsoMult = 1.0f;
        public float armMult = 0.7f;
        public float legMult = 0.6f;
    }

    [System.Serializable]
    public class WeaponStats
    {
        [Header("Positions & ADS")]
        public Vector3 hipPosition = new Vector3(0.2f, -0.2f, 0.5f);
        public Vector3 adsPosition = new Vector3(0f, -0.15f, 0.3f);
        public Vector3 adsRotation = Vector3.zero; 
        public float adsZoomFOV = 45f; 

        [Header("Offense")]
        public HitboxDamage damageProfile;
        public int rpm = 600;
        public float muzzleVelocityMPS = 850f; 
        public float maxEffectiveRange = 500f; 
        public bool canPenetrate = false;

        [Header("Capacity & Modes")]
        public int magSize = 30;
        public int reserveAmmo = 120;
        public List<FireMode> availableFireModes = new List<FireMode> { FireMode.Semi, FireMode.Auto };
        
        [Header("Recoil")]
        public float verticalKick = 2.0f;
        public float horizontalVariability = 0.5f;
    }

    [Header("Core Setup")]
    public Transform muzzlePoint;
    public WeaponStats currentStats; 

    [Header("Zeroing & Ballistics")]
    public float gravityDrop = 9.81f;
    public float reloadTime = 2.5f;
    public List<float> zeroingDistances = new List<float> { 50f, 100f, 200f, 300f };
    
    [HideInInspector] public FireMode currentFireMode;
    
    // FISHNET V4 SYNCVARS (Fixes your error!)
    public readonly SyncVar<int> currentAmmo = new SyncVar<int>();
    public readonly SyncVar<bool> isReloading = new SyncVar<bool>(false);

    private int currentZeroIndex = 0;
    private float nextTimeToFire = 0f;

    // We track bullets locally for visuals, and on the server for damage
    private class ActiveBullet
    {
        public Vector3 position;
        public Vector3 velocity;
        public float distanceTraveled;
        public float maxRange;
        public float baseDamage;
        public bool isServerBullet; // Determines if this bullet can deal damage
    }
    
    private List<ActiveBullet> activeBullets = new List<ActiveBullet>();

    public override void OnStartServer()
    {
        base.OnStartServer();
        currentAmmo.Value = currentStats.magSize;
    }

    private void Awake() 
    {
        if (currentStats.availableFireModes.Count > 0)
            currentFireMode = currentStats.availableFireModes[0];
    }

    private void Update()
    {
        SimulateBullets();
    }

    // 1. Local Player Pulls Trigger
    public bool Fire(Transform playerCamera)
    {
        // FIX: Must use .Value for SyncVars!
        if (currentAmmo.Value <= 0 || isReloading.Value || Time.time < nextTimeToFire) 
        {
            return false; 
        }

        // Safety check: Can't fire if the player (HealthManager) is dead
        HealthManager hm = GetComponentInParent<HealthManager>();
        if (hm != null && hm.isDead.Value) return false; 

        nextTimeToFire = Time.time + (60f / currentStats.rpm);
        
        // Calculate your awesome zeroing ballistics
        float zeroDistance = zeroingDistances[currentZeroIndex];
        Vector3 convergencePoint = playerCamera.position + (playerCamera.forward * zeroDistance);
        Vector3 initialDirection = (convergencePoint - muzzlePoint.position).normalized;
        float angleOffset = CalculateZeroingAngle(zeroDistance, currentStats.muzzleVelocityMPS, gravityDrop);
        initialDirection = Quaternion.AngleAxis(-angleOffset, muzzlePoint.right) * initialDirection;

        // Spawn visual bullet instantly for the shooter (NO lag feeling)
        SpawnBullet(muzzlePoint.position, initialDirection, false);

        // Tell the server to spawn the real damage bullet
        CmdFireWeapon(muzzlePoint.position, initialDirection);

        return true; 
    }

    // 2. Server Spawns Real Bullet & Updates Ammo
    [ServerRpc]
    private void CmdFireWeapon(Vector3 origin, Vector3 direction)
    {
        if (currentAmmo.Value <= 0 || isReloading.Value) return;
        
        currentAmmo.Value--;

        // Spawn the REAL bullet on the server (isServerBullet = true)
        SpawnBullet(origin, direction, true);

        // Tell everyone else to draw a fake visual bullet
        RpcPlayFireEffects(origin, direction);
    }

    // 3. Observers Spawn Visual Bullet
    [ObserversRpc(ExcludeOwner = true)]
    private void RpcPlayFireEffects(Vector3 origin, Vector3 direction)
    {
        SpawnBullet(origin, direction, false);
        // Play muzzle flash / audio for other players here
    }

    // Helper to add bullets to the simulation list
    private void SpawnBullet(Vector3 pos, Vector3 dir, bool isServer)
    {
        ActiveBullet bullet = new ActiveBullet
        {
            position = pos,
            velocity = dir * currentStats.muzzleVelocityMPS,
            distanceTraveled = 0f,
            maxRange = currentStats.maxEffectiveRange,
            baseDamage = currentStats.damageProfile.baseDamage,
            isServerBullet = isServer
        };
        activeBullets.Add(bullet);
    }

    // 4. Simulate the Physics (Runs everywhere, but only Server deals damage)
    private void SimulateBullets()
    {
        for (int i = activeBullets.Count - 1; i >= 0; i--)
        {
            ActiveBullet bullet = activeBullets[i];
            Vector3 nextPos = bullet.position + (bullet.velocity * Time.deltaTime);
            float stepDistance = Vector3.Distance(bullet.position, nextPos);
            
            bullet.distanceTraveled += stepDistance;
            Debug.DrawLine(bullet.position, nextPos, Color.yellow, 2f); 
            
            if (bullet.distanceTraveled > bullet.maxRange)
            {
                activeBullets.RemoveAt(i); 
                continue;
            }

            if (Physics.Raycast(bullet.position, bullet.velocity.normalized, out RaycastHit hit, stepDistance))
            {
                // CRITICAL NETWORK FIX: ONLY the server can deal damage!
                if (bullet.isServerBullet)
                {
                    Hitbox target = hit.collider.GetComponent<Hitbox>();
                    if (target != null) 
                    {
                        target.TakeDamage(bullet.baseDamage, currentStats.damageProfile);
                    }
                }
                
                // Visual impact effects go here (sparks, blood) for everyone
                
                if (!currentStats.canPenetrate) 
                { 
                    activeBullets.RemoveAt(i); 
                    continue; 
                }
            }

            bullet.velocity += Vector3.down * gravityDrop * Time.deltaTime;
            bullet.position = nextPos;
        }
    }

    public void TryReload()
    {
        if (currentAmmo.Value < currentStats.magSize && currentStats.reserveAmmo > 0 && !isReloading.Value)
        {
            // Set true locally for responsiveness, then tell server
            CmdStartReload();
            StartCoroutine(ReloadRoutine());
        }
    }

    [ServerRpc]
    private void CmdStartReload()
    {
        isReloading.Value = true;
    }

    private System.Collections.IEnumerator ReloadRoutine()
    {
        yield return new WaitForSeconds(reloadTime);

        if (IsServerStarted)
        {
            int bulletsNeeded = currentStats.magSize - currentAmmo.Value;
            int bulletsToLoad = Mathf.Min(bulletsNeeded, currentStats.reserveAmmo);

            currentAmmo.Value += bulletsToLoad;
            currentStats.reserveAmmo -= bulletsToLoad;
            isReloading.Value = false;
        }
    }

    public void ToggleFireMode()
    {
        int currentIndex = currentStats.availableFireModes.IndexOf(currentFireMode);
        currentIndex = (currentIndex + 1) % currentStats.availableFireModes.Count;
        currentFireMode = currentStats.availableFireModes[currentIndex];
    }

    public void CycleZeroing(int direction)
    {
        currentZeroIndex += direction;
        if (currentZeroIndex < 0) currentZeroIndex = 0;
        if (currentZeroIndex >= zeroingDistances.Count) currentZeroIndex = zeroingDistances.Count - 1;
    }

    /// <summary>
    /// Stops the reload coroutine and resets the reloading flag.
    /// </summary>
    public void CancelReload()
    {
        StopAllCoroutines(); // Stops ReloadRoutine
        if (IsServerStarted) isReloading.Value = false;
    }

    private float CalculateZeroingAngle(float distance, float velocity, float gravity)
    {
        float value = (gravity * distance) / (velocity * velocity);
        value = Mathf.Clamp(value, -1f, 1f); 
        return (0.5f * Mathf.Asin(value)) * Mathf.Rad2Deg;
    }
}