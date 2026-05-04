using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class LobbyMenuController : MonoBehaviour
{
    [Header("Panels")]
    [SerializeField] private GameObject mainMenuPanel;
    [SerializeField] private GameObject createLobbyPanel;
    [SerializeField] private GameObject joinLobbyPanel;

    [Header("Main Menu Buttons")]
    [SerializeField] private Button createLobbyButton;
    [SerializeField] private Button joinLobbyButton;

    [Header("Create Lobby Panel")]
    [SerializeField] private TMP_InputField createLobbyNameInput;
    [SerializeField] private Button confirmCreateButton;
    [SerializeField] private Button createBackButton;
    [SerializeField] private TMP_Text createStatusText;

    [Header("Join Lobby Panel")]
    [SerializeField] private TMP_InputField joinLobbyNameInput;
    [SerializeField] private Button confirmJoinButton;
    [SerializeField] private Button joinBackButton;
    [SerializeField] private TMP_Text joinStatusText;

    private void Start()
    {
        // Hook up button click handlers
        createLobbyButton.onClick.AddListener(ShowCreateLobby);
        joinLobbyButton.onClick.AddListener(ShowJoinLobby);

        createBackButton.onClick.AddListener(ShowMainMenu);
        joinBackButton.onClick.AddListener(ShowMainMenu);

        confirmCreateButton.onClick.AddListener(OnConfirmCreate);
        confirmJoinButton.onClick.AddListener(OnConfirmJoin);

        // Start on the main menu
        ShowMainMenu();
    }

    private void ShowMainMenu()
    {
        mainMenuPanel.SetActive(true);
        createLobbyPanel.SetActive(false);
        joinLobbyPanel.SetActive(false);
    }

    private void ShowCreateLobby()
    {
        mainMenuPanel.SetActive(false);
        createLobbyPanel.SetActive(true);
        joinLobbyPanel.SetActive(false);

        createLobbyNameInput.text = "";
        createStatusText.text = "";
    }

    private void ShowJoinLobby()
    {
        mainMenuPanel.SetActive(false);
        createLobbyPanel.SetActive(false);
        joinLobbyPanel.SetActive(true);

        joinLobbyNameInput.text = "";
        joinStatusText.text = "";
    }

    private void OnConfirmCreate()
    {
        string lobbyName = createLobbyNameInput.text.Trim();

        if (string.IsNullOrEmpty(lobbyName))
        {
            createStatusText.text = "Please enter a lobby name.";
            return;
        }

        // Networking goes here in Stage 2
        createStatusText.text = $"(Would create lobby: {lobbyName})";
    }

    private void OnConfirmJoin()
    {
        string lobbyName = joinLobbyNameInput.text.Trim();

        if (string.IsNullOrEmpty(lobbyName))
        {
            joinStatusText.text = "Please enter a lobby name.";
            return;
        }

        // Networking goes here in Stage 2
        joinStatusText.text = $"(Would join lobby: {lobbyName})";
    }
}