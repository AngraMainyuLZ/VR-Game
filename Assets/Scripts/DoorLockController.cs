using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public sealed class DoorLockController : MonoBehaviour
{
    [Header("Prompt")]
    [SerializeField] private string lockedPromptMessage = "press X to Open/Close Door";

    [Header("Movement")]
    [SerializeField] private float moveDuration = 0.5f;
    [SerializeField] private float closedOffsetY = -4.5f;

    [Header("Defaults")]
    [SerializeField] private bool startOpen;

    [Header("External Trigger")]
    [Tooltip("When true, this door can only be opened by another object (e.g. the clock switch) calling OpenByExternalTrigger(). The normal walk-up key prompt and manual toggle are disabled.")]
    [SerializeField] private bool externalTriggerOnly;

    private DoorState doorState;
    private int playerZoneCount;
    private InteractionOutline interactionOutline;

    private void Awake()
    {
        doorState = GetComponentInChildren<DoorState>();
        if (doorState == null)
        {
            Transform doorTransform = FindDoorTransform();
            if (doorTransform == null)
            {
                Debug.LogError($"{nameof(DoorLockController)} on {name}: cannot find child object named 'door'.", this);
                enabled = false;
                return;
            }

            doorState = doorTransform.gameObject.AddComponent<DoorState>();
        }

        doorState.Initialize(moveDuration, closedOffsetY, startOpen);
        interactionOutline = gameObject.GetComponent<InteractionOutline>();
        if (interactionOutline == null)
        {
            interactionOutline = gameObject.AddComponent<InteractionOutline>();
        }

        CacheInteractionZones();
        RefreshPrompt();
    }

    private void OnEnable()
    {
        PlayerInteractionInput.InstanceReady += HandleInputInstanceReady;

        if (PlayerInteractionInput.Instance != null)
        {
            SubscribeToInput(PlayerInteractionInput.Instance);
        }
    }

    private void OnDisable()
    {
        PlayerInteractionInput.InstanceReady -= HandleInputInstanceReady;
        UnsubscribeFromInput();
        HidePrompt();
        SetHighlighted(false);
    }

    private void HandleInputInstanceReady(PlayerInteractionInput input)
    {
        SubscribeToInput(input);
    }

    private void SubscribeToInput(PlayerInteractionInput input)
    {
        if (input == null)
        {
            return;
        }

        input.DoorInteractPressed += HandleDoorInteractPressed;
    }

    private void UnsubscribeFromInput()
    {
        if (PlayerInteractionInput.Instance != null)
        {
            PlayerInteractionInput.Instance.DoorInteractPressed -= HandleDoorInteractPressed;
        }
    }

    private void HandleDoorInteractPressed()
    {
        if (!CanInteract())
        {
            return;
        }

        doorState.Toggle();
        RefreshPrompt();
    }

    private void CacheInteractionZones()
    {
        Collider[] colliders = GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < colliders.Length; i++)
        {
            Collider collider = colliders[i];
            if (collider == null || collider.transform == doorState.transform)
            {
                continue;
            }

            if (collider is BoxCollider)
            {
                collider.isTrigger = true;

                DoorZone zone = collider.GetComponent<DoorZone>();
                if (zone == null)
                {
                    zone = collider.gameObject.AddComponent<DoorZone>();
                }

                zone.Bind(this);
            }
        }
    }

    private bool CanInteract()
    {
        return !externalTriggerOnly
            && playerZoneCount > 0
            && PlayerInventory.Instance != null
            && PlayerInventory.Instance.HasKey
            && doorState != null
            && !doorState.IsMoving;
    }

    /// <summary>Configure this door so it can only be opened by another object (e.g. the clock switch).</summary>
    public void SetExternalTriggerOnly(bool value)
    {
        externalTriggerOnly = value;
        RefreshPrompt();
    }

    /// <summary>Open the door from an external switch, bypassing the walk-up key prompt. No-op if already open or moving.</summary>
    public void OpenByExternalTrigger()
    {
        if (doorState == null)
        {
            return;
        }

        doorState.Open();
        RefreshPrompt();
    }

    /// <summary>Snap the door shut immediately, overriding an authored startOpen=true value.</summary>
    public void ForceClosedImmediate()
    {
        if (doorState == null)
        {
            return;
        }

        doorState.SetClosedImmediate();
        RefreshPrompt();
    }

    private void RefreshPrompt()
    {
        if (InteractionPromptUI.Instance == null)
        {
            SetHighlighted(CanInteract());
            return;
        }

        bool canInteract = CanInteract();
        SetHighlighted(canInteract);
        if (!canInteract)
        {
            InteractionPromptUI.Instance.Hide();
            return;
        }

        InteractionPromptUI.Instance.Show(lockedPromptMessage);
    }

    private void HidePrompt()
    {
        if (InteractionPromptUI.Instance != null)
        {
            InteractionPromptUI.Instance.Hide();
        }
    }

    private void SetHighlighted(bool highlighted)
    {
        if (interactionOutline != null)
        {
            interactionOutline.SetHighlighted(highlighted);
        }
    }

    private Transform FindDoorTransform()
    {
        Transform directChild = transform.Find("door");
        if (directChild != null)
        {
            return directChild;
        }

        for (int i = 0; i < transform.childCount; i++)
        {
            Transform child = transform.GetChild(i);
            if (child.name.IndexOf("door", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return child;
            }
        }

        return null;
    }

    private static bool IsPlayer(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            return true;
        }

        Transform current = other.transform.parent;
        while (current != null)
        {
            if (current.CompareTag("Player"))
            {
                return true;
            }

            current = current.parent;
        }

        return false;
    }

    internal void NotifyPlayerEnteredZone()
    {
        playerZoneCount++;
        RefreshPrompt();
    }

    internal void NotifyPlayerExitedZone()
    {
        playerZoneCount = Mathf.Max(0, playerZoneCount - 1);
        RefreshPrompt();
    }
}

public sealed class DoorState : MonoBehaviour
{
    private const string DoorSoundResource = "Audio/door";

    [SerializeField] private float moveDuration = 0.5f;
    [SerializeField] private float closedOffsetY = -4.5f;
    [SerializeField] private bool startOpen;

    public bool IsMoving { get; private set; }

    private Transform doorTransform;
    private Vector3 openLocalPosition;
    private Vector3 closedLocalPosition;
    private Quaternion doorLocalRotation;
    private bool initialized;
    private bool doorOpen;
    private AudioSource doorAudioSource;
    private static AudioClip doorSoundClip;

    public void Initialize(float duration, float offsetY, bool initialOpen)
    {
        moveDuration = duration;
        closedOffsetY = offsetY;
        startOpen = initialOpen;

        if (initialized)
        {
            return;
        }

        doorTransform = transform;
        openLocalPosition = doorTransform.localPosition;
        closedLocalPosition = openLocalPosition + new Vector3(0f, closedOffsetY, 0f);
        doorLocalRotation = doorTransform.localRotation;
        doorOpen = startOpen;
        ApplyDoorPoseImmediate(doorOpen ? openLocalPosition : closedLocalPosition);
        initialized = true;
    }

    public bool IsOpen => doorOpen;

    public void Toggle()
    {
        if (IsMoving || !initialized)
        {
            return;
        }

        doorOpen = !doorOpen;
        PlayDoorSound();
        StopAllCoroutines();
        StartCoroutine(MoveDoorRoutine(doorOpen ? openLocalPosition : closedLocalPosition));
    }

    /// <summary>Open the door. No-op if already open, moving, or not yet initialized.</summary>
    public void Open()
    {
        if (IsMoving || !initialized || doorOpen)
        {
            return;
        }

        doorOpen = true;
        PlayDoorSound();
        StopAllCoroutines();
        StartCoroutine(MoveDoorRoutine(openLocalPosition));
    }

    /// <summary>Snap the door to its closed pose instantly (overrides a startOpen=true authored value).</summary>
    public void SetClosedImmediate()
    {
        if (!initialized)
        {
            return;
        }

        StopAllCoroutines();
        IsMoving = false;
        doorOpen = false;
        ApplyDoorPoseImmediate(closedLocalPosition);
    }

    private IEnumerator MoveDoorRoutine(Vector3 targetLocalPosition)
    {
        IsMoving = true;

        Vector3 startLocalPosition = doorTransform.localPosition;
        float elapsed = 0f;
        float duration = Mathf.Max(0.01f, moveDuration);

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float easedT = t * t * (3f - 2f * t);
            doorTransform.localPosition = Vector3.Lerp(startLocalPosition, targetLocalPosition, easedT);
            doorTransform.localRotation = doorLocalRotation;
            yield return null;
        }

        doorTransform.localPosition = targetLocalPosition;
        doorTransform.localRotation = doorLocalRotation;
        IsMoving = false;
    }

    private void ApplyDoorPoseImmediate(Vector3 localPosition)
    {
        doorTransform.localPosition = localPosition;
        doorTransform.localRotation = doorLocalRotation;
    }

    private void PlayDoorSound()
    {
        if (doorSoundClip == null)
        {
            doorSoundClip = Resources.Load<AudioClip>(DoorSoundResource);
        }

        if (doorSoundClip == null)
        {
            return;
        }

        if (doorAudioSource == null)
        {
            doorAudioSource = gameObject.AddComponent<AudioSource>();
            doorAudioSource.playOnAwake = false;
            doorAudioSource.spatialBlend = 1f;
            doorAudioSource.minDistance = 2f;
            doorAudioSource.maxDistance = 18f;
        }

        doorAudioSource.PlayOneShot(doorSoundClip);
    }
}

public sealed class DoorZone : MonoBehaviour
{
    private DoorLockController owner;

    public void Bind(DoorLockController controller)
    {
        owner = controller;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (owner == null || !IsPlayer(other))
        {
            return;
        }

        owner.NotifyPlayerEnteredZone();
    }

    private void OnTriggerExit(Collider other)
    {
        if (owner == null || !IsPlayer(other))
        {
            return;
        }

        owner.NotifyPlayerExitedZone();
    }

    private static bool IsPlayer(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            return true;
        }

        Transform current = other.transform.parent;
        while (current != null)
        {
            if (current.CompareTag("Player"))
            {
                return true;
            }

            current = current.parent;
        }

        return false;
    }
}
