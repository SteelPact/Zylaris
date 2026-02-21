using UnityEngine;
using FishNet.Object;
using System.Collections;
using System.Collections.Generic;

public class GamePlayerManager : NetworkBehaviour
{
    public static GamePlayerManager Instance;

    [Header("Spawn Settings")]
    public Vector3[] spawnPositions;
    public float respawnDelay = 3f;

    private void Awake()
    {
        Instance = this;
    }

    // This is called by the HealthManager on the Server when a player dies
    [Server]
    public void OnPlayerDied(HealthManager playerHealth)
    {
        StartCoroutine(RespawnRoutine(playerHealth));
    }

    private IEnumerator RespawnRoutine(HealthManager health)
    {
        Debug.Log($"[SERVER] Respawning player {health.OwnerId} in {respawnDelay}s...");
        
        // Wait for the delay
        yield return new WaitForSeconds(respawnDelay);

        // Pick a spawn point (Prefer the Procedural Generator's points)
        Vector3 spawnPos = Vector3.zero;
        
        if (MasterCQBGenerator.Instance != null && MasterCQBGenerator.Instance.playerSpawnPoints.Count > 0)
        {
            spawnPos = MasterCQBGenerator.Instance.playerSpawnPoints[Random.Range(0, MasterCQBGenerator.Instance.playerSpawnPoints.Count)];
        }
        else if (spawnPositions != null && spawnPositions.Length > 0)
        {
            spawnPos = spawnPositions[Random.Range(0, spawnPositions.Length)];
        }
        
        Quaternion spawnRot = Quaternion.identity;

        // 1. Reset Health & State (Centralized in HealthManager)
        health.Server_ResetHealth();

        // 2. Move the player
        // Use the NetworkObject reference (serializable by FishNet) instead of raw GameObject
        NetworkObject nob = health.NetworkObject;
        if (nob != null)
        {
            RpcRespawnPlayer(nob, spawnPos, spawnRot);
        }
    }

    [ObserversRpc]
    private void RpcRespawnPlayer(NetworkObject playerNob, Vector3 pos, Quaternion rot)
    {
        if (playerNob == null) return;

        GameObject player = playerNob.gameObject;

        // Disable CharacterController if you use one, otherwise it might fight the teleport
        CharacterController cc = player.GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;

        player.transform.position = pos;
        player.transform.rotation = rot;

        if (cc != null && playerNob.IsOwner) cc.enabled = true;

        // Reset the weapon controller and camera states (recoil, pitch, etc)
        WeaponController wc = player.GetComponent<WeaponController>();
        if (wc != null) wc.ResetState();
        
        Debug.Log("Player Respawned and Teleported.");
    }
}