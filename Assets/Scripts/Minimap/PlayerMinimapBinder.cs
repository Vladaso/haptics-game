using UnityEngine;
using FishNet.Object;

public class PlayerMinimapBinder : NetworkBehaviour
{
    [Header("Assign in prefab")]
    public Transform playerTransform;
    public Camera minimapCamera;
    public RenderTexture minimapRenderTexture;

    public override void OnStartServer()
    {
        base.OnStartServer();

        // Disable minimap camera on server so it doesn't render uselessly
        if (!base.IsClient && minimapCamera != null)
        {
            minimapCamera.enabled = false;
        }
    }

    public override void OnStartClient()
    {
        base.OnStartClient();

        // Only bind for the local player — other clients' players shouldn't hijack our minimap
        if (!base.IsOwner) return;

        if (MinimapWaypointSystem.Instance != null) Bind();
        else Invoke(nameof(RetryBind), 0f);
    }

    public override void OnStopClient()
    {
        base.OnStopClient();

        if (!base.IsOwner) return;
        if (MinimapWaypointSystem.Instance != null &&
            MinimapWaypointSystem.Instance.player == playerTransform)
        {
            MinimapWaypointSystem.Instance.UnbindPlayer();
        }
    }

    void RetryBind()
    {
        if (!base.IsOwner) return;
        if (MinimapWaypointSystem.Instance != null) Bind();
    }

    void Bind()
    {
        if (minimapCamera == null) return;
        if (playerTransform == null) playerTransform = transform;
        if (minimapRenderTexture != null) minimapCamera.targetTexture = minimapRenderTexture;

        MinimapWaypointSystem.Instance.BindPlayer(playerTransform, minimapCamera);
    }
}