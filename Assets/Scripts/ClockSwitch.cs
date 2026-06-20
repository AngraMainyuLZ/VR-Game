using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Makes the button (SM_Clock) behave like the cabinet's "search": when the player is close
/// enough, a press prompt appears, and pressing the same button used to open the cabinet
/// (the Search action) opens the linked door (DoorLock4) once and fires the alarm effects.
///
/// Proximity is measured against the head camera so it works on a real headset without
/// needing a trigger collider or a "Player"-tagged collider on the button.
/// </summary>
public sealed class ClockSwitch : MonoBehaviour
{
    public bool HasBeenUsed => used;

    [Header("Prompt")]
    [Tooltip("Shown when the player is near. Mirrors the cabinet's 'press A to ...' style (A = Search button).")]
    public string promptMessage = "press A to press button";

    [Header("Button Press Effects")]
    [Tooltip("Alarm sound played on press, loaded from Resources (e.g. Audio/alert).")]
    public string alertClipResource = "Audio/alert";

    [Tooltip("Zombie attack sound played on press, loaded from Resources.")]
    public string zombieAttackClipResource = "Audio/zombieattack1";

    [Tooltip("Volume for the press SFX (alert + zombie attack).")]
    public float pressSfxVolume = 1f;

    [Tooltip("Names of the alert Lights to flash on press.")]
    public string[] alertLightNames = { "alert1", "alert2" };

    [Tooltip("Intensity the alert lights flash to.")]
    public float alertLightIntensity = 10f;

    [Tooltip("Seconds the light stays on, then off. 0.5 = one full on/off blink per second.")]
    public float alertBlinkHalfPeriod = 0.5f;

    [Header("Proximity")]
    [Tooltip("Horizontal (XZ) distance in meters from the head within which the prompt and interaction are active. Height is ignored because the button is wall-mounted.")]
    public float activateRadius = 2.1f;

    [Header("Zombie 3 Breakout")]
    public string breakDoorClipResource = "Audio/breakdoor";
    public float breakDoorTrimStart = 0.5f;
    public float lockerOpenAtSeconds = 2f;
    public string breakoutLockerName = "locker_clean_c (1)";
    public float lockerDoorOpenAngle = -105f;
    public float lockerDoorOpenDuration = 0.45f;
    public string breakoutZombieName = "Zombie_3";
    public string sentryZombieName = "Zombie_4";
    public float firstStepDistance = 0.7f;
    public float firstStepDuration = 0.575f;
    public float finalThreeStepDistance = 2.1f;
    public float finalThreeStepDuration = 1.725f;

    [Header("Target")]
    [Tooltip("Name of the door GameObject this clock opens. Resolved lazily so it works after door controllers auto-bind.")]
    public string targetDoorName = "DoorLock4";

    [Header("Gating")]
    [Tooltip("If true, the clock only works after the player has the key (matches the 'after the key' flow).")]
    public bool requireKey = true;

    [Tooltip("If true, the clock can only be used once.")]
    public bool oneShot = true;

    private Transform head;
    private DoorLockController targetDoor;
    private AudioSource sfxSource;
    private AudioSource alarmSource;
    private bool subscribed;
    private bool used;
    private bool playerInRange;
    private bool promptShown;
    private bool breakoutStarted;
    private ZombieAI breakoutZombieAI;
    private ZombieAI sentryZombieAI;
    private InteractionOutline interactionOutline;

    private void Awake()
    {
        interactionOutline = gameObject.GetComponent<InteractionOutline>();
        if (interactionOutline == null)
        {
            interactionOutline = gameObject.AddComponent<InteractionOutline>();
        }

        StartCoroutine(PrepareBreakoutZombieRoutine());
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
        HidePromptIfShown();
        SetHighlighted(false);
    }

    private void HandleInputInstanceReady(PlayerInteractionInput input)
    {
        SubscribeToInput(input);
    }

    private void SubscribeToInput(PlayerInteractionInput input)
    {
        if (subscribed || input == null)
        {
            return;
        }

        input.SearchPressed += HandleSearchPressed;
        subscribed = true;
    }

    private void UnsubscribeFromInput()
    {
        if (!subscribed)
        {
            return;
        }

        if (PlayerInteractionInput.Instance != null)
        {
            PlayerInteractionInput.Instance.SearchPressed -= HandleSearchPressed;
        }

        subscribed = false;
    }

    private void Update()
    {
        Transform headTransform = ResolveHead();
        if (headTransform != null)
        {
            // The button is wall-mounted (SM_Clock sits ~5m up), so only the horizontal (XZ)
            // distance matters - the head's height must not push the player "out of range".
            Vector3 delta = headTransform.position - transform.position;
            delta.y = 0f;
            playerInRange = delta.sqrMagnitude <= activateRadius * activateRadius;
        }
        else
        {
            playerInRange = false;
        }

        bool shouldShow = CanUse();
        SetHighlighted(shouldShow);
        if (shouldShow == promptShown)
        {
            return;
        }

        promptShown = shouldShow;
        if (InteractionPromptUI.Instance == null)
        {
            return;
        }

        if (shouldShow)
        {
            InteractionPromptUI.Instance.Show(promptMessage);
        }
        else
        {
            InteractionPromptUI.Instance.Hide();
        }
    }

    private void HandleSearchPressed()
    {
        if (!CanUse())
        {
            return;
        }

        used = true;

        DoorLockController door = ResolveTargetDoor();
        if (door != null)
        {
            door.OpenByExternalTrigger();
        }
        else
        {
            Debug.LogWarning($"{nameof(ClockSwitch)} on {name}: target door '{targetDoorName}' not found.", this);
        }

        TriggerButtonEffects();
        StartBreakoutSequence();

        // Drop the prompt immediately; Update will keep it hidden because used == true.
        promptShown = false;
        HidePromptIfShown();
        SetHighlighted(false);
    }

    // Alarm: loop the alert siren, fire the zombie attack stinger once, then flash the alert lights.
    private void TriggerButtonEffects()
    {
        PlayLoopingAlert(alertClipResource);
        PlayOneShot2D(zombieAttackClipResource);
        StartAlertLights();
    }

    private void StartBreakoutSequence()
    {
        if (breakoutStarted)
        {
            return;
        }

        breakoutStarted = true;
        StartCoroutine(BreakoutSequenceRoutine());
    }

    private IEnumerator PrepareBreakoutZombieRoutine()
    {
        // ZombieRuntimeBootstrap configures Zombie_3 during Start; wait for that component first.
        for (int i = 0; i < 10 && (breakoutZombieAI == null || sentryZombieAI == null); i++)
        {
            ResolveEventZombies();
            if (breakoutZombieAI == null || sentryZombieAI == null)
            {
                yield return null;
            }
        }

        if (breakoutZombieAI != null)
        {
            breakoutZombieAI.PrepareStagedIdle();
        }
        if (sentryZombieAI != null)
        {
            sentryZombieAI.PrepareStagedIdle();
        }
    }

    private IEnumerator BreakoutSequenceRoutine()
    {
        ResolveEventZombies();
        if (breakoutZombieAI != null)
        {
            breakoutZombieAI.PrepareStagedIdle();
        }

        PlayBreakDoorClipTrimmed();
        yield return new WaitForSeconds(Mathf.Max(0f, lockerOpenAtSeconds));

        // Step out once while the locker is still closed, then burst the door open.
        yield return MoveZombieForwardRoutine(firstStepDistance, firstStepDuration);

        Transform lockerDoor = ResolveLockerDoor();
        if (lockerDoor != null)
        {
            StartCoroutine(OpenLockerDoorRoutine(lockerDoor));
        }

        PlayOneShot2D("Audio/shock");
        if (sentryZombieAI != null)
        {
            sentryZombieAI.ActivateStationarySentry();
        }
        yield return MoveZombieForwardRoutine(finalThreeStepDistance, finalThreeStepDuration);

        if (breakoutZombieAI != null)
        {
            breakoutZombieAI.BeginForcedChase();
        }
    }

    private void PlayBreakDoorClipTrimmed()
    {
        AudioClip clip = Resources.Load<AudioClip>(breakDoorClipResource);
        if (clip == null)
        {
            Debug.LogWarning($"{nameof(ClockSwitch)}: clip '{breakDoorClipResource}' not found.", this);
            return;
        }

        AudioSource source = EnsureSfxSource();
        source.Stop();
        source.clip = clip;
        source.loop = false;
        source.volume = pressSfxVolume;
        source.time = Mathf.Clamp(breakDoorTrimStart, 0f, Mathf.Max(0f, clip.length - 0.01f));
        source.Play();
    }

    private Transform ResolveLockerDoor()
    {
        GameObject locker = GameObject.Find(breakoutLockerName);
        if (locker == null)
        {
            Debug.LogWarning($"{nameof(ClockSwitch)}: locker '{breakoutLockerName}' not found.", this);
            return null;
        }

        Transform door = locker.transform.Find("door");
        if (door == null)
        {
            Debug.LogWarning($"{nameof(ClockSwitch)}: locker '{breakoutLockerName}' has no child 'door'.", locker);
        }

        return door;
    }

    private IEnumerator OpenLockerDoorRoutine(Transform door)
    {
        Quaternion startRotation = door.localRotation;
        Quaternion endRotation = startRotation * Quaternion.Euler(0f, lockerDoorOpenAngle, 0f);
        float elapsed = 0f;
        float duration = Mathf.Max(0.01f, lockerDoorOpenDuration);

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / duration));
            door.localRotation = Quaternion.Slerp(startRotation, endRotation, t);
            yield return null;
        }

        door.localRotation = endRotation;
    }

    private IEnumerator MoveZombieForwardRoutine(float distance, float moveDuration)
    {
        if (breakoutZombieAI == null)
        {
            yield break;
        }

        Transform zombie = breakoutZombieAI.transform;
        Animator zombieAnimator = zombie.GetComponentInChildren<Animator>(true);
        NavMeshAgent zombieAgent = zombie.GetComponent<NavMeshAgent>();
        bool agentWasEnabled = zombieAgent != null && zombieAgent.enabled;
        if (zombieAgent != null && zombieAgent.enabled)
        {
            if (zombieAgent.isOnNavMesh)
            {
                zombieAgent.ResetPath();
                zombieAgent.isStopped = true;
            }
            zombieAgent.enabled = false;
        }

        if (zombieAnimator != null)
        {
            zombieAnimator.Play("Z_Walk_InPlace", 0, 0f);
            zombieAnimator.Update(0f);
        }

        Vector3 start = zombie.position;
        Vector3 end = start + zombie.forward * Mathf.Max(0f, distance);
        float elapsed = 0f;
        float duration = Mathf.Max(0.01f, moveDuration);
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / duration));
            zombie.position = Vector3.Lerp(start, end, t);
            yield return null;
        }

        zombie.position = end;
        if (zombieAgent != null)
        {
            zombieAgent.enabled = agentWasEnabled;
            if (zombieAgent.enabled && NavMesh.SamplePosition(zombie.position, out NavMeshHit hit, 2f, NavMesh.AllAreas))
            {
                zombieAgent.Warp(hit.position);
            }
        }
    }

    private void ResolveEventZombies()
    {
        if (breakoutZombieAI == null)
        {
            GameObject zombie = GameObject.Find(breakoutZombieName);
            if (zombie != null)
            {
                breakoutZombieAI = zombie.GetComponent<ZombieAI>();
            }
        }

        if (sentryZombieAI == null)
        {
            GameObject zombie = GameObject.Find(sentryZombieName);
            if (zombie != null)
            {
                sentryZombieAI = zombie.GetComponent<ZombieAI>();
            }
        }
    }

    private void PlayLoopingAlert(string resourcePath)
    {
        if (string.IsNullOrEmpty(resourcePath))
        {
            return;
        }

        AudioClip clip = Resources.Load<AudioClip>(resourcePath);
        if (clip == null)
        {
            Debug.LogWarning($"{nameof(ClockSwitch)} on {name}: alert clip '{resourcePath}' not found in Resources.", this);
            return;
        }

        if (alarmSource == null)
        {
            alarmSource = gameObject.AddComponent<AudioSource>();
            alarmSource.playOnAwake = false;
            alarmSource.spatialBlend = 0f; // 2D siren, always audible
        }

        alarmSource.clip = clip;
        alarmSource.loop = true;
        alarmSource.volume = pressSfxVolume;
        alarmSource.Play();
    }

    private void PlayOneShot2D(string resourcePath)
    {
        if (string.IsNullOrEmpty(resourcePath))
        {
            return;
        }

        AudioClip clip = Resources.Load<AudioClip>(resourcePath);
        if (clip == null)
        {
            Debug.LogWarning($"{nameof(ClockSwitch)} on {name}: audio clip '{resourcePath}' not found in Resources.", this);
            return;
        }

        EnsureSfxSource().PlayOneShot(clip, pressSfxVolume);
    }

    private AudioSource EnsureSfxSource()
    {
        if (sfxSource == null)
        {
            sfxSource = gameObject.AddComponent<AudioSource>();
            sfxSource.playOnAwake = false;
            sfxSource.spatialBlend = 0f; // 2D alarm stinger, always audible
        }

        return sfxSource;
    }

    private void StartAlertLights()
    {
        if (alertLightNames == null)
        {
            return;
        }

        List<Light> lights = new List<Light>();
        for (int i = 0; i < alertLightNames.Length; i++)
        {
            if (string.IsNullOrEmpty(alertLightNames[i]))
            {
                continue;
            }

            GameObject lightObject = GameObject.Find(alertLightNames[i]);
            if (lightObject == null)
            {
                Debug.LogWarning($"{nameof(ClockSwitch)} on {name}: alert light '{alertLightNames[i]}' not found.", this);
                continue;
            }

            Light light = lightObject.GetComponent<Light>();
            if (light != null)
            {
                lights.Add(light);
            }
        }

        if (lights.Count > 0)
        {
            StartCoroutine(BlinkLightsRoutine(lights));
        }
    }

    // Blink forever once triggered (the alarm stays on): on for one half-period, off for the next.
    private IEnumerator BlinkLightsRoutine(List<Light> lights)
    {
        float half = Mathf.Max(0.05f, alertBlinkHalfPeriod);
        bool on = true;

        while (true)
        {
            float intensity = on ? alertLightIntensity : 0f;
            for (int i = 0; i < lights.Count; i++)
            {
                if (lights[i] != null)
                {
                    lights[i].intensity = intensity;
                }
            }

            on = !on;
            yield return new WaitForSeconds(half);
        }
    }

    private bool CanUse()
    {
        if (!playerInRange)
        {
            return false;
        }

        if (oneShot && used)
        {
            return false;
        }

        if (requireKey && (PlayerInventory.Instance == null || !PlayerInventory.Instance.HasKey))
        {
            return false;
        }

        return true;
    }

    private Transform ResolveHead()
    {
        if (head != null)
        {
            return head;
        }

        if (Camera.main != null)
        {
            head = Camera.main.transform;
        }

        return head;
    }

    private DoorLockController ResolveTargetDoor()
    {
        if (targetDoor != null)
        {
            return targetDoor;
        }

        if (string.IsNullOrEmpty(targetDoorName))
        {
            return null;
        }

        GameObject doorObject = GameObject.Find(targetDoorName);
        if (doorObject != null)
        {
            targetDoor = doorObject.GetComponent<DoorLockController>();
        }

        return targetDoor;
    }

    private void HidePromptIfShown()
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
}

/// <summary>
/// Runtime wiring for the clock switch. Follows the same pattern as ZombieRuntimeBootstrap:
/// attach the interaction component to SM_Clock and seal DoorLock4 so it only opens via the clock.
/// </summary>
public sealed class ClockSwitchBootstrap : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void CreateDefaultInstance()
    {
        if (FindObjectOfType<ClockSwitchBootstrap>() != null)
        {
            return;
        }

        new GameObject("ClockSwitchBootstrap", typeof(ClockSwitchBootstrap));
    }

    private void Start()
    {
        StartCoroutine(WireUpRoutine());
    }

    private IEnumerator WireUpRoutine()
    {
        // Wait one frame so PlayerInteractionInput.Start() auto-binds the DoorLock controllers first.
        yield return null;

        GameObject clock = FindByExactThenPartial("SM_Clock", "Clock");
        if (clock == null)
        {
            Debug.LogWarning($"{nameof(ClockSwitchBootstrap)}: could not find SM_Clock in the scene; clock switch not installed.");
        }
        else if (clock.GetComponent<ClockSwitch>() == null)
        {
            ClockSwitch clockSwitch = clock.AddComponent<ClockSwitch>();
            clockSwitch.targetDoorName = "DoorLock4";
        }

        // DoorLock2 must start closed regardless of its authored startOpen flag (opens later with the key).
        ForceDoorClosed("DoorLock2");

        DoorLockController door4 = EnsureDoorController("DoorLock4");
        if (door4 != null)
        {
            // DoorLock4 opens ONLY through the clock; disable its manual walk-up key prompt/toggle,
            // and make sure it starts closed regardless of its authored startOpen flag.
            door4.SetExternalTriggerOnly(true);
            door4.ForceClosedImmediate();
        }
    }

    private static void ForceDoorClosed(string doorName)
    {
        DoorLockController controller = EnsureDoorController(doorName);
        if (controller != null)
        {
            controller.ForceClosedImmediate();
        }
    }

    private static DoorLockController EnsureDoorController(string doorName)
    {
        GameObject doorObject = GameObject.Find(doorName);
        if (doorObject == null)
        {
            return null;
        }

        DoorLockController controller = doorObject.GetComponent<DoorLockController>();
        if (controller == null)
        {
            controller = doorObject.AddComponent<DoorLockController>();
        }

        return controller;
    }

    private static GameObject FindByExactThenPartial(string exactName, string partialName)
    {
        GameObject exact = GameObject.Find(exactName);
        if (exact != null)
        {
            return exact;
        }

        Transform[] transforms = FindObjectsOfType<Transform>();
        for (int i = 0; i < transforms.Length; i++)
        {
            Transform candidate = transforms[i];
            if (candidate != null
                && candidate.name.IndexOf(partialName, System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return candidate.gameObject;
            }
        }

        return null;
    }
}
