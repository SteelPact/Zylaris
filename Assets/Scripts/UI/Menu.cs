using UnityEngine;
using UnityEngine.SceneManagement;
using TMPro;

public class Menu : MonoBehaviour
{
    [Header("Scene Settings")]
    public string gameScene;

    [Header("UI References")]
    [SerializeField] private TMP_Text statusText;
    [SerializeField] private TMP_Text mySteamIdText;
    [SerializeField] private TMP_InputField hostIdInputField;
    [SerializeField] private TMP_Text playerListText;

    private void Start()
    {
        // When the menu loads, set our initial text
        if (SteamNetworkManager.Instance != null)
        {
            mySteamIdText.text = $"My SteamID: {SteamNetworkManager.Instance.GetMySteamId()}";
            UpdatePlayerListUI(new string[0]); // Clear the list visually
            
            // Hook into the network manager's events
            SteamNetworkManager.Instance.OnStatusMessage += UpdateStatusText;
            SteamNetworkManager.Instance.OnPlayerListUpdated += UpdatePlayerListUI;
        }
    }

    private void OnDestroy()
    {
        // VERY IMPORTANT: Unhook from the events when this Menu gets destroyed (changing scenes),
        // otherwise the persistent network manager will try to update dead UI.
        if (SteamNetworkManager.Instance != null)
        {
            SteamNetworkManager.Instance.OnStatusMessage -= UpdateStatusText;
            SteamNetworkManager.Instance.OnPlayerListUpdated -= UpdatePlayerListUI;
        }
    }

    // --- UI Event Listeners ---

    private void UpdateStatusText(string message)
    {
        if (statusText != null) statusText.text = message;
    }

    private void UpdatePlayerListUI(string[] names)
    {
        if (playerListText != null)
        {
            if (names == null || names.Length == 0)
                playerListText.text = "Players (0):";
            else
                playerListText.text = $"Players ({names.Length}):\n" + string.Join("\n", names);
        }
    }

    // --- Button Actions ---

    public void HostGame()
    {
        if (ValidateNetworkManager())
        {
            SteamNetworkManager.Instance.gameSceneName = gameScene;
            SteamNetworkManager.Instance.StartHost();
        }
    }

    public void JoinGame()
    {
        if (ValidateNetworkManager())
        {
            // We now pass the text from the UI directly into the function
            SteamNetworkManager.Instance.ConnectToHost(hostIdInputField.text);
        }
    }

    public void CopyHostID()
    {
        if (ValidateNetworkManager())
            SteamNetworkManager.Instance.CopySteamIdToClipboard();
    }

    public void StartMatch()
    {
        if (ValidateNetworkManager())
            SteamNetworkManager.Instance.StartMatch();
    }

    public void PlayOffline()
    {
        SceneManager.LoadScene(gameScene);
    }

    private bool ValidateNetworkManager()
    {
        if (SteamNetworkManager.Instance != null) return true;
        
        Debug.LogError("[MENU] SteamNetworkManager not found! Make sure it exists in the scene.");
        return false;
    }
}