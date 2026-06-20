using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;

public sealed class PlayerInteractionInput : MonoBehaviour
{
    public static PlayerInteractionInput Instance { get; private set; }

    public static event Action<PlayerInteractionInput> InstanceReady;

    public event Action SearchPressed;
    public event Action PickupPressed;
    public event Action ListenPressed;
    public event Action HidePressed;
    public event Action DoorInteractPressed;

    [Header("Input Actions")]
    [SerializeField] private InputActionReference searchAction;
    [SerializeField] private InputActionReference pickupAction;
    [SerializeField] private InputActionReference listenAction;
    [SerializeField] private InputActionReference hideAction;
    [SerializeField] private InputActionReference doorInteractAction;

    [Header("Debug")]
    [SerializeField] private bool enableDebugLogs = true;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning(
                $"Multiple {nameof(PlayerInteractionInput)} instances found. Destroying duplicate on {name}.",
                this);
            Destroy(gameObject);
            return;
        }

        Instance = this;

        if (enableDebugLogs)
        {
            Debug.Log($"{nameof(PlayerInteractionInput)} initialized on {name}.", this);
        }

        InstanceReady?.Invoke(this);
    }

    private void Start()
    {
        AutoBindDoorLocks();
    }

    private void OnEnable()
    {
        if (doorInteractAction == null)
        {
            doorInteractAction = ResolveDoorInteractAction();
        }

        BindAction(searchAction, OnSearchPerformed, nameof(searchAction));
        BindAction(pickupAction, OnPickupPerformed, nameof(pickupAction));
        BindAction(listenAction, OnListenPerformed, nameof(listenAction));
        BindAction(hideAction, OnHidePerformed, nameof(hideAction));
        BindAction(doorInteractAction, OnDoorInteractPerformed, nameof(doorInteractAction));
    }

    private void OnDisable()
    {
        UnbindAction(searchAction, OnSearchPerformed);
        UnbindAction(pickupAction, OnPickupPerformed);
        UnbindAction(listenAction, OnListenPerformed);
        UnbindAction(hideAction, OnHidePerformed);
        UnbindAction(doorInteractAction, OnDoorInteractPerformed);
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void BindAction(
        InputActionReference actionReference,
        Action<InputAction.CallbackContext> callback,
        string actionNameForLog)
    {
        if (actionReference == null)
        {
            Debug.LogWarning($"{nameof(PlayerInteractionInput)}: {actionNameForLog} is not assigned.", this);
            return;
        }

        if (actionReference.action == null)
        {
            Debug.LogWarning($"{nameof(PlayerInteractionInput)}: {actionNameForLog}.action is null.", this);
            return;
        }

        actionReference.action.performed += callback;
        actionReference.action.Enable();

        if (enableDebugLogs)
        {
            Debug.Log($"{nameof(PlayerInteractionInput)}: bound and enabled action {actionReference.action.name}.", this);
        }
    }

    private void UnbindAction(
        InputActionReference actionReference,
        Action<InputAction.CallbackContext> callback)
    {
        if (actionReference == null || actionReference.action == null)
        {
            return;
        }

        actionReference.action.performed -= callback;
        actionReference.action.Disable();
    }

    private void OnSearchPerformed(InputAction.CallbackContext context)
    {
        if (enableDebugLogs)
        {
            Debug.Log($"Search Action triggered. Control={context.control?.path}", this);
        }

        SearchPressed?.Invoke();
    }

    private void OnPickupPerformed(InputAction.CallbackContext context)
    {
        if (enableDebugLogs)
        {
            Debug.Log($"Pickup Action triggered. Control={context.control?.path}", this);
        }

        PickupPressed?.Invoke();
    }

    private void OnListenPerformed(InputAction.CallbackContext context)
    {
        if (enableDebugLogs)
        {
            Debug.Log($"Listen Action triggered. Control={context.control?.path}", this);
        }

        ListenPressed?.Invoke();
    }

    private void OnHidePerformed(InputAction.CallbackContext context)
    {
        if (enableDebugLogs)
        {
            Debug.Log($"Hide Action triggered. Control={context.control?.path}", this);
        }

        HidePressed?.Invoke();
    }

    private void OnDoorInteractPerformed(InputAction.CallbackContext context)
    {
        if (enableDebugLogs)
        {
            Debug.Log($"Door Interact Action triggered. Control={context.control?.path}", this);
        }

        DoorInteractPressed?.Invoke();
    }

    private InputActionReference ResolveDoorInteractAction()
    {
        InputActionAsset asset = GetActionAsset();
        if (asset == null)
        {
            Debug.LogWarning($"{nameof(PlayerInteractionInput)}: unable to resolve Open/Close Door because no InputActionAsset is available.", this);
            return null;
        }

        InputAction action = asset.FindAction("Player/Open/Close Door", true);
        if (action == null)
        {
            Debug.LogWarning($"{nameof(PlayerInteractionInput)}: could not find action Player/Open/Close Door.", this);
            return null;
        }

        return InputActionReference.Create(action);
    }

    private InputActionAsset GetActionAsset()
    {
        if (searchAction != null && searchAction.action != null)
        {
            return searchAction.action.actionMap?.asset;
        }

        if (pickupAction != null && pickupAction.action != null)
        {
            return pickupAction.action.actionMap?.asset;
        }

        if (listenAction != null && listenAction.action != null)
        {
            return listenAction.action.actionMap?.asset;
        }

        if (hideAction != null && hideAction.action != null)
        {
            return hideAction.action.actionMap?.asset;
        }

        return null;
    }

    private void AutoBindDoorLocks()
    {
        string[] rootNames = { "DoorLock1", "DoorLock2", "DoorLock3", "DoorLock4" };
        Type controllerType = ResolveTypeByName("DoorLockController");
        if (controllerType == null || !typeof(MonoBehaviour).IsAssignableFrom(controllerType))
        {
            Debug.LogWarning(
                $"{nameof(PlayerInteractionInput)}: could not resolve DoorLockController, auto-bind skipped.",
                this);
            return;
        }

        for (int i = 0; i < rootNames.Length; i++)
        {
            GameObject root = GameObject.Find(rootNames[i]);
            if (root == null || root.GetComponent(controllerType) != null)
            {
                continue;
            }

            root.AddComponent(controllerType);
        }
    }

    private static Type ResolveTypeByName(string typeName)
    {
        Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
        for (int i = 0; i < assemblies.Length; i++)
        {
            Assembly assembly = assemblies[i];

            Type directType = assembly.GetType(typeName);
            if (directType != null)
            {
                return directType;
            }

            Type[] types;
            try
            {
                types = assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException exception)
            {
                types = exception.Types;
            }

            for (int j = 0; j < types.Length; j++)
            {
                Type candidate = types[j];
                if (candidate != null && candidate.Name == typeName)
                {
                    return candidate;
                }
            }
        }

        return null;
    }
}
