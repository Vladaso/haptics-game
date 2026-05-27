using FishNet.Component.Animating;
using FishNet.Object;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

[RequireComponent(typeof(CharacterController))]
public class PlayerMovement : NetworkBehaviour
{
    [Header("References")]
    [SerializeField] private Transform cameraPivot;
    [SerializeField] private Transform groundCheck;
    [SerializeField] private LayerMask groundMask = ~0;
    [SerializeField] private Animator animator;
    [SerializeField] private PlayerFootsteps footsteps;
    [SerializeField] private NetworkAnimator networkAnimator;

    [Header("Movement")]
    [SerializeField] private float walkSpeed = 6f;
    [SerializeField] private float sprintSpeed = 10f;
    [SerializeField] private float jumpHeight = 1.6f;
    [SerializeField] private float gravity = -19.62f;
    [SerializeField] private float groundCheckRadius = 0.2f;
    [SerializeField] private float airControl = 1.2f;
    [SerializeField] private float coyoteTime = 0.1f;

    [Header("Look")]
    [SerializeField] private float mouseSensitivity = 1.2f;
    [SerializeField] private float gamepadSensitivity = 180f;
    [SerializeField] private float minPitch = -85f;
    [SerializeField] private float maxPitch = 85f;
    [SerializeField] private bool invertY = false;

    [Header("Animation")]
    [SerializeField] private float animationDamping = 0.1f;

    // Animator parameter hashes (faster than string lookups every frame)
    private static readonly int MoveXHash = Animator.StringToHash("MoveX");
    private static readonly int MoveYHash = Animator.StringToHash("MoveY");
    private static readonly int IsGroundedHash = Animator.StringToHash("IsGrounded");
    private static readonly int JumpHash = Animator.StringToHash("Jump");

    private Controller controls;
    private CharacterController controller;
    private PlayerInput playerInput;

    private InputAction moveAction;
    private InputAction lookAction;
    private InputAction jumpAction;
    private InputAction sprintAction;

    private Camera playerCamera;
    private AudioListener audioListener;

    private Vector3 velocity;
    private float pitch;
    private bool isGrounded;
    private float lastGroundedTime;

    private void Awake()
    {
        controller = GetComponent<CharacterController>();
        playerInput = GetComponent<PlayerInput>();

        if (cameraPivot == null)
        {
            Camera cam = GetComponentInChildren<Camera>(true);
            cameraPivot = cam != null ? cam.transform : transform.childCount > 0 ? transform.GetChild(0) : null;
        }

        playerCamera = GetComponentInChildren<Camera>(true);
        audioListener = GetComponentInChildren<AudioListener>(true);

        if (animator == null)
            animator = GetComponentInChildren<Animator>();

        if (networkAnimator == null)
            networkAnimator = GetComponent<NetworkAnimator>();

        controls = new Controller();
        moveAction = controls.Player.Move;
        lookAction = controls.Player.Look;
        jumpAction = controls.Player.Jump;
        sprintAction = controls.Player.Sprint;
    }

    public override void OnStartClient()
    {
        base.OnStartClient();

        if (footsteps != null)
            footsteps.enabled = IsOwner;

        if (IsOwner)
        {
            foreach (var smr in GetComponentsInChildren<SkinnedMeshRenderer>())
                smr.shadowCastingMode = ShadowCastingMode.ShadowsOnly;

            if (playerCamera) playerCamera.enabled = true;
            if (audioListener) audioListener.enabled = true;

            if (playerInput != null)
                playerInput.enabled = true;

            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;

            controls.Enable();
        }
        else
        {
            if (playerCamera) playerCamera.enabled = false;
            if (audioListener) audioListener.enabled = false;

            if (playerInput != null)
                playerInput.enabled = false;
        }
    }

    public override void OnStopClient()
    {
        base.OnStopClient();

        if (!IsOwner) return;

        controls.Disable();
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    private void OnDestroy()
    {
        controls?.Dispose();
    }

    private void Update()
    {
        if (!IsOwner) return;

        HandleLook();
        HandleMovement();
    }

    // True while a menu/dialog/map overlay is open. We block player *input* (look,
    // WASD, jump) rather than freezing Time.timeScale — in multiplayer the world keeps
    // running, so gravity must keep applying or a mid-jump pause leaves you stuck in the air.
    private static bool InputBlocked =>
        InGameMenuController.IsMenuOpen || QuestMenuController.IsOpen || DialogController.IsOpen || WorldMap.IsOpen;

    private void HandleLook()
    {
        if (InputBlocked) return;

        Vector2 look = lookAction.ReadValue<Vector2>();
        if (look.sqrMagnitude <= 0f) return;

        bool isMouse = lookAction.activeControl?.device is Mouse;
        float scale = isMouse ? mouseSensitivity : gamepadSensitivity * Time.deltaTime;

        float yawDelta = look.x * scale;
        float pitchDelta = look.y * scale * (invertY ? 1f : -1f);

        transform.Rotate(0f, yawDelta, 0f, Space.Self);

        pitch = Mathf.Clamp(pitch + pitchDelta, minPitch, maxPitch);
        if (cameraPivot != null)
            cameraPivot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
    }

    private void HandleMovement()
    {
        bool wasGrounded = isGrounded;
        isGrounded = controller.isGrounded;

        if (isGrounded)
        {
            lastGroundedTime = Time.time;
            if (velocity.y < 0f)
                velocity.y = -2f;

            // Just landed
            if (!wasGrounded && footsteps != null)
                footsteps.PlayLand();
        }

        // While an overlay is open we ignore movement/jump input but still run gravity
        // and controller.Move below, so the player keeps falling and lands normally.
        bool blocked = InputBlocked;

        Vector2 input = blocked ? Vector2.zero : moveAction.ReadValue<Vector2>();
        Vector3 wish = transform.right * input.x + transform.forward * input.y;
        if (wish.sqrMagnitude > 1f) wish.Normalize();

        float targetSpeed = (!blocked && sprintAction.IsPressed()) ? sprintSpeed : walkSpeed;
        float control = isGrounded ? 1f : airControl;
        Vector3 planar = wish * targetSpeed * control;

        // Coyote time: allow jumping for a brief window after leaving the ground (walking off ledges).
        // Uses lastGroundedTime which only updates while actually grounded.
        bool canJump = (Time.time - lastGroundedTime) <= coyoteTime;

        bool jumpedThisFrame = false;
        if (!blocked && canJump && jumpAction.WasPressedThisFrame())
        {
            velocity.y = Mathf.Sqrt(jumpHeight * -2f * gravity);
            jumpedThisFrame = true;
            lastGroundedTime = -999f;

            if (footsteps != null)
                footsteps.PlayJump();
        }

        velocity.y += gravity * Time.deltaTime;

        Vector3 motion = new Vector3(planar.x, velocity.y, planar.z);
        controller.Move(motion * Time.deltaTime);

        UpdateAnimator(input, targetSpeed, jumpedThisFrame);
    }

    private void UpdateAnimator(Vector2 input, float targetSpeed, bool jumpedThisFrame)
    {
        if (animator == null) return;

        // Floats and bools sync continuously through NetworkAnimator — set them on the local Animator.
        animator.SetFloat(MoveXHash, input.x * targetSpeed, animationDamping, Time.deltaTime);
        animator.SetFloat(MoveYHash, input.y * targetSpeed, animationDamping, Time.deltaTime);
        animator.SetBool(IsGroundedHash, isGrounded);

        // Triggers must go through NetworkAnimator.SetTrigger() — direct Animator.SetTrigger()
        // only fires locally and remote clients will never see it.
        if (jumpedThisFrame)
        {
            if (networkAnimator != null)
                networkAnimator.SetTrigger(JumpHash);
            else
                animator.SetTrigger(JumpHash);
        }
    }

    private void OnDrawGizmosSelected()
    {
        if (groundCheck == null) return;
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(groundCheck.position, groundCheckRadius);
    }
}
