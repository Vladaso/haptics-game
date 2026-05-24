using FishNet;
using UnityEngine;
using UnityEngine.UIElements;

public class HostLobbyController : MonoBehaviour
{
    private VisualElement _root;
    private Button _joinButton;
    private Button _stopButton;

    private void Start()
    {
        var doc = GetComponent<UIDocument>();
        if (doc == null) return;

        _root = doc.rootVisualElement;
        _joinButton = _root.Q<Button>("JoinButton");
        _stopButton = _root.Q<Button>("StopButton");

        if (_joinButton != null) _joinButton.clicked += OnJoinClicked;
        if (_stopButton != null) _stopButton.clicked += OnStopClicked;

        // Cursor must be visible so the player can click the buttons.
        UnityEngine.Cursor.lockState = CursorLockMode.Confined;
        UnityEngine.Cursor.visible   = true;
    }

    private void OnJoinClicked()
    {
        GameConnectionMode.HostingWithoutClient = false;
        UnityEngine.Cursor.lockState = CursorLockMode.Locked;
        UnityEngine.Cursor.visible   = false;
        InstanceFinder.ClientManager.StartConnection();
        gameObject.SetActive(false);
    }

    private void OnStopClicked()
    {
        GameConnectionMode.HostingWithoutClient = false;
        InstanceFinder.ServerManager.StopConnection(true);
        UnityEngine.SceneManagement.SceneManager.LoadScene("MenuScene");
    }

    private void OnDestroy()
    {
        if (_joinButton != null) _joinButton.clicked -= OnJoinClicked;
        if (_stopButton != null) _stopButton.clicked -= OnStopClicked;
    }
}
