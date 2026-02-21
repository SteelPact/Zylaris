using FishNet;
using FishNet.Broadcast;
using FishNet.Connection;
using FishNet.Managing.Scened;
using FishNet.Transporting;
using Steamworks;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// --- Custom FishNet Broadcasts ---
public struct SendNameBroadcast : IBroadcast { public string Name; }
public struct PlayerNamesBroadcast : IBroadcast { public string[] Names; }

public class SteamNetworkManager : MonoBehaviour
{
    public static SteamNetworkManager Instance { get; private set; }

    [Header("Scene Settings")]
    public string gameSceneName = "GameScene";
    public GameObject cqbGeneratorPrefab;
    public Vector3 generatorSpawnPosition = Vector3.zero;

    // --- Events for the UI to listen to ---
    public event Action<string> OnStatusMessage;
    public event Action<string[]> OnPlayerListUpdated;

    private Dictionary<NetworkConnection, string> _playerNames = new Dictionary<NetworkConnection, string>();

    private void Awake()
    {
        if (Instance == null) 
        { 
            Instance = this; 
            DontDestroyOnLoad(gameObject); 
        }
        else 
        { 
            Destroy(gameObject); 
        }
    }

    private void Start()
    {
        if (!SteamManager.Initialized)
        {
            LogStatus("Error: Steam API not initialized.");
            return;
        }

        LogStatus("Ready to Host or Join.");

        // Subscribe to FishNet connection and broadcast events
        InstanceFinder.ServerManager.OnRemoteConnectionState += OnRemoteConnectionState;
        InstanceFinder.ClientManager.OnClientConnectionState += OnClientConnectionState;
        
        InstanceFinder.ServerManager.RegisterBroadcast<SendNameBroadcast>(OnServerReceiveName);
        InstanceFinder.ClientManager.RegisterBroadcast<PlayerNamesBroadcast>(OnClientReceiveNames);

        // Subscribe to SceneManager to spawn the generator AFTER the game scene is loaded
        InstanceFinder.SceneManager.OnLoadEnd += OnSceneLoadEnd;
    }

    private void OnSceneLoadEnd(SceneLoadEndEventArgs args)
    {
        // Only the server should spawn the procedural generator
        if (!InstanceFinder.IsServerStarted) return;

        // Check if the game scene was just loaded
        bool isGameScene = false;
        foreach (UnityEngine.SceneManagement.Scene scene in args.LoadedScenes)
        {
            if (scene.name == gameSceneName)
            {
                isGameScene = true;
                break;
            }
        }
        
        if (isGameScene)
        {
            // Spawn the Generator at runtime (Ensures it is in the correct scene)
            if (cqbGeneratorPrefab != null && MasterCQBGenerator.Instance == null)
            {
                LogStatus("Game Scene Loaded. Spawning Procedural Generator...");
                GameObject gen = Instantiate(cqbGeneratorPrefab, generatorSpawnPosition, Quaternion.identity);
                InstanceFinder.ServerManager.Spawn(gen);
            }
        }
    }

    private void OnDestroy()
    {
        if (InstanceFinder.ServerManager != null)
        {
            InstanceFinder.ServerManager.OnRemoteConnectionState -= OnRemoteConnectionState;
            InstanceFinder.ServerManager.UnregisterBroadcast<SendNameBroadcast>(OnServerReceiveName);
        }
        if (InstanceFinder.ClientManager != null)
        {
            InstanceFinder.ClientManager.OnClientConnectionState -= OnClientConnectionState;
            InstanceFinder.ClientManager.UnregisterBroadcast<PlayerNamesBroadcast>(OnClientReceiveNames);
        }
        if (InstanceFinder.SceneManager != null)
        {
            InstanceFinder.SceneManager.OnLoadEnd -= OnSceneLoadEnd;
        }
    }

    // --- Networking Methods ---

    public string GetMySteamId()
    {
        return SteamManager.Initialized ? SteamUser.GetSteamID().ToString() : "Offline";
    }

    public void StartHost()
    {
        LogStatus("Starting Host... Send your SteamID to friends!");
        InstanceFinder.ServerManager.StartConnection();
        InstanceFinder.ClientManager.StartConnection();
    }

    public void ConnectToHost(string targetSteamId)
    {
        if (string.IsNullOrWhiteSpace(targetSteamId))
        {
            LogStatus("Please enter a valid SteamID64.");
            return;
        }

        LogStatus($"Connecting to Host: {targetSteamId}...");
        Transport transport = InstanceFinder.TransportManager.Transport;
        transport.SetClientAddress(targetSteamId.Trim());
        InstanceFinder.ClientManager.StartConnection();
    }

    public void StartMatch()
    {
        if (!InstanceFinder.IsServerStarted) return;

        LogStatus($"Loading scene: {gameSceneName}...");
        SceneLoadData sld = new SceneLoadData(gameSceneName) { ReplaceScenes = ReplaceOption.All };
        InstanceFinder.SceneManager.LoadGlobalScenes(sld);
    }

    public void CopySteamIdToClipboard()
    {
        if (!SteamManager.Initialized) return;
        GUIUtility.systemCopyBuffer = GetMySteamId(); 
        LogStatus("SteamID copied to clipboard!");
    }

    // --- FishNet Broadcast Logic ---

    private void OnClientConnectionState(ClientConnectionStateArgs args)
    {
        if (args.ConnectionState == LocalConnectionState.Started)
        {
            string myName = SteamManager.Initialized ? SteamFriends.GetPersonaName() : "Unknown Player";
            InstanceFinder.ClientManager.Broadcast(new SendNameBroadcast { Name = myName });
        }
    }

    private void OnServerReceiveName(NetworkConnection conn, SendNameBroadcast msg, Channel channel)
    {
        _playerNames[conn] = msg.Name;
        UpdateAndBroadcastPlayerList();
    }

    private void OnRemoteConnectionState(NetworkConnection conn, RemoteConnectionStateArgs args)
    {
        if (args.ConnectionState == RemoteConnectionState.Stopped)
        {
            if (_playerNames.Remove(conn))
            {
                UpdateAndBroadcastPlayerList();
            }
        }
    }

    private void UpdateAndBroadcastPlayerList()
    {
        string[] namesArray = _playerNames.Values.ToArray();
        InstanceFinder.ServerManager.Broadcast(new PlayerNamesBroadcast { Names = namesArray });
        
        // Also update the host's own UI locally
        OnPlayerListUpdated?.Invoke(namesArray);
    }

    private void OnClientReceiveNames(PlayerNamesBroadcast msg, Channel channel)
    {
        OnPlayerListUpdated?.Invoke(msg.Names);
    }

    // --- Helpers ---

    private void LogStatus(string message)
    {
        Debug.Log($"[STEAM] {message}");
        OnStatusMessage?.Invoke(message); // Fires the event so the Menu can update its text
    }

    private void OnApplicationQuit()
    {
        Debug.Log("[STEAM] Cleaning up FishNet connections...");
        if (InstanceFinder.NetworkManager == null) return;

        if (InstanceFinder.ServerManager != null && InstanceFinder.IsServerStarted)
            InstanceFinder.ServerManager.StopConnection(true);

        if (InstanceFinder.ClientManager != null && InstanceFinder.IsClientStarted)
            InstanceFinder.ClientManager.StopConnection();
    }
}