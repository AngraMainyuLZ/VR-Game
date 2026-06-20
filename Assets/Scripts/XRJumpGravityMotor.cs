using UnityEngine;
using UnityEngine.InputSystem;
using Unity.XR.CoreUtils;

/// <summary>
/// Jump + gravity motor for XR Interaction Toolkit 2.6.x.
/// 
/// Attach this script to the XR Origin root object.
/// 
/// Requirements:
/// - XROrigin
/// - CharacterController
/// 
/// Recommended setup:
/// - Continuous Move Provider handles horizontal movement.
/// - Continuous Move Provider.Use Gravity = false.
/// - This script handles vertical gravity and jumping.
/// </summary>
[RequireComponent(typeof(XROrigin))]
[RequireComponent(typeof(CharacterController))]
public sealed class XRJumpGravityMotor : MonoBehaviour
{
    [Header("Input")]
    [Tooltip("Button action for jump, for example <XRController>{RightHand}/primaryButton.")]
    [SerializeField]
    private InputActionReference jumpAction;

    [Header("Jump")]
    [SerializeField]
    private float jumpHeight = 1.1f;

    [Header("Gravity")]
    [SerializeField]
    private float gravity = -9.81f;

    [Tooltip("Small downward velocity used while grounded to keep the controller attached to the floor.")]
    [SerializeField]
    private float groundedStickVelocity = -2f;

    [Header("Ground Check")]
    [Tooltip("Layers considered as ground. Usually Environment, Default, or your level collision layer.")]
    [SerializeField]
    private LayerMask groundLayers = ~0;

    [Tooltip("How far below the CharacterController bottom we check for ground.")]
    [SerializeField]
    private float groundProbeDistance = 0.12f;

    [Tooltip("Slightly smaller than CharacterController radius to avoid false positives on walls.")]
    [SerializeField]
    private float groundProbeRadiusScale = 0.9f;

    [Header("Debug")]
    [SerializeField]
    private bool drawGroundProbe = true;

    [SerializeField]
    private bool logGroundState = false;

    private CharacterController characterController;
    private float verticalVelocity;
    private bool wasGroundedLastFrame;

    private void Awake()
    {
        characterController = GetComponent<CharacterController>();
    }

    private void OnEnable()
    {
        if (jumpAction != null)
        {
            jumpAction.action.Enable();
        }
    }

    private void OnDisable()
    {
        if (jumpAction != null)
        {
            jumpAction.action.Disable();
        }
    }

    private void Update()
    {
        ApplyJumpAndGravity();
    }

    private void ApplyJumpAndGravity()
    {
        bool grounded = IsGrounded();

        if (logGroundState && grounded != wasGroundedLastFrame)
        {
            Debug.Log($"XR grounded changed: {grounded}", this);
            wasGroundedLastFrame = grounded;
        }

        if (grounded && verticalVelocity < 0f)
        {
            // Keep a small downward velocity so CharacterController stays snapped to slopes/floors.
            verticalVelocity = groundedStickVelocity;
        }

        if (grounded && WasJumpPressedThisFrame())
        {
            // Kinematic equation: v = sqrt(2 * g * h)
            verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
        }

        verticalVelocity += gravity * Time.deltaTime;

        Vector3 verticalMove = Vector3.up * verticalVelocity * Time.deltaTime;

        // Use CharacterController.Move so ceilings/floors still collide.
        CollisionFlags flags = characterController.Move(verticalMove);

        // If we hit a ceiling while moving upward, cancel upward velocity.
        if ((flags & CollisionFlags.Above) != 0 && verticalVelocity > 0f)
        {
            verticalVelocity = 0f;
        }
    }

    private bool WasJumpPressedThisFrame()
    {
        return jumpAction != null && jumpAction.action.WasPressedThisFrame();
    }

    private bool IsGrounded()
    {
        // CharacterController.isGrounded is only updated after CharacterController.Move,
        // but it is still useful as one of multiple grounding signals.
        if (characterController.isGrounded)
        {
            return true;
        }

        GetGroundProbe(out Vector3 origin, out float radius, out float distance);

        return Physics.SphereCast(
            origin,
            radius,
            Vector3.down,
            out _,
            distance,
            groundLayers,
            QueryTriggerInteraction.Ignore
        );
    }

    private void GetGroundProbe(out Vector3 origin, out float radius, out float distance)
    {
        Vector3 worldCenter = transform.TransformPoint(characterController.center);

        float controllerRadius = characterController.radius;
        float controllerHalfHeight = Mathf.Max(characterController.height * 0.5f, controllerRadius);

        // Bottom sphere center of the CharacterController capsule in world space.
        Vector3 bottomSphereCenter = worldCenter + Vector3.down * (controllerHalfHeight - controllerRadius);

        radius = Mathf.Max(0.03f, controllerRadius * groundProbeRadiusScale);

        // Start slightly above the bottom sphere center so the cast can detect very close ground reliably.
        origin = bottomSphereCenter + Vector3.up * 0.03f;

        distance = groundProbeDistance + 0.03f;
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        if (!drawGroundProbe)
        {
            return;
        }

        CharacterController controller = GetComponent<CharacterController>();

        if (controller == null)
        {
            return;
        }

        Vector3 worldCenter = transform.TransformPoint(controller.center);

        float controllerRadius = controller.radius;
        float controllerHalfHeight = Mathf.Max(controller.height * 0.5f, controllerRadius);

        Vector3 bottomSphereCenter = worldCenter + Vector3.down * (controllerHalfHeight - controllerRadius);

        float radius = Mathf.Max(0.03f, controllerRadius * groundProbeRadiusScale);
        Vector3 origin = bottomSphereCenter + Vector3.up * 0.03f;
        Vector3 end = origin + Vector3.down * (groundProbeDistance + 0.03f);

        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(origin, radius);

        Gizmos.color = Color.green;
        Gizmos.DrawWireSphere(end, radius);

        Gizmos.color = Color.cyan;
        Gizmos.DrawLine(origin, end);
    }
#endif
}