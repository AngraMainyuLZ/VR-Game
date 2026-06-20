using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public sealed class SearchableCabinet : MonoBehaviour
{
    // True while the player is hidden inside any cabinet. Zombies read this to suppress detection.
    public static bool IsPlayerHidden { get; private set; }

    [Header("Prompt")]
    [SerializeField] private string promptMessage = "press A to search";
    [SerializeField] private string pickupPromptMessage = "press B to pick up";
    [SerializeField] private string hidePromptMessage = "press Hide to hide";
    [SerializeField] private string leavePromptMessage = "press Hide to leave";

    [Header("Door")]
    [SerializeField] private Transform doorPivot;
    [SerializeField] private Vector3 openRotationOffsetEuler = new Vector3(0f, -90f, 0f);
    [SerializeField] private float openDuration = 0.6f;

    [Header("Hide")]
    [SerializeField] private float blackoutFadeDuration = 0.15f;
    [SerializeField] private bool autoFindLocomotionBehaviours = true;
    [SerializeField] private string playerTag = "Player";

    [Header("Key")]
    [SerializeField] private bool hasKeyOnStart;
    [SerializeField] private GameObject keyObject;

    [Header("Behavior")]
    [SerializeField] private bool onlyOpenOnce = true;
    [SerializeField] private string highlightTargetName = "SM_Bookshelf (99)";

    [Header("Debug")]
    [SerializeField] private bool enableDebugLogs = true;

    private bool playerInRange;
    private bool hasOpened;
    private bool isAnimating;
    private bool subscribedToInput;
    private bool keyAvailable;
    private bool isHidden;
    private bool canExitHide;
    private InteractionOutline interactionOutline;
    private InteractionOutline keyInteractionOutline;

    private Quaternion closedLocalRotation;
    private Quaternion openedLocalRotation;
    private CanvasGroup blackoutGroup;
    private RawImage blackoutImage;
    private readonly List<Behaviour> locomotionBehaviours = new List<Behaviour>();
    private readonly List<bool> locomotionInitialEnabledStates = new List<bool>();

    private void Awake()
    {
        if (doorPivot == null)
        {
            Debug.LogError($"{nameof(SearchableCabinet)} on {name}: Door Pivot is not assigned.", this);
            return;
        }

        closedLocalRotation = doorPivot.localRotation;
        openedLocalRotation = closedLocalRotation * Quaternion.Euler(openRotationOffsetEuler);

        keyAvailable = hasKeyOnStart;
        SetKeyObjectActive(keyAvailable);
        interactionOutline = gameObject.GetComponent<InteractionOutline>();
        if (interactionOutline == null)
        {
            interactionOutline = gameObject.AddComponent<InteractionOutline>();
        }
        // The interaction trigger is separate from the authored bookshelf visual. Bind the outline
        // to the uniquely renamed interactive cabinet so neighbouring bookshelves stay unlit.
        GameObject highlightTarget = GameObject.Find(highlightTargetName);
        Transform cabinetHighlightRoot = highlightTarget != null ? highlightTarget.transform : doorPivot;
        // Include every LOD child (including SM_Bookshelf_LOD1), because the active renderer changes
        // with viewing distance. The unique (99) root keeps the effect scoped to this bookshelf.
        interactionOutline.Configure(cabinetHighlightRoot, keyObject != null ? keyObject.transform : null);

        if (keyObject != null)
        {
            keyInteractionOutline = keyObject.GetComponent<InteractionOutline>();
            if (keyInteractionOutline == null)
            {
                keyInteractionOutline = keyObject.AddComponent<InteractionOutline>();
            }
            keyInteractionOutline.Configure(keyObject.transform);
        }

        CacheLocomotionBehaviours();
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
        SetHighlights(false, false);
    }

    private void HandleInputInstanceReady(PlayerInteractionInput input)
    {
        SubscribeToInput(input);
    }

    private void SubscribeToInput(PlayerInteractionInput input)
    {
        if (subscribedToInput || input == null)
        {
            return;
        }

        input.SearchPressed += HandleSearchPressed;
        input.PickupPressed += HandlePickupPressed;
        input.HidePressed += HandleHidePressed;
        subscribedToInput = true;
    }

    private void UnsubscribeFromInput()
    {
        if (!subscribedToInput)
        {
            return;
        }

        if (PlayerInteractionInput.Instance != null)
        {
            PlayerInteractionInput.Instance.SearchPressed -= HandleSearchPressed;
            PlayerInteractionInput.Instance.PickupPressed -= HandlePickupPressed;
            PlayerInteractionInput.Instance.HidePressed -= HandleHidePressed;
        }

        subscribedToInput = false;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!IsPlayer(other))
        {
            return;
        }

        playerInRange = true;
        RefreshPrompt();
    }

    private void OnTriggerExit(Collider other)
    {
        if (!IsPlayer(other))
        {
            return;
        }

        playerInRange = false;
        SetHighlights(false, false);

        if (InteractionPromptUI.Instance != null)
        {
            InteractionPromptUI.Instance.Hide();
        }
    }

    private void HandleSearchPressed()
    {
        if (!playerInRange || isAnimating || isHidden)
        {
            return;
        }

        if (onlyOpenOnce && hasOpened)
        {
            RefreshPrompt();
            return;
        }

        if (doorPivot == null)
        {
            return;
        }

        hasOpened = true;

        if (InteractionPromptUI.Instance != null)
        {
            InteractionPromptUI.Instance.Hide();
        }

        StartCoroutine(OpenDoorRoutine());
    }

    private void HandlePickupPressed()
    {
        if (!playerInRange || !hasOpened || isAnimating || isHidden || !keyAvailable)
        {
            return;
        }

        keyAvailable = false;
        SetKeyObjectActive(false);

        if (PlayerInventory.Instance != null)
        {
            PlayerInventory.Instance.CollectKey();
        }

        RefreshPrompt();
    }

    private void HandleHidePressed()
    {
        if (isAnimating)
        {
            return;
        }

        if (isHidden)
        {
            if (canExitHide)
            {
                StartCoroutine(ExitHideRoutine());
            }

            return;
        }

        if (!playerInRange || !CanStartHide())
        {
            return;
        }

        StartCoroutine(EnterHideRoutine());
    }

    private IEnumerator OpenDoorRoutine()
    {
        isAnimating = true;

        Quaternion startRotation = doorPivot.localRotation;
        Quaternion targetRotation = openedLocalRotation;

        float elapsed = 0f;

        while (elapsed < openDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / openDuration);
            float easedT = t * t * (3f - 2f * t);
            doorPivot.localRotation = Quaternion.Slerp(startRotation, targetRotation, easedT);
            yield return null;
        }

        doorPivot.localRotation = targetRotation;
        isAnimating = false;
        RefreshPrompt();
    }

    private IEnumerator EnterHideRoutine()
    {
        isAnimating = true;
        canExitHide = false;
        HidePrompt();
        SetLocomotionEnabled(false);
        yield return FadeBlackout(1f);
        yield return AnimateDoorTo(closedLocalRotation);
        isHidden = true;

        // Player is now hidden: zombies must not detect or chase until they leave.
        IsPlayerHidden = true;

        // No listen stage anymore, so the player can leave immediately.
        canExitHide = true;
        isAnimating = false;
        RefreshPrompt();
    }

    private IEnumerator ExitHideRoutine()
    {
        isAnimating = true;

        // Player is leaving the hiding spot: zombies can detect them again.
        IsPlayerHidden = false;

        HidePrompt();
        yield return AnimateDoorTo(openedLocalRotation);
        yield return FadeBlackout(0f);
        SetLocomotionEnabled(true);
        isHidden = false;
        canExitHide = false;
        isAnimating = false;
        RefreshPrompt();
    }

    private void RefreshPrompt()
    {
        bool highlightKey = playerInRange && !isAnimating && !isHidden && HasPickupAvailable();
        bool highlightCabinet = ShouldHighlightCabinet();
        SetHighlights(highlightCabinet, highlightKey);

        if (InteractionPromptUI.Instance == null)
        {
            return;
        }

        if (isHidden)
        {
            if (isAnimating)
            {
                InteractionPromptUI.Instance.Hide();
                return;
            }

            InteractionPromptUI.Instance.Show(leavePromptMessage);
            return;
        }

        if (!playerInRange)
        {
            InteractionPromptUI.Instance.Hide();
            return;
        }

        if (!hasOpened || isAnimating)
        {
            InteractionPromptUI.Instance.Show(promptMessage);
            return;
        }

        if (HasPickupAvailable())
        {
            InteractionPromptUI.Instance.Show(pickupPromptMessage);
            return;
        }

        if (CanStartHide())
        {
            InteractionPromptUI.Instance.Show(hidePromptMessage);
            return;
        }

        InteractionPromptUI.Instance.Hide();
    }

    private bool HasPickupAvailable()
    {
        if (!keyAvailable)
        {
            return false;
        }

        if (PlayerInventory.Instance != null && PlayerInventory.Instance.HasKey)
        {
            return false;
        }

        return true;
    }

    private bool CanStartHide()
    {
        return hasOpened && PlayerInventory.Instance != null && PlayerInventory.Instance.HasKey;
    }

    private bool ShouldHighlightCabinet()
    {
        if (isHidden)
        {
            return !isAnimating && canExitHide;
        }

        if (!playerInRange || isAnimating)
        {
            return false;
        }

        return !hasOpened || CanStartHide();
    }

    private void SetKeyObjectActive(bool isActive)
    {
        if (keyObject != null)
        {
            keyObject.SetActive(isActive);
        }
    }

    private void HidePrompt()
    {
        if (InteractionPromptUI.Instance != null)
        {
            InteractionPromptUI.Instance.Hide();
        }
    }

    private void SetHighlights(bool cabinetHighlighted, bool keyHighlighted)
    {
        if (interactionOutline != null)
        {
            interactionOutline.SetHighlighted(cabinetHighlighted);
        }

        if (keyInteractionOutline != null)
        {
            keyInteractionOutline.SetHighlighted(keyHighlighted);
        }
    }

    private IEnumerator FadeBlackout(float targetAlpha)
    {
        EnsureBlackoutOverlay();

        if (blackoutGroup == null)
        {
            yield break;
        }

        float startAlpha = blackoutGroup.alpha;
        float elapsed = 0f;
        float duration = Mathf.Max(0.01f, blackoutFadeDuration);

        blackoutGroup.gameObject.SetActive(true);
        blackoutGroup.blocksRaycasts = targetAlpha > 0f;
        blackoutGroup.interactable = false;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            blackoutGroup.alpha = Mathf.Lerp(startAlpha, targetAlpha, t);
            yield return null;
        }

        blackoutGroup.alpha = targetAlpha;
        blackoutGroup.blocksRaycasts = targetAlpha > 0f;

        if (targetAlpha <= 0f)
        {
            blackoutGroup.gameObject.SetActive(false);
        }
    }

    private IEnumerator AnimateDoorTo(Quaternion targetRotation)
    {
        if (doorPivot == null)
        {
            yield break;
        }

        Quaternion startRotation = doorPivot.localRotation;
        float elapsed = 0f;

        while (elapsed < openDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / openDuration);
            float easedT = t * t * (3f - 2f * t);
            doorPivot.localRotation = Quaternion.Slerp(startRotation, targetRotation, easedT);
            yield return null;
        }

        doorPivot.localRotation = targetRotation;
    }

    private void EnsureBlackoutOverlay()
    {
        if (blackoutGroup != null)
        {
            return;
        }

        Camera targetCamera = Camera.main != null ? Camera.main : FindObjectOfType<Camera>();
        if (targetCamera == null)
        {
            Debug.LogWarning($"{nameof(SearchableCabinet)} on {name}: Cannot find a Camera for blackout overlay.", this);
            return;
        }

        GameObject overlayObject = new GameObject(
            "CabinetBlackoutOverlay",
            typeof(RectTransform),
            typeof(Canvas),
            typeof(CanvasGroup),
            typeof(CanvasRenderer),
            typeof(RawImage));

        overlayObject.layer = targetCamera.gameObject.layer;
        overlayObject.transform.SetParent(targetCamera.transform, false);
        overlayObject.transform.localPosition = new Vector3(0f, 0f, targetCamera.nearClipPlane + 0.01f);
        overlayObject.transform.localRotation = Quaternion.identity;
        overlayObject.transform.localScale = Vector3.one;

        RectTransform rectTransform = overlayObject.GetComponent<RectTransform>();
        rectTransform.anchorMin = Vector2.zero;
        rectTransform.anchorMax = Vector2.one;
        rectTransform.offsetMin = Vector2.zero;
        rectTransform.offsetMax = Vector2.zero;
        rectTransform.sizeDelta = new Vector2(2f, 2f);

        Canvas canvas = overlayObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = targetCamera;
        canvas.overrideSorting = true;
        canvas.sortingOrder = short.MaxValue;

        if (targetCamera.orthographic)
        {
            rectTransform.sizeDelta = new Vector2(targetCamera.orthographicSize * 2f, targetCamera.orthographicSize * 2f);
        }

        blackoutGroup = overlayObject.GetComponent<CanvasGroup>();
        blackoutImage = overlayObject.GetComponent<RawImage>();
        blackoutImage.texture = Texture2D.whiteTexture;
        blackoutImage.color = Color.black;
        blackoutImage.raycastTarget = false;
        blackoutGroup.alpha = 0f;
        blackoutGroup.blocksRaycasts = false;
        blackoutGroup.interactable = false;
        overlayObject.SetActive(false);
    }

    private void CacheLocomotionBehaviours()
    {
        locomotionBehaviours.Clear();
        locomotionInitialEnabledStates.Clear();

        if (!autoFindLocomotionBehaviours)
        {
            return;
        }

        GameObject playerRoot = GameObject.FindGameObjectWithTag(playerTag);
        if (playerRoot == null)
        {
            return;
        }

        Behaviour[] behaviours = playerRoot.GetComponentsInChildren<Behaviour>(true);
        for (int i = 0; i < behaviours.Length; i++)
        {
            Behaviour behaviour = behaviours[i];
            if (behaviour == null)
            {
                continue;
            }

            if (!IsLocomotionBehaviour(behaviour))
            {
                continue;
            }

            locomotionBehaviours.Add(behaviour);
            locomotionInitialEnabledStates.Add(behaviour.enabled);
        }
    }

    private void SetLocomotionEnabled(bool isEnabled)
    {
        for (int i = 0; i < locomotionBehaviours.Count; i++)
        {
            Behaviour behaviour = locomotionBehaviours[i];
            if (behaviour == null)
            {
                continue;
            }

            behaviour.enabled = isEnabled ? locomotionInitialEnabledStates[i] : false;
        }
    }

    private static bool IsLocomotionBehaviour(Behaviour behaviour)
    {
        string typeName = behaviour.GetType().Name;

        if (typeName.IndexOf("MoveProvider", System.StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return true;
        }

        if (typeName.IndexOf("TurnProvider", System.StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return true;
        }

        if (typeName.IndexOf("TeleportationProvider", System.StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return true;
        }

        if (typeName.IndexOf("JumpGravityMotor", System.StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return true;
        }

        return false;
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

    private void OnDestroy()
    {
        if (isHidden)
        {
            SetLocomotionEnabled(true);
            IsPlayerHidden = false;
        }
    }
}
