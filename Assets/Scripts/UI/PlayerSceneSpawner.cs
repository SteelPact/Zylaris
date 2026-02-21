using UnityEngine;
using UnityEngine.SceneManagement;
using FishNet;
using FishNet.Object;
using FishNet.Managing.Scened;
using FishNet.Connection;

/// <summary>
/// Place this component on a GameObject INSIDE your Game scene.
/// When the scene loads it will automatically spawn a player prefab
/// for every connected client.
///
/// Setup:
///   1. In the Game scene, create an empty GameObject called "PlayerSpawner".
///   2. Attach this script.
///   3. Drag your Player prefab into the "playerPrefab" field.
///   4. Set "gameSceneName" to the exact name of the Game scene (e.g. "Game").
/// </summary>
public class PlayerSceneSpawner : NetworkBehaviour
{
    [Header("Settings")]
    [Tooltip("Exact name of the game scene (must match Build Settings).")]
    public string gameSceneName = "GameScene";

    [Tooltip("The player prefab to spawn. Must have a NetworkObject component.")]
    public GameObject playerPrefab;

    public override void OnStartServer()
    {
        base.OnStartServer();

        // Subscribe for FUTURE player joins
        InstanceFinder.SceneManager.OnLoadEnd += OnSceneLoadEnd;

        // Since this spawner is now likely spawned AFTER the scene has already loaded
        // (by the SteamNetworkManager), we need to spawn players who are already here.
        SpawnAllPlayers();
    }

    private void SpawnAllPlayers()
    {
        foreach (var kvp in InstanceFinder.ServerManager.Clients)
        {
            SpawnPlayer(kvp.Value);
        }
    }

    public override void OnStopServer()
    {
        base.OnStopServer();
        if (InstanceFinder.SceneManager != null)
            InstanceFinder.SceneManager.OnLoadEnd -= OnSceneLoadEnd;
    }

    private void OnSceneLoadEnd(SceneLoadEndEventArgs args)
    {
        if (!IsServerStarted) return;

        // Was the game scene among the scenes that just finished loading?
        bool isGameScene = false;
        foreach (Scene scene in args.LoadedScenes)
        {
            if (scene.name == gameSceneName)
            {
                isGameScene = true;
                break;
            }
        }
        if (!isGameScene) return;

        // Spawn for the right set of connections
        if (args.QueueData.ScopeType == SceneScopeType.Global)
        {
            // Global load — spawn for every connected client
            foreach (var kvp in InstanceFinder.ServerManager.Clients)
                SpawnPlayer(kvp.Value);
        }
        else if (args.QueueData.ScopeType == SceneScopeType.Connections)
        {
            // Connection-specific load — spawn only for those connections
            foreach (NetworkConnection conn in args.QueueData.Connections)
                SpawnPlayer(conn);
        }
    }

    private void SpawnPlayer(NetworkConnection conn)
    {
        if (playerPrefab == null)
        {
            Debug.LogError("[PlayerSceneSpawner] playerPrefab is not assigned!");
            return;
        }

        Vector3 pos = Vector3.zero;
        Quaternion rot = Quaternion.identity;

        // Prefer dynamic spawn points from the Procedural Generator
        if (MasterCQBGenerator.Instance != null && MasterCQBGenerator.Instance.playerSpawnPoints.Count > 0)
        {
            pos = MasterCQBGenerator.Instance.playerSpawnPoints[Random.Range(0, MasterCQBGenerator.Instance.playerSpawnPoints.Count)];
        }
        else if (GamePlayerManager.Instance != null &&
                 GamePlayerManager.Instance.spawnPositions != null &&
                 GamePlayerManager.Instance.spawnPositions.Length > 0)
        {
            pos = GamePlayerManager.Instance.spawnPositions[Random.Range(0, GamePlayerManager.Instance.spawnPositions.Length)];
        }

        GameObject playerObj = Instantiate(playerPrefab, pos, rot);
        InstanceFinder.ServerManager.Spawn(playerObj, conn);

        Debug.Log($"[PlayerSceneSpawner] Spawned player for client {conn.ClientId} at {pos}");
    }
}
