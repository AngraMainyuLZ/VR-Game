using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.UI;
using Unity.XR.CoreUtils;

public sealed class GameFlowManager : MonoBehaviour
{
    public static GameFlowManager Instance { get; private set; }

    private enum FlowState
    {
        StartMenu,
        Playing,
        Won,
        Dead
    }

    [Header("UI")]
    [SerializeField] private CanvasGroup startMenu;
    [SerializeField] private CanvasGroup winScreen;
    [SerializeField] private CanvasGroup deathScreen;
    [SerializeField] private CanvasGroup fadeOverlay;
    [Tooltip("Screen-fade-to-black overlay. OFF for VR - a screen-space fade renders as a gray bar in stereo; transitions just hard-cut instead.")]
    [SerializeField] private bool useFadeOverlay = false;

    [Header("Escape Win Trigger")]
    [Tooltip("Scene object used to resolve the shifted factory root that owns the authored exit coordinates.")]
    [SerializeField] private string escapeReferenceName = "Wall Corridor (4)";
    [Tooltip("Factory-root local X of the final gate. The player must cross to the greater-X side.")]
    [SerializeField] private float escapeTriggerLocalX = -4.36f;
    [Tooltip("Factory-root local Z bounds of the final gate opening.")]
    [SerializeField] private float escapeTriggerMinLocalZ = -59.7f;
    [SerializeField] private float escapeTriggerMaxLocalZ = -53.7f;

    [Header("Default Start Menu")]
    [SerializeField] private bool autoCreateStartMenu = true;
    [SerializeField] private Texture2D startMenuBackground;
    [SerializeField] private string startMenuBackgroundResource = "title";
    [SerializeField] private Texture2D deathScreenBackground;
    [SerializeField] private string deathScreenBackgroundResource = "death";
    [Tooltip("Win/escape screen image (same layout as the death screen). Loaded from Resources/escape.png.")]
    [SerializeField] private Texture2D winScreenBackground;
    [SerializeField] private string winScreenBackgroundResource = "escape";
    [SerializeField] private string startButtonText = "New Game";
    [SerializeField] private string deathButtonText = "Exit";
    [SerializeField] private float startMenuDistance = 2.2f;
    [SerializeField] private Vector2 startMenuSize = new Vector2(1600f, 900f);
    [SerializeField] private Vector2 startButtonPosition = new Vector2(405f, -112f);
    [SerializeField] private Vector2 deathButtonPosition = new Vector2(0f, -330f);
    [SerializeField] private Vector2 startButtonSize = new Vector2(315f, 82f);
    [SerializeField] private Vector2 deathButtonSize = new Vector2(315f, 82f);
    [SerializeField] private float startMenuWorldScale = 0.00315f;
    [SerializeField] private float startMenuVoidSize = 18f;

    [Header("Flow")]
    [SerializeField] private bool showStartMenuOnAwake = true;
    [SerializeField] private bool pausePlayerAtStartMenu = true;
    [SerializeField] private bool useExternalStartMenuStage = true;
    [SerializeField] private Vector3 startMenuStagePosition = new Vector3(0f, -1000f, 0f);
    [SerializeField] private Vector3 startMenuStageEuler = Vector3.zero;
    [SerializeField] private float startFadeDuration = 7f;
    [SerializeField] private float endFadeDuration = 0.75f;
    [SerializeField] private float resultScreenDelay = 0.25f;
    [SerializeField] private float deathFallDuration = 1.65f;
    [SerializeField] private float deathFadeDuration = 1.8f;
    [SerializeField] private float deathFallHeight = 1.15f;
    [SerializeField] private float deathFallBackDistance = 0.35f;
    [SerializeField] private float resultAudioFadeDuration = 0.75f;

    [Header("Intro Wakeup")]
    [SerializeField] private bool playIntroWakeupSequence = true;
    [SerializeField] private AudioClip introWakeupClip;
    [SerializeField] private string introWakeupClipResource = "Audio/intro_wakeup";
    [SerializeField] private float introBlackHoldDuration = 3.2f;
    [SerializeField] private float introInitialYawOffset = 0f;
    [SerializeField] private float introGroundLookPitch = 32f;
    [SerializeField] private float introLookRightAngle = 45f;
    [SerializeField] private float introLookLeftAngle = 90f;
    [SerializeField] private float introLookDuration = 6.6f;
    [SerializeField] private float introLookDownAfterScanDuration = 1.4f;
    [SerializeField] private float introStandDuration = 3.6f;
    [SerializeField] private float introStandRiseHeight = 1.6f;
    [SerializeField] private float introStandHeadReleasePortion = 0.18f;
    [SerializeField] private float introHeadRollAmount = 2.2f;
    [SerializeField] private float introHeadWobbleAmount = 1.8f;

    [Header("Player Control")]
    [SerializeField] private bool autoFindLocomotionBehaviours = true;
    [SerializeField] private bool pauseGameplayBehaviours = true;
    [SerializeField] private string playerTag = "Player";
    [SerializeField] private Behaviour[] locomotionBehaviours;

    [Header("Audio")]
    [SerializeField] private AudioSource oneShotAudioSource;
    [SerializeField] private AudioClip startClip;
    [SerializeField] private AudioClip winClip;
    [SerializeField] private AudioClip deathClip;
    [SerializeField] private AudioClip zombieRevealClip;
    [SerializeField] private string zombieRevealClipResource = "Audio/zombie_reveal";

    [Header("Zombie Reveal")]
    [SerializeField] private float zombieRevealViewAngle = 20f;
    [SerializeField] private float zombieRevealMaxDistance = 35f;
    [Tooltip("Shock sound effect played the instant the player first sees the zombie. Dean's voice line follows once this finishes.")]
    [SerializeField] private AudioClip zombieRevealSfxClip;
    [SerializeField] private string zombieRevealSfxResource = "Audio/shock";
    [Tooltip("Extra gap (seconds) between the shock SFX ending and Dean's voice line.")]
    [SerializeField] private float zombieRevealVoiceGap = 0.15f;
    [Tooltip("Seconds the chase music plays at full volume before it starts to fade.")]
    [SerializeField] private float zombieRevealMusicHold = 7f;
    [Tooltip("Seconds the chase music takes to fade out. Music timeline runs in parallel with the voice.")]
    [SerializeField] private float zombieRevealMusicFadeOut = 7f;

    [Header("Subtitles")]
    [SerializeField] private bool showSubtitles = true;
    [Tooltip("Lines shown during the intro wakeup voice-over, in order.")]
    [SerializeField, TextArea] private string[] introSubtitleLines =
    {
        "Ugh... my head is killing me.",
        "I think I had too much to drink this afternoon...",
        "What time is it?",
        "Why is there nobody left in the factory?",
        "I should go home.",
    };

    [Tooltip("Seconds to show each intro line (index-matched to the lines above). Tune to the voice clip (~17.3s total).")]
    [SerializeField]
    private float[] introSubtitleSeconds = { 4.0f, 3.5f, 2.2f, 5.3f, 2.6f };
    [Tooltip("Lines shown during Dean's zombie-reveal voice line, in order.")]
    [SerializeField, TextArea]
    private string[] zombieRevealSubtitleLines =
    {
        "What is that? A zombie?",
        "No, this can't be happening, damn it.",
        "Okay, I have to get out of here.",
        "The main gate, I need the key.",
        "Right, I think I left it in the locker room.",
    };

    [Tooltip("Seconds to show each reveal line (index-matched to the lines above). Tune these to the voice clip (~15.7s total).")]
    [SerializeField]
    private float[] zombieRevealSubtitleSeconds = { 4.2f, 3.1f, 1.7f, 2.6f, 4.0f };

    [Header("Key Pickup Sequence")]
    [SerializeField] private string deanKeyGetVoiceResource = "Audio/dean_keyget";
    [SerializeField, TextArea] private string[] deanKeyGetSubtitleLines =
    {
        "Yes! Got the security room key.",
        "Now, get to the security office and open the main gate.",
    };
    [SerializeField] private float[] deanKeyGetSubtitleSeconds = { 2.4f, 4.3f };
    [SerializeField] private string keyRatSfxResource = "Audio/mouse";
    [Tooltip("Play the rat sound this many seconds before Dean's first line ends.")]
    [SerializeField] private float ratBeforeLine1End = 1.2f;
    [SerializeField] private string keyCrashSfxResource = "Audio/crashsteel";
    [SerializeField] private string keyShockSfxResource = "Audio/shock";
    [SerializeField] private string zombieEnrageResource = "Audio/zombieattack1";
    [SerializeField] private string deanHideVoiceResource = "Audio/dean_hide";
    [Tooltip("Seconds after Dean's first line ends before the steel-pipe crash. Negative values play it before the line ends.")]
    [SerializeField] private float steelAfterKeyGetDelay = -0.5f;
    [Tooltip("Seconds after the steel crash before the zombie's enraged roar.")]
    [SerializeField] private float enrageDelay = 0.5f;
    [Tooltip("Seconds after the roar before Dean's 'I need to hide' line.")]
    [SerializeField] private float deanHideDelay = 0.5f;
    [SerializeField, TextArea] private string[] deanHideSubtitleLines =
    {
        "Damn it, I need to hide!",
        "I have to find somewhere, now!",
    };
    [SerializeField] private float[] deanHideSubtitleSeconds = { 2.6f, 3.1f };
    private bool keyPickupSequencePlayed;
    private bool escapeTriggered;
    private bool gameplayStarted;
    private ClockSwitch escapeClockSwitch;
    private Transform escapeReference;

    private readonly List<Behaviour> cachedPausedBehaviours = new List<Behaviour>();
    private readonly List<bool> cachedPausedBehaviourStates = new List<bool>();

    private FlowState state = FlowState.StartMenu;
    private Coroutine activeRoutine;
    private GameObject startMenuVoid;
    private Camera cachedCamera;
    private Transform playerRoot;
    private Vector3 gameplayRootPosition;
    private Quaternion gameplayRootRotation;
    private Vector3 menuCameraLockPosition;
    private Quaternion menuCameraLockRotation;
    private Quaternion menuRootLockRotation;
    private bool hasGameplayRootPose;
    private bool hasMenuCameraLock;
    private float introVoiceStartTime = -1f;
    private Canvas fadeOverlayCanvas;
    private XROrigin xrOrigin;
    private Transform cameraOriginalParent;
    private int cameraOriginalSiblingIndex;
    private Transform cutsceneCameraPitchPivot;
    private Button startButton;
    private Image startButtonImage;
    private Outline startButtonOutline;
    private Collider startButtonCollider;
    private Button deathButton;
    private Image deathButtonImage;
    private Outline deathButtonOutline;
    private Collider deathButtonCollider;
    private Button winButton;
    private Image winButtonImage;
    private Outline winButtonOutline;
    private Collider winButtonCollider;
    private bool wasWinRaySelecting;
    private XRRayInteractor[] menuRayInteractors;
    private bool wasMenuRaySelecting;
    private bool wasDeathRaySelecting;
    private bool cutscenePoseLockActive;
    private Vector3 cutsceneLockedCameraPosition;
    private Quaternion cutsceneLockedCameraRotation;
    private bool zombieRevealTriggered;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void CreateDefaultInstanceIfNeeded()
    {
        if (FindObjectOfType<GameFlowManager>() != null)
        {
            return;
        }

        new GameObject("GameFlowManager", typeof(GameFlowManager));
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        ZombieAI.SetZombiesActive(false);
        Application.onBeforeRender += ApplyLateCutscenePoseLock;
        CaptureGameplayPose();
        if (showStartMenuOnAwake)
        {
            MovePlayerToStartMenuStage();
        }

        EnsureDefaultUI();
        CacheLocomotionBehaviours();

        SetCanvasVisible(startMenu, showStartMenuOnAwake);
        SetCanvasVisible(winScreen, false);
        SetCanvasVisible(deathScreen, false);
        SetStartMenuVoidVisible(showStartMenuOnAwake);

        if (fadeOverlay != null)
        {
            SetFadeOverlayVisible(!showStartMenuOnAwake, showStartMenuOnAwake ? 0f : 1f);
        }

        if (showStartMenuOnAwake)
        {
            state = FlowState.StartMenu;
            SetGameplayEnabled(!pausePlayerAtStartMenu);
        }
        else
        {
            state = FlowState.Playing;
            SetGameplayEnabled(true);
            gameplayStarted = true;
            StartManagedRoutine(FadeRoutine(0f, startFadeDuration));
        }
    }

    private void Start()
    {
        if (!showStartMenuOnAwake)
        {
            return;
        }

        if (startMenu == null || fadeOverlay == null)
        {
            CaptureGameplayPose();
            MovePlayerToStartMenuStage();
            EnsureDefaultUI();
            SetCanvasVisible(startMenu, true);
            SetStartMenuVoidVisible(true);
            SetFadeOverlayVisible(false, 0f);
        }
    }

    private void Update()
    {
        if (state == FlowState.StartMenu)
        {
            TickStartMenuRaySelection();
        }
        else if (state == FlowState.Dead)
        {
            TickDeathScreenRaySelection();
        }
        else if (state == FlowState.Won)
        {
            TickWinScreenRaySelection();
        }
        else if (state == FlowState.Playing)
        {
            TickZombieRevealLookTrigger();
            TickKeyPickupSequence();
            TickEscapeTrigger();
        }
    }

    private void LateUpdate()
    {
        if (state == FlowState.StartMenu && pausePlayerAtStartMenu)
        {
            LockPlayerInStartMenuStage();
        }

        ApplyLateCutscenePoseLock();

        // The title/result screens have no animation to trigger the fade's own SetActive(false), so a
        // faded-out-but-still-active fade leaves a gray ScreenSpaceCamera artifact in VR. While sitting
        // on a settled menu/result screen with the fade already transparent, deactivate it ourselves.
        if (fadeOverlay != null && fadeOverlay.gameObject.activeSelf && fadeOverlay.alpha <= 0.02f)
        {
            bool onSettledScreen =
                state == FlowState.StartMenu ||
                (state == FlowState.Dead && deathScreen != null && deathScreen.gameObject.activeSelf) ||
                (state == FlowState.Won && winScreen != null && winScreen.gameObject.activeSelf);

            if (onSettledScreen)
            {
                fadeOverlay.gameObject.SetActive(false);
            }
        }

        if (fadeOverlay != null && fadeOverlay.gameObject.activeInHierarchy)
        {
            RefreshFadeOverlayCamera();
        }
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Application.onBeforeRender -= ApplyLateCutscenePoseLock;
            ClearCutscenePoseLock();
            EndCutsceneCameraPitchPivot();
            SetGameplayEnabled(true);
            Instance = null;
        }
    }

    public void StartGame()
    {
        if (state != FlowState.StartMenu)
        {
            return;
        }

        state = FlowState.Playing;
        PlayClip(startClip);
        if (GameMusicManager.Instance != null)
        {
            GameMusicManager.Instance.PlayIdle();
        }
        StartManagedRoutine(StartGameRoutine());
    }

    public void WinGame()
    {
        if (state != FlowState.Playing)
        {
            return;
        }

        state = FlowState.Won;
        ZombieAI.SetZombiesActive(false);
        FadeOutGameplayAudio(resultAudioFadeDuration);
        if (GameMusicManager.Instance != null)
        {
            GameMusicManager.Instance.PlayTitle();
        }
        StartManagedRoutine(EndGameRoutine(winScreen));
    }

    // Win only after the security button has been pressed and the player has physically crossed
    // the final gate. Its authored coordinates are local to the shifted factory root, not world space.
    private void TickEscapeTrigger()
    {
        if (escapeTriggered || !gameplayStarted)
        {
            return;
        }

        if (escapeClockSwitch == null)
        {
            escapeClockSwitch = FindObjectOfType<ClockSwitch>();
        }

        if (escapeClockSwitch == null || !escapeClockSwitch.HasBeenUsed)
        {
            return;
        }

        if (escapeReference == null && !string.IsNullOrEmpty(escapeReferenceName))
        {
            GameObject referenceObject = GameObject.Find(escapeReferenceName);
            if (referenceObject != null)
            {
                escapeReference = referenceObject.transform;
            }
        }

        if (escapeReference == null)
        {
            return;
        }

        Camera cam = cachedCamera != null ? cachedCamera : ResolveCamera();
        if (cam == null)
        {
            return;
        }

        Transform factoryRoot = escapeReference.parent;
        if (factoryRoot == null)
        {
            return;
        }

        Vector3 worldPosition = cam.transform.position;
        Vector3 factoryLocalPosition = factoryRoot.InverseTransformPoint(worldPosition);
        if (factoryLocalPosition.x > escapeTriggerLocalX
            && factoryLocalPosition.z >= escapeTriggerMinLocalZ
            && factoryLocalPosition.z <= escapeTriggerMaxLocalZ)
        {
            escapeTriggered = true;
            Debug.Log(
                $"[Escape] win triggered after clock button at world ({worldPosition.x:F2}, {worldPosition.z:F2}), "
                + $"factory local ({factoryLocalPosition.x:F2}, {factoryLocalPosition.z:F2}).",
                this);
            WinGame();
        }
    }

    public void DieGame()
    {
        if (state != FlowState.Playing)
        {
            return;
        }

        state = FlowState.Dead;
        ZombieAI.SetZombiesActive(false);
        FadeOutGameplayAudio(resultAudioFadeDuration);
        if (GameMusicManager.Instance != null)
        {
            GameMusicManager.Instance.PlayDeath();
        }
        StartManagedRoutine(DeathGameRoutine());
    }

    public void BeginDeathGrabLock()
    {
        if (state != FlowState.Playing)
        {
            return;
        }

        SetGameplayEnabled(false);

        cachedCamera = ResolveCamera();
        playerRoot = ResolvePlayerRoot(cachedCamera);
        if (cachedCamera == null || playerRoot == null)
        {
            return;
        }

        SetCutscenePoseLock(cachedCamera.transform.position, cachedCamera.transform.rotation);
        ApplyCutsceneCameraPoseLocked(cachedCamera.transform.position, cachedCamera.transform.rotation);
    }

    public void RestartScene()
    {
        SetGameplayEnabled(true);
        Scene activeScene = SceneManager.GetActiveScene();
        SceneManager.LoadScene(activeScene.buildIndex);
    }

    public void QuitGame()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private IEnumerator StartGameRoutine()
    {
        PreloadRevealAudio(); // load during the intro so the first sighting doesn't hitch

        SetCanvasVisible(startMenu, false);
        SetCanvasVisible(winScreen, false);
        SetCanvasVisible(deathScreen, false);

        if (fadeOverlay != null)
        {
            fadeOverlay.alpha = 1f;
            SetFadeOverlayVisible(true, 1f);
        }

        RestorePlayerToGameplayPose();
        if (playIntroWakeupSequence)
        {
            PrepareIntroWakeupInitialPose();
        }

        SetStartMenuVoidVisible(false);

        if (playIntroWakeupSequence)
        {
            yield return IntroWakeupSequenceRoutine();
        }
        else
        {
            yield return FadeRoutine(0f, startFadeDuration);
        }

        SetGameplayEnabled(true);
        ZombieAI.SetZombiesActive(true);

        // Only now (intro fully done, player in control at the gameplay spawn) may the escape
        // trigger run - otherwise a transient menu/cutscene camera pose can false-trigger the win.
        gameplayStarted = true;
    }

    // Load + decode the reveal/chase clips ahead of time so the first sighting doesn't hitch
    // while Resources.Load and audio decompression run on the main thread.
    private void PreloadRevealAudio()
    {
        WarmUpClip(GetZombieRevealSfxClip());
        WarmUpClip(GetZombieRevealClip());
        WarmUpClip(Resources.Load<AudioClip>("Audio/chase"));
    }

    private static void WarmUpClip(AudioClip clip)
    {
        if (clip != null && clip.loadState != AudioDataLoadState.Loaded)
        {
            clip.LoadAudioData();
        }
    }

    private IEnumerator EndGameRoutine(CanvasGroup resultScreen)
    {
        SetGameplayEnabled(false);
        yield return FadeRoutine(1f, endFadeDuration);

        if (resultScreenDelay > 0f)
        {
            yield return new WaitForSeconds(resultScreenDelay);
        }

        if (resultScreen != null)
        {
            SetCanvasVisible(resultScreen, true);
            SetFadeOverlayVisible(false, 0f);
        }
    }

    private IEnumerator DeathGameRoutine()
    {
        SetGameplayEnabled(false);
        SetCanvasVisible(startMenu, false);
        SetCanvasVisible(winScreen, false);
        SetCanvasVisible(deathScreen, false);

        cachedCamera = ResolveCamera();
        playerRoot = ResolvePlayerRoot(cachedCamera);
        if (cachedCamera == null || playerRoot == null)
        {
            // Even on this fallback path we must release the grab/cutscene camera lock,
            // otherwise the camera stays frozen on the death screen.
            ClearCutscenePoseLock();
            EndCutsceneCameraPitchPivot();
            yield return EndGameRoutine(deathScreen);
            yield break;
        }

        Vector3 startPosition = cachedCamera.transform.position;
        Quaternion startRotation = cachedCamera.transform.rotation;
        Vector3 startForward = cachedCamera.transform.forward;
        Vector3 flatForward = Vector3.ProjectOnPlane(startForward, Vector3.up);
        if (flatForward.sqrMagnitude < 0.001f)
        {
            flatForward = playerRoot.forward;
        }
        flatForward.Normalize();

        Vector3 endPosition = startPosition - Vector3.up * deathFallHeight - flatForward * deathFallBackDistance;
        Quaternion endRotation = Quaternion.LookRotation(Vector3.up, -flatForward);

        if (fadeOverlay != null)
        {
            SetFadeOverlayVisible(true, 0f);
        }

        float elapsed = 0f;
        float safeDuration = Mathf.Max(0.01f, deathFallDuration);
        while (elapsed < safeDuration)
        {
            elapsed += Time.deltaTime;
            float normalized = Mathf.Clamp01(elapsed / safeDuration);
            float eased = EaseInOut(Mathf.SmoothStep(0f, 1f, normalized));

            Vector3 cameraPosition = Vector3.Lerp(startPosition, endPosition, eased);
            Quaternion cameraRotation = Quaternion.Slerp(startRotation, endRotation, eased);
            SetCutscenePoseLock(cameraPosition, cameraRotation);
            ApplyCutsceneCameraPoseLocked(cameraPosition, cameraRotation);

            if (fadeOverlay != null)
            {
                float fadeT = Mathf.Clamp01((normalized - 0.38f) / 0.62f);
                fadeOverlay.alpha = Mathf.SmoothStep(0f, 1f, fadeT);
            }

            yield return null;
        }

        SetCutscenePoseLock(endPosition, endRotation);
        ApplyCutsceneCameraPoseLocked(endPosition, endRotation);
        yield return FadeRoutine(1f, deathFadeDuration);

        MovePlayerToStartMenuStage();
        SetStartMenuVoidVisible(true);
        ClearCutscenePoseLock();
        EndCutsceneCameraPitchPivot();

        if (resultScreenDelay > 0f)
        {
            yield return new WaitForSeconds(resultScreenDelay);
        }

        SetCanvasVisible(deathScreen, true);
        SetFadeOverlayVisible(false, 0f);
    }

    private IEnumerator IntroWakeupSequenceRoutine()
    {
        if (!PrepareIntroWakeupInitialPose(out Vector3 initialCameraPosition, out Quaternion finalRotation, out Vector3 finalPosition))
        {
            yield break;
        }

        Vector3 stoodCameraPosition = initialCameraPosition + Vector3.up * Mathf.Max(0f, introStandRiseHeight);
        Quaternion groundLookRotation = finalRotation * Quaternion.Euler(introGroundLookPitch, 0f, 0f);

        if (fadeOverlay != null)
        {
            fadeOverlay.alpha = 1f;
            SetFadeOverlayVisible(true, 1f);
        }

        AudioClip introClip = GetIntroWakeupClip();
        introVoiceStartTime = -1f;
        float voiceLeadIn = 0.8f;
        float holdBeforeVoice = Mathf.Max(0f, introBlackHoldDuration - voiceLeadIn);

        yield return HoldCutscenePoseRoutine(initialCameraPosition, groundLookRotation, holdBeforeVoice, true);
        if (introClip != null)
        {
            introVoiceStartTime = Time.time;
            PlayClip(introClip);
            if (showSubtitles && SubtitleManager.Instance != null)
            {
                SubtitleManager.Instance.ShowSequenceTimed(introSubtitleLines, introSubtitleSeconds);
            }
        }

        yield return HoldCutscenePoseRoutine(initialCameraPosition, groundLookRotation, voiceLeadIn, true);
        yield return FadeRoutineWithPose(0f, startFadeDuration, initialCameraPosition, groundLookRotation, true);

        yield return IntroWakeupScanRoutine(finalRotation, initialCameraPosition);
        yield return IntroWakeupLookDownRoutine(finalRotation, initialCameraPosition);
        yield return IntroWakeupStandRoutine(finalRotation, initialCameraPosition, stoodCameraPosition);
        ApplyPermanentCameraHeightOffset(introStandRiseHeight, finalPosition, finalRotation, stoodCameraPosition);

        if (introClip != null && introVoiceStartTime >= 0f)
        {
            float remainingVoiceTime = introClip.length - (Time.time - introVoiceStartTime);
            if (remainingVoiceTime > 0f)
            {
                yield return new WaitForSeconds(remainingVoiceTime);
            }
        }

        SetCutsceneCameraPitch(0f, 0f);
        ClearCutscenePoseLock();
        EndCutsceneCameraPitchPivot();
    }

    private bool PrepareIntroWakeupInitialPose()
    {
        return PrepareIntroWakeupInitialPose(out _, out _, out _);
    }

    private bool PrepareIntroWakeupInitialPose(out Vector3 initialCameraPosition, out Quaternion finalRotation, out Vector3 finalPosition)
    {
        cachedCamera = ResolveCamera();
        playerRoot = ResolvePlayerRoot(cachedCamera);

        finalRotation = gameplayRootRotation * Quaternion.Euler(0f, introInitialYawOffset, 0f);
        finalPosition = gameplayRootPosition;
        initialCameraPosition = finalPosition;

        if (playerRoot == null)
        {
            return false;
        }

        playerRoot.position = finalPosition;
        playerRoot.rotation = gameplayRootRotation;

        if (cachedCamera != null)
        {
            initialCameraPosition = cachedCamera.transform.position;
        }

        BeginCutsceneCameraPitchPivot();
        SetCutsceneCameraPitch(0f, 0f);
        SetCutscenePoseLock(initialCameraPosition, finalRotation * Quaternion.Euler(introGroundLookPitch, 0f, 0f));
        ApplyCutsceneCameraPoseLocked(initialCameraPosition, finalRotation * Quaternion.Euler(introGroundLookPitch, 0f, 0f));
        return true;
    }

    private void SetCutscenePoseLock(Vector3 cameraPosition, Quaternion cameraRotation)
    {
        cutscenePoseLockActive = true;
        cutsceneLockedCameraPosition = cameraPosition;
        cutsceneLockedCameraRotation = cameraRotation;
    }

    private void ClearCutscenePoseLock()
    {
        cutscenePoseLockActive = false;
    }

    private void LevelPlayerRootAtCamera(Vector3 desiredCameraPosition, Quaternion desiredRootRotation)
    {
        if (playerRoot == null)
        {
            return;
        }

        if (cachedCamera == null)
        {
            cachedCamera = ResolveCamera();
        }

        Quaternion desiredCameraYaw = Quaternion.Euler(0f, desiredRootRotation.eulerAngles.y, 0f);

        if (cachedCamera != null)
        {
            Quaternion cameraLocalRotation = Quaternion.Inverse(playerRoot.rotation) * cachedCamera.transform.rotation;
            Vector3 cameraLocalForward = Vector3.ProjectOnPlane(cameraLocalRotation * Vector3.forward, Vector3.up);
            Quaternion cameraLocalYaw = cameraLocalForward.sqrMagnitude > 0.0001f
                ? Quaternion.LookRotation(cameraLocalForward.normalized, Vector3.up)
                : Quaternion.identity;

            playerRoot.rotation = desiredCameraYaw * Quaternion.Inverse(cameraLocalYaw);
        }
        else
        {
            playerRoot.rotation = desiredCameraYaw;
        }

        if (cachedCamera != null)
        {
            playerRoot.position += desiredCameraPosition - cachedCamera.transform.position;
        }
    }

    private void ApplyLateCutscenePoseLock()
    {
        if (!cutscenePoseLockActive)
        {
            return;
        }

        ApplyCutsceneCameraPoseLocked(cutsceneLockedCameraPosition, cutsceneLockedCameraRotation);

        if (fadeOverlay != null && fadeOverlay.gameObject.activeInHierarchy)
        {
            RefreshFadeOverlayCamera();
        }
    }

    private IEnumerator HoldCutscenePoseRoutine(
        Vector3 cameraPosition,
        Quaternion cameraRotation,
        float duration,
        bool lockFullRotation = false,
        bool keepCutscenePitch = false,
        float cutscenePitch = 0f)
    {
        float elapsed = 0f;
        float safeDuration = Mathf.Max(0f, duration);

        while (elapsed < safeDuration)
        {
            elapsed += Time.deltaTime;
            if (lockFullRotation)
            {
                SetCutscenePoseLock(cameraPosition, cameraRotation);
                ApplyCutsceneCameraPoseLocked(cameraPosition, cameraRotation);
            }
            else
            {
                ClearCutscenePoseLock();
                ApplyCutsceneCameraPose(cameraPosition, cameraRotation);
            }

            if (keepCutscenePitch)
            {
                SetCutsceneCameraPitch(cutscenePitch, 0f);
            }

            yield return null;
        }
    }

    private IEnumerator FadeRoutineWithPose(
        float targetAlpha,
        float duration,
        Vector3 cameraPosition,
        Quaternion cameraRotation,
        bool lockFullRotation = false,
        AudioClip voiceClip = null,
        float voiceStartTimeInFade = -1f,
        bool keepCutscenePitch = false,
        float cutscenePitch = 0f)
    {
        if (fadeOverlay == null)
        {
            // Fade overlay disabled (VR): preserve the original cutscene timing by still holding the
            // camera pose for the full duration and firing the scheduled voice - just no alpha to animate.
            float elapsedNoFade = 0f;
            float safeNoFade = Mathf.Max(0.01f, duration);
            while (elapsedNoFade < safeNoFade)
            {
                elapsedNoFade += Time.deltaTime;
                if (lockFullRotation)
                {
                    SetCutscenePoseLock(cameraPosition, cameraRotation);
                    ApplyCutsceneCameraPoseLocked(cameraPosition, cameraRotation);
                }
                else
                {
                    ClearCutscenePoseLock();
                    ApplyCutsceneCameraPose(cameraPosition, cameraRotation);
                }

                if (keepCutscenePitch)
                {
                    SetCutsceneCameraPitch(cutscenePitch, 0f);
                }

                if (voiceClip != null && introVoiceStartTime < 0f && elapsedNoFade >= voiceStartTimeInFade)
                {
                    introVoiceStartTime = Time.time;
                    PlayClip(voiceClip);
                }

                yield return null;
            }

            yield break;
        }

        SetFadeOverlayVisible(true, fadeOverlay.alpha);

        float startAlpha = fadeOverlay.alpha;
        float elapsed = 0f;
        float safeDuration = Mathf.Max(0.01f, duration);

        while (elapsed < safeDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / safeDuration));
            fadeOverlay.alpha = Mathf.Lerp(startAlpha, targetAlpha, t);
            if (lockFullRotation)
            {
                SetCutscenePoseLock(cameraPosition, cameraRotation);
                ApplyCutsceneCameraPoseLocked(cameraPosition, cameraRotation);
            }
            else
            {
                ClearCutscenePoseLock();
                ApplyCutsceneCameraPose(cameraPosition, cameraRotation);
            }

            if (keepCutscenePitch)
            {
                SetCutsceneCameraPitch(cutscenePitch, 0f);
            }

            if (voiceClip != null && introVoiceStartTime < 0f && elapsed >= voiceStartTimeInFade)
            {
                introVoiceStartTime = Time.time;
                PlayClip(voiceClip);
            }

            yield return null;
        }

        fadeOverlay.alpha = targetAlpha;
        fadeOverlay.blocksRaycasts = false;
        fadeOverlay.interactable = false;

        if (targetAlpha <= 0.01f)
        {
            fadeOverlay.gameObject.SetActive(false);
        }
    }

    private IEnumerator IntroWakeupScanRoutine(Quaternion baseRotation, Vector3 rootPosition)
    {
        Vector3 cameraLockPosition = cachedCamera != null ? cachedCamera.transform.position : rootPosition;
        float elapsed = 0f;
        float safeDuration = Mathf.Max(0.01f, introLookDuration);

        while (elapsed < safeDuration)
        {
            elapsed += Time.deltaTime;
            float normalized = Mathf.Clamp01(elapsed / safeDuration);
            float liftT = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(normalized / 0.3f));
            float pitch = Mathf.Lerp(introGroundLookPitch, 0f, EaseOut(liftT));
            float yaw = EvaluateWakeupYaw(normalized);
            float fadeOut = 1f - normalized;
            float wobble = (Mathf.Sin(elapsed * 5.1f) + Mathf.Sin(elapsed * 9.7f) * 0.45f) * introHeadWobbleAmount * fadeOut;
            float roll = Mathf.Sin(elapsed * 3.4f + 0.6f) * introHeadRollAmount * fadeOut;

            Quaternion targetRotation = baseRotation * Quaternion.Euler(pitch, yaw + wobble, roll);
            SetCutscenePoseLock(cameraLockPosition, targetRotation);
            ApplyCutsceneCameraPoseLocked(cameraLockPosition, targetRotation);
            SetCutsceneCameraPitch(0f, 0f);

            yield return null;
        }

        SetCutscenePoseLock(cameraLockPosition, baseRotation);
        ApplyCutsceneCameraPoseLocked(cameraLockPosition, baseRotation);
        SetCutsceneCameraPitch(0f, 0f);
    }

    private IEnumerator IntroWakeupLookDownRoutine(Quaternion baseRotation, Vector3 rootPosition)
    {
        Vector3 cameraLockPosition = cachedCamera != null ? cachedCamera.transform.position : rootPosition;
        float elapsed = 0f;
        float safeDuration = Mathf.Max(0.01f, introLookDownAfterScanDuration);

        while (elapsed < safeDuration)
        {
            elapsed += Time.deltaTime;
            float normalized = Mathf.Clamp01(elapsed / safeDuration);
            float pitch = Mathf.Lerp(0f, introGroundLookPitch, EaseInOut(Mathf.SmoothStep(0f, 1f, normalized)));
            float wobble = Mathf.Sin(elapsed * 6.5f) * introHeadWobbleAmount * 0.35f * (1f - normalized);

            Quaternion targetRotation = baseRotation * Quaternion.Euler(pitch, wobble, 0f);
            SetCutscenePoseLock(cameraLockPosition, targetRotation);
            ApplyCutsceneCameraPoseLocked(cameraLockPosition, targetRotation);
            SetCutsceneCameraPitch(0f, 0f);

            yield return null;
        }
    }

    private IEnumerator IntroWakeupStandRoutine(Quaternion baseRotation, Vector3 startPosition, Vector3 endPosition)
    {
        float elapsed = 0f;
        float safeDuration = Mathf.Max(0.01f, introStandDuration);

        while (elapsed < safeDuration)
        {
            elapsed += Time.deltaTime;
            float normalized = Mathf.Clamp01(elapsed / safeDuration);
            float eased = EaseInOut(Mathf.SmoothStep(0f, 1f, normalized));
            float pitch = Mathf.Lerp(introGroundLookPitch, 0f, eased);
            float sway = Mathf.Sin(elapsed * 4.2f) * introHeadWobbleAmount * 0.4f * (1f - normalized);
            float releaseStart = Mathf.Clamp01(1f - introStandHeadReleasePortion);
            bool lockHead = normalized < releaseStart;

            Vector3 targetCameraPosition = Vector3.Lerp(startPosition, endPosition, eased);
            Quaternion targetRotation = baseRotation * Quaternion.Euler(pitch, sway, 0f);
            if (lockHead)
            {
                SetCutscenePoseLock(targetCameraPosition, targetRotation);
                ApplyCutsceneCameraPoseLocked(targetCameraPosition, targetRotation);
            }
            else
            {
                ClearCutscenePoseLock();
                ApplyCutsceneCameraPositionOnly(targetCameraPosition);
            }
            SetCutsceneCameraPitch(0f, 0f);
            yield return null;
        }

        ClearCutscenePoseLock();
        ApplyCutsceneCameraPositionOnly(endPosition);
        SetCutsceneCameraPitch(0f, 0f);
    }

    private void ApplyCutsceneCameraPositionOnly(Vector3 desiredCameraPosition)
    {
        if (playerRoot == null)
        {
            return;
        }

        if (cachedCamera == null)
        {
            cachedCamera = ResolveCamera();
        }

        if (cachedCamera == null)
        {
            playerRoot.position = desiredCameraPosition;
            return;
        }

        playerRoot.position += desiredCameraPosition - cachedCamera.transform.position;
    }

    private void ApplyCutsceneCameraPose(Vector3 desiredCameraPosition, Quaternion desiredCameraRotation)
    {
        if (playerRoot == null)
        {
            return;
        }

        if (cachedCamera == null)
        {
            cachedCamera = ResolveCamera();
        }

        if (cachedCamera == null)
        {
            playerRoot.position = desiredCameraPosition;
            playerRoot.rotation = desiredCameraRotation;
            return;
        }

        Quaternion desiredYaw = Quaternion.Euler(0f, desiredCameraRotation.eulerAngles.y, 0f);
        Vector3 currentForward = Vector3.ProjectOnPlane(cachedCamera.transform.forward, Vector3.up);
        if (currentForward.sqrMagnitude < 0.0001f)
        {
            currentForward = Vector3.ProjectOnPlane(playerRoot.forward, Vector3.up);
        }

        Quaternion currentYaw = currentForward.sqrMagnitude > 0.0001f
            ? Quaternion.LookRotation(currentForward.normalized, Vector3.up)
            : Quaternion.Euler(0f, playerRoot.eulerAngles.y, 0f);

        Quaternion rotationDelta = desiredYaw * Quaternion.Inverse(currentYaw);
        Vector3 pivot = cachedCamera.transform.position;
        playerRoot.rotation = rotationDelta * playerRoot.rotation;
        playerRoot.position = pivot + rotationDelta * (playerRoot.position - pivot);
        playerRoot.position += desiredCameraPosition - cachedCamera.transform.position;
    }

    private void ApplyCutsceneCameraPoseLocked(Vector3 desiredCameraPosition, Quaternion desiredCameraRotation)
    {
        if (playerRoot == null)
        {
            return;
        }

        if (cachedCamera == null)
        {
            cachedCamera = ResolveCamera();
        }

        if (cachedCamera == null)
        {
            playerRoot.position = desiredCameraPosition;
            playerRoot.rotation = desiredCameraRotation;
            return;
        }

        Quaternion rotationDelta = desiredCameraRotation * Quaternion.Inverse(cachedCamera.transform.rotation);
        Vector3 pivot = cachedCamera.transform.position;
        playerRoot.rotation = rotationDelta * playerRoot.rotation;
        playerRoot.position = pivot + rotationDelta * (playerRoot.position - pivot);
        playerRoot.position += desiredCameraPosition - cachedCamera.transform.position;
    }

    private void BeginCutsceneCameraPitchPivot()
    {
        if (cachedCamera == null || cutsceneCameraPitchPivot != null)
        {
            return;
        }

        cameraOriginalParent = cachedCamera.transform.parent;
        cameraOriginalSiblingIndex = cachedCamera.transform.GetSiblingIndex();

        GameObject pivotObject = new GameObject("IntroCameraPitchPivot");
        cutsceneCameraPitchPivot = pivotObject.transform;
        cutsceneCameraPitchPivot.SetParent(cameraOriginalParent, false);
        cutsceneCameraPitchPivot.position = cachedCamera.transform.position;
        cutsceneCameraPitchPivot.rotation = cameraOriginalParent != null ? cameraOriginalParent.rotation : Quaternion.identity;

        cachedCamera.transform.SetParent(cutsceneCameraPitchPivot, true);
    }

    private void SetCutsceneCameraPitch(float pitch, float roll)
    {
        if (cutsceneCameraPitchPivot == null)
        {
            return;
        }

        cutsceneCameraPitchPivot.localRotation = Quaternion.Euler(pitch, 0f, roll);
    }

    private void EndCutsceneCameraPitchPivot()
    {
        if (cutsceneCameraPitchPivot == null || cachedCamera == null)
        {
            return;
        }

        cachedCamera.transform.SetParent(cameraOriginalParent, true);
        if (cameraOriginalParent != null)
        {
            cachedCamera.transform.SetSiblingIndex(Mathf.Clamp(cameraOriginalSiblingIndex, 0, cameraOriginalParent.childCount - 1));
        }

        Destroy(cutsceneCameraPitchPivot.gameObject);
        cutsceneCameraPitchPivot = null;
        cameraOriginalParent = null;
    }

    private void ApplyPermanentCameraHeightOffset(
        float heightOffset,
        Vector3 finalRootPosition,
        Quaternion finalRootRotation,
        Vector3 desiredCameraPosition)
    {
        if (Mathf.Approximately(heightOffset, 0f))
        {
            return;
        }

        if (xrOrigin == null && playerRoot != null)
        {
            xrOrigin = playerRoot.GetComponent<XROrigin>();
        }

        Vector3 cameraPositionBeforeOffset = desiredCameraPosition;

        if (xrOrigin != null)
        {
            xrOrigin.CameraYOffset += heightOffset;
        }
        else if (cameraOriginalParent != null)
        {
            cameraOriginalParent.localPosition += Vector3.up * heightOffset;
        }

        if (playerRoot != null)
        {
            playerRoot.position = finalRootPosition;
            playerRoot.rotation = finalRootRotation;
        }

        if (cachedCamera != null && playerRoot != null)
        {
            playerRoot.position += cameraPositionBeforeOffset - cachedCamera.transform.position;
        }
    }

    private float EvaluateWakeupYaw(float normalizedTime)
    {
        if (normalizedTime < 0.34f)
        {
            float t = Mathf.SmoothStep(0f, 1f, normalizedTime / 0.34f);
            return Mathf.Lerp(0f, introLookRightAngle, EaseOut(t));
        }

        if (normalizedTime < 0.74f)
        {
            float t = Mathf.SmoothStep(0f, 1f, (normalizedTime - 0.34f) / 0.4f);
            return Mathf.Lerp(introLookRightAngle, -introLookLeftAngle, EaseInOut(t));
        }

        float returnT = Mathf.SmoothStep(0f, 1f, (normalizedTime - 0.74f) / 0.26f);
        return Mathf.Lerp(-introLookLeftAngle, 0f, EaseIn(returnT));
    }

    private static float EaseIn(float t)
    {
        return t * t * t;
    }

    private static float EaseOut(float t)
    {
        float inverse = 1f - t;
        return 1f - inverse * inverse * inverse;
    }

    private static float EaseInOut(float t)
    {
        return t < 0.5f ? 4f * t * t * t : 1f - Mathf.Pow(-2f * t + 2f, 3f) * 0.5f;
    }

    private IEnumerator FadeRoutine(float targetAlpha, float duration)
    {
        if (fadeOverlay == null)
        {
            yield break;
        }

        SetFadeOverlayVisible(true, fadeOverlay.alpha);

        float startAlpha = fadeOverlay.alpha;
        float elapsed = 0f;
        float safeDuration = Mathf.Max(0.01f, duration);

        while (elapsed < safeDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / safeDuration));
            fadeOverlay.alpha = Mathf.Lerp(startAlpha, targetAlpha, t);
            yield return null;
        }

        fadeOverlay.alpha = targetAlpha;
        fadeOverlay.blocksRaycasts = false;
        fadeOverlay.interactable = false;

        if (targetAlpha <= 0.01f)
        {
            fadeOverlay.gameObject.SetActive(false);
        }
    }

    private void StartManagedRoutine(IEnumerator routine)
    {
        if (activeRoutine != null)
        {
            StopCoroutine(activeRoutine);
        }

        activeRoutine = StartCoroutine(routine);
    }

    private void SetCanvasVisible(CanvasGroup canvasGroup, bool visible)
    {
        if (canvasGroup == null)
        {
            return;
        }

        canvasGroup.alpha = visible ? 1f : 0f;
        canvasGroup.interactable = visible;
        canvasGroup.blocksRaycasts = visible;
        canvasGroup.gameObject.SetActive(visible);
    }

    private void SetFadeOverlayVisible(bool visible, float alpha)
    {
        if (fadeOverlay == null)
        {
            return;
        }

        fadeOverlay.gameObject.SetActive(visible);
        fadeOverlay.alpha = alpha;
        fadeOverlay.interactable = false;
        fadeOverlay.blocksRaycasts = false;
        RefreshFadeOverlayCamera();
    }

    private void TickStartMenuRaySelection()
    {
        bool isSelecting;
        bool isHovering = IsRayHoveringButton(startButtonCollider, out isSelecting);

        SetMenuButtonRayHover(startButtonImage, startButtonOutline, isHovering);

        if (isHovering && isSelecting && !wasMenuRaySelecting)
        {
            StartGame();
        }

        wasMenuRaySelecting = isSelecting;
    }

    private void TickDeathScreenRaySelection()
    {
        bool isSelecting;
        bool isHovering = IsRayHoveringButton(deathButtonCollider, out isSelecting);

        SetMenuButtonRayHover(deathButtonImage, deathButtonOutline, isHovering);

        if (isHovering && isSelecting && !wasDeathRaySelecting)
        {
            QuitGame();
        }

        wasDeathRaySelecting = isSelecting;
    }

    private void TickWinScreenRaySelection()
    {
        bool isSelecting;
        bool isHovering = IsRayHoveringButton(winButtonCollider, out isSelecting);

        SetMenuButtonRayHover(winButtonImage, winButtonOutline, isHovering);

        if (isHovering && isSelecting && !wasWinRaySelecting)
        {
            QuitGame();
        }

        wasWinRaySelecting = isSelecting;
    }

    private void TickZombieRevealLookTrigger()
    {
        if (zombieRevealTriggered || !ZombieAI.AreZombiesActive)
        {
            return;
        }

        if (cachedCamera == null)
        {
            cachedCamera = ResolveCamera();
        }

        if (cachedCamera == null)
        {
            return;
        }

        Ray lookRay = new Ray(cachedCamera.transform.position, cachedCamera.transform.forward);
        RaycastHit[] hits = Physics.RaycastAll(lookRay, zombieRevealMaxDistance, ~0, QueryTriggerInteraction.Collide);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        ZombieAI seenZombie = null;
        for (int i = 0; i < hits.Length; i++)
        {
            if (IsIgnoredRevealHit(hits[i].collider))
            {
                continue;
            }

            seenZombie = FindZombieFromCollider(hits[i].collider);
            if (seenZombie != null)
            {
                break;
            }

            // 视线正中第一个实体不是丧尸（墙/地板/道具）：不要在这里直接放弃，
            // 跳出去走下面基于夹角的判定（它内部自己会做遮挡检测）。
            break;
        }

        if (seenZombie == null)
        {
            seenZombie = FindLookedAtZombieByAngle();
            if (seenZombie == null)
            {
                return;
            }
        }

        Vector3 toZombie = (seenZombie.transform.position + Vector3.up * 1.1f) - cachedCamera.transform.position;
        float angle = Vector3.Angle(cachedCamera.transform.forward, toZombie);
        if (angle > zombieRevealViewAngle)
        {
            return;
        }

        zombieRevealTriggered = true;
        StartCoroutine(ZombieRevealRoutine());
    }

    // Reveal beat: shock SFX + chase music play together. The music has its own (longer) timeline,
    // while Dean's line fires the moment the SFX ends - the two run in parallel.
    private IEnumerator ZombieRevealRoutine()
    {
        if (GameMusicManager.Instance != null)
        {
            GameMusicManager.Instance.PlayChase();
        }

        // Independent music timeline so it keeps playing regardless of when the voice starts.
        StartCoroutine(RevealMusicRoutine());

        AudioClip sfx = GetZombieRevealSfxClip();
        float wait = 0f;
        if (sfx != null)
        {
            PlayClip(sfx);
            wait = sfx.length;
        }

        yield return new WaitForSeconds(wait + Mathf.Max(0f, zombieRevealVoiceGap));

        AudioClip voice = GetZombieRevealClip();
        PlayVoice(voice);
        if (showSubtitles && SubtitleManager.Instance != null)
        {
            SubtitleManager.Instance.ShowSequenceTimed(zombieRevealSubtitleLines, zombieRevealSubtitleSeconds);
        }
    }

    private IEnumerator RevealMusicRoutine()
    {
        yield return new WaitForSeconds(Mathf.Max(0f, zombieRevealMusicHold));

        if (GameMusicManager.Instance != null)
        {
            GameMusicManager.Instance.FadeOutCurrent(zombieRevealMusicFadeOut);
        }
    }

    private AudioClip GetZombieRevealSfxClip()
    {
        if (zombieRevealSfxClip == null && !string.IsNullOrEmpty(zombieRevealSfxResource))
        {
            zombieRevealSfxClip = Resources.Load<AudioClip>(zombieRevealSfxResource);
        }

        return zombieRevealSfxClip;
    }

    // The moment the player first picks up the key: rat-on-steel crash, then an enraged snarl,
    // then Dean's "find somewhere to hide" line. The zombie's own AI switches to circling on key.
    private void TickKeyPickupSequence()
    {
        if (keyPickupSequencePlayed || PlayerInventory.Instance == null || !PlayerInventory.Instance.HasKey)
        {
            return;
        }

        keyPickupSequencePlayed = true;
        StartCoroutine(KeyPickupSequenceRoutine());
    }

    private IEnumerator KeyPickupSequenceRoutine()
    {
        // Dean's relieved "got the key" line (PlayVoice cuts off any earlier line, e.g. the reveal).
        AudioClip line1 = Resources.Load<AudioClip>(deanKeyGetVoiceResource);
        PlayVoice(line1);
        if (showSubtitles && SubtitleManager.Instance != null)
        {
            SubtitleManager.Instance.ShowSequenceTimed(deanKeyGetSubtitleLines, deanKeyGetSubtitleSeconds);
        }

        // Rat scuttles in near the END of his line.
        float line1Length = line1 != null ? line1.length : 6f;
        float ratAt = Mathf.Max(0f, line1Length - Mathf.Max(0f, ratBeforeLine1End));
        yield return new WaitForSeconds(ratAt);
        StartCoroutine(PlayMouseClipWithoutLastSecond(Resources.Load<AudioClip>(keyRatSfxResource)));

        // Schedule the steel independently so changing it never shifts shock, zombie or Dean.
        float remainingLineTime = Mathf.Max(0f, line1Length - ratAt);
        AudioClip steelClip = Resources.Load<AudioClip>(keyCrashSfxResource);
        StartCoroutine(PlayClipAfterDelay(steelClip, Mathf.Max(0f, remainingLineTime + steelAfterKeyGetDelay)));
        yield return new WaitForSeconds(remainingLineTime);
        PlayClip(Resources.Load<AudioClip>(keyShockSfxResource));
        yield return new WaitForSeconds(Mathf.Max(0f, enrageDelay));

        // Enraged roar, then the chase music kicks in and keeps playing (the hunt is on).
        PlayClip(Resources.Load<AudioClip>(zombieEnrageResource));
        if (GameMusicManager.Instance != null)
        {
            GameMusicManager.Instance.PlayChase();
        }
        yield return new WaitForSeconds(Mathf.Max(0f, deanHideDelay));

        PlayVoice(Resources.Load<AudioClip>(deanHideVoiceResource)); // "I need to hide"
        if (showSubtitles && SubtitleManager.Instance != null)
        {
            SubtitleManager.Instance.ShowSequenceTimed(deanHideSubtitleLines, deanHideSubtitleSeconds);
        }
    }

    private IEnumerator PlayClipAfterDelay(AudioClip clip, float delay)
    {
        if (delay > 0f)
        {
            yield return new WaitForSeconds(delay);
        }

        PlayClip(clip);
    }

    private AudioSource mouseAudioSource;

    private IEnumerator PlayMouseClipWithoutLastSecond(AudioClip clip)
    {
        if (clip == null || state == FlowState.Won || state == FlowState.Dead)
        {
            yield break;
        }

        if (mouseAudioSource == null)
        {
            mouseAudioSource = gameObject.AddComponent<AudioSource>();
            mouseAudioSource.playOnAwake = false;
            mouseAudioSource.spatialBlend = 0f;
        }

        mouseAudioSource.Stop();
        mouseAudioSource.clip = clip;
        mouseAudioSource.Play();

        float playDuration = Mathf.Max(0f, clip.length - 1f);
        if (playDuration > 0f)
        {
            yield return new WaitForSeconds(playDuration);
        }

        if (mouseAudioSource != null && mouseAudioSource.clip == clip)
        {
            mouseAudioSource.Stop();
            mouseAudioSource.clip = null;
        }
    }

    // Dedicated voice channel so a new Dean line cuts off the previous one (no overlapping voices).
    private AudioSource voiceAudioSource;

    private void PlayVoice(AudioClip clip)
    {
        if (clip == null || state == FlowState.Won || state == FlowState.Dead)
        {
            return;
        }

        if (voiceAudioSource == null)
        {
            voiceAudioSource = gameObject.AddComponent<AudioSource>();
            voiceAudioSource.playOnAwake = false;
            voiceAudioSource.spatialBlend = 0f;
        }

        voiceAudioSource.Stop();
        voiceAudioSource.clip = clip;
        voiceAudioSource.Play();
    }

    private ZombieAI FindLookedAtZombieByAngle()
    {
        ZombieAI[] zombies = FindObjectsOfType<ZombieAI>(true);
        ZombieAI bestZombie = null;
        float bestAngle = zombieRevealViewAngle;

        for (int i = 0; i < zombies.Length; i++)
        {
            ZombieAI zombie = zombies[i];
            if (zombie == null || !zombie.gameObject.activeInHierarchy)
            {
                continue;
            }

            Vector3 target = zombie.transform.position + Vector3.up * 1.1f;
            Vector3 toZombie = target - cachedCamera.transform.position;
            float distance = toZombie.magnitude;
            if (distance > zombieRevealMaxDistance || distance <= 0.01f)
            {
                continue;
            }

            float angle = Vector3.Angle(cachedCamera.transform.forward, toZombie);
            if (angle > bestAngle)
            {
                continue;
            }

            if (Physics.Raycast(cachedCamera.transform.position, toZombie.normalized, out RaycastHit hit, distance, ~0, QueryTriggerInteraction.Collide))
            {
                ZombieAI hitZombie = FindZombieFromCollider(hit.collider);
                if (hitZombie != zombie)
                {
                    continue;
                }
            }

            bestAngle = angle;
            bestZombie = zombie;
        }

        return bestZombie;
    }

    private static bool IsIgnoredRevealHit(Collider hitCollider)
    {
        if (hitCollider == null)
        {
            return true;
        }

        return hitCollider.CompareTag("Player") || hitCollider.CompareTag("MainCamera");
    }

    private static ZombieAI FindZombieFromCollider(Collider hitCollider)
    {
        if (hitCollider == null)
        {
            return null;
        }

        ZombieAI zombie = hitCollider.GetComponentInParent<ZombieAI>();
        if (zombie != null)
        {
            return zombie;
        }

        zombie = hitCollider.GetComponentInChildren<ZombieAI>();
        if (zombie != null)
        {
            return zombie;
        }

        ZombieAI[] zombies = FindObjectsOfType<ZombieAI>(true);
        Transform hitTransform = hitCollider.transform;
        for (int i = 0; i < zombies.Length; i++)
        {
            if (zombies[i] == null)
            {
                continue;
            }

            if (hitTransform == zombies[i].transform
                || hitTransform.IsChildOf(zombies[i].transform)
                || zombies[i].transform.IsChildOf(hitTransform))
            {
                return zombies[i];
            }
        }

        return null;
    }

    private bool IsRayHoveringButton(Collider buttonCollider, out bool isSelecting)
    {
        isSelecting = false;
        if (buttonCollider == null)
        {
            return false;
        }

        if (menuRayInteractors == null || menuRayInteractors.Length == 0)
        {
            menuRayInteractors = FindObjectsOfType<XRRayInteractor>(true);
        }

        bool isHovering = false;
        for (int i = 0; i < menuRayInteractors.Length; i++)
        {
            XRRayInteractor rayInteractor = menuRayInteractors[i];
            if (rayInteractor == null || !rayInteractor.isActiveAndEnabled)
            {
                continue;
            }

            if (rayInteractor.TryGetCurrent3DRaycastHit(out RaycastHit hit) && hit.collider == buttonCollider)
            {
                isHovering = true;
                isSelecting |= rayInteractor.isSelectActive
                    || (rayInteractor.xrController != null && rayInteractor.xrController.activateInteractionState.active);
            }
        }

        return isHovering;
    }

    private void SetMenuButtonRayHover(Image buttonImage, Outline buttonOutline, bool isHovering)
    {
        if (buttonImage != null)
        {
            buttonImage.color = isHovering
                ? new Color(0.45f, 0.045f, 0.035f, 0.92f)
                : new Color(0.12f, 0.015f, 0.015f, 0.78f);
        }

        if (buttonOutline != null)
        {
            buttonOutline.effectDistance = isHovering ? new Vector2(7f, -7f) : new Vector2(4f, -4f);
        }
    }

    private void RefreshFadeOverlayCamera()
    {
        if (fadeOverlayCanvas == null && fadeOverlay != null)
        {
            fadeOverlayCanvas = fadeOverlay.GetComponent<Canvas>();
        }

        if (fadeOverlayCanvas == null)
        {
            return;
        }

        Camera targetCamera = ResolveCamera();
        if (targetCamera == null)
        {
            return;
        }

        fadeOverlayCanvas.renderMode = RenderMode.ScreenSpaceCamera;
        fadeOverlayCanvas.worldCamera = targetCamera;
        fadeOverlayCanvas.planeDistance = Mathf.Max(0.01f, targetCamera.nearClipPlane + 0.01f);
    }

    private void CaptureGameplayPose()
    {
        if (hasGameplayRootPose)
        {
            return;
        }

        cachedCamera = ResolveCamera();
        playerRoot = ResolvePlayerRoot(cachedCamera);
        if (playerRoot == null)
        {
            return;
        }

        gameplayRootPosition = playerRoot.position;
        gameplayRootRotation = playerRoot.rotation;
        hasGameplayRootPose = true;

        EnsureSafetyFloor();
    }

    private GameObject safetyFloor;

    // Backup floor just below the spawn so the player can never fall out of the world. Kept isolated:
    // on the "Ignore Raycast" layer (so zombie vision / reveal raycasts skip it) and below the real
    // floor (so normal walking still uses the real floor). Physics collisions ignore layer masks, so
    // the CharacterController still lands on it.
    private void EnsureSafetyFloor()
    {
        if (safetyFloor != null)
        {
            return;
        }

        safetyFloor = new GameObject("SafetyFloor");
        safetyFloor.layer = 2; // built-in "Ignore Raycast" layer
        safetyFloor.transform.position = new Vector3(
            gameplayRootPosition.x,
            gameplayRootPosition.y - 0.3f,
            gameplayRootPosition.z);

        BoxCollider box = safetyFloor.AddComponent<BoxCollider>();
        box.size = new Vector3(500f, 0.2f, 500f);

        // The player sits in the start-menu void stage (e.g. y = -1000) while looking at the title,
        // which has no floor. Put one there too so they can't fall through it at the menu.
        if (useExternalStartMenuStage)
        {
            GameObject menuFloor = new GameObject("SafetyFloorMenu");
            menuFloor.layer = 2;
            menuFloor.transform.position = new Vector3(
                startMenuStagePosition.x,
                startMenuStagePosition.y - 0.3f,
                startMenuStagePosition.z);

            BoxCollider menuBox = menuFloor.AddComponent<BoxCollider>();
            menuBox.size = new Vector3(500f, 0.2f, 500f);
        }
    }

    private void MovePlayerToStartMenuStage()
    {
        if (!useExternalStartMenuStage)
        {
            return;
        }

        cachedCamera = ResolveCamera();
        playerRoot = ResolvePlayerRoot(cachedCamera);
        if (playerRoot == null)
        {
            return;
        }

        playerRoot.position = startMenuStagePosition;
        playerRoot.rotation = Quaternion.Euler(startMenuStageEuler);
        menuRootLockRotation = playerRoot.rotation;

        if (cachedCamera != null)
        {
            menuCameraLockPosition = cachedCamera.transform.position;
            menuCameraLockRotation = cachedCamera.transform.rotation;
            hasMenuCameraLock = true;
        }
    }

    private void RestorePlayerToGameplayPose()
    {
        if (!hasGameplayRootPose || playerRoot == null)
        {
            return;
        }

        playerRoot.position = gameplayRootPosition;
        playerRoot.rotation = gameplayRootRotation;
        hasMenuCameraLock = false;
    }

    private void LockPlayerInStartMenuStage()
    {
        if (!useExternalStartMenuStage)
        {
            return;
        }

        if (playerRoot == null)
        {
            cachedCamera = ResolveCamera();
            playerRoot = ResolvePlayerRoot(cachedCamera);
        }

        if (playerRoot == null)
        {
            return;
        }

        if (cachedCamera == null)
        {
            cachedCamera = ResolveCamera();
        }

        playerRoot.position = startMenuStagePosition;
        playerRoot.rotation = menuRootLockRotation;

        // Lock the CAMERA position too (not just the rig root): each frame re-seat the rig so the
        // camera stays at the captured menu spot, cancelling any drift/fall. Head rotation stays free.
        if (hasMenuCameraLock)
        {
            ApplyCutsceneCameraPositionOnly(menuCameraLockPosition);
        }
    }

    private void CacheLocomotionBehaviours()
    {
        cachedPausedBehaviours.Clear();
        cachedPausedBehaviourStates.Clear();

        if (locomotionBehaviours != null)
        {
            for (int i = 0; i < locomotionBehaviours.Length; i++)
            {
                AddPausedBehaviour(locomotionBehaviours[i]);
            }
        }

        if (!autoFindLocomotionBehaviours)
        {
            return;
        }

        GameObject playerRoot = GameObject.FindGameObjectWithTag(playerTag);
        if (playerRoot == null)
        {
            CacheSceneGameplayBehaviours();
            return;
        }

        Behaviour[] behaviours = playerRoot.GetComponentsInChildren<Behaviour>(true);
        for (int i = 0; i < behaviours.Length; i++)
        {
            Behaviour behaviour = behaviours[i];
            if (behaviour != null && IsLocomotionBehaviour(behaviour))
            {
                AddPausedBehaviour(behaviour);
            }
        }

        CacheSceneGameplayBehaviours();
    }

    private void CacheSceneGameplayBehaviours()
    {
        Behaviour[] allBehaviours = FindObjectsOfType<Behaviour>(true);
        for (int i = 0; i < allBehaviours.Length; i++)
        {
            Behaviour behaviour = allBehaviours[i];
            if (behaviour == null || behaviour == this)
            {
                continue;
            }

            if (IsLocomotionBehaviour(behaviour) || IsGameplayBehaviour(behaviour))
            {
                AddPausedBehaviour(behaviour);
            }
        }
    }

    private void AddPausedBehaviour(Behaviour behaviour)
    {
        if (behaviour == null || cachedPausedBehaviours.Contains(behaviour))
        {
            return;
        }

        cachedPausedBehaviours.Add(behaviour);
        cachedPausedBehaviourStates.Add(behaviour.enabled);
    }

    private void SetGameplayEnabled(bool enabled)
    {
        for (int i = 0; i < cachedPausedBehaviours.Count; i++)
        {
            Behaviour behaviour = cachedPausedBehaviours[i];
            if (behaviour == null)
            {
                continue;
            }

            behaviour.enabled = enabled ? cachedPausedBehaviourStates[i] : false;
        }

        // Also toggle the player's CharacterController. While disabled (menu/intro) gravity can't
        // pull the rig down through the empty void or accumulate downward velocity, which is what
        // made the player "fall from the sky" on the headset. Re-enabled when real gameplay starts.
        SetPlayerCharacterControllerEnabled(enabled);
    }

    private CharacterController playerCharacterController;
    private bool playerCharacterControllerInitialEnabled = true;
    private bool hasResolvedCharacterController;

    private void SetPlayerCharacterControllerEnabled(bool enabled)
    {
        if (!hasResolvedCharacterController)
        {
            Transform root = ResolvePlayerRoot(ResolveCamera());
            if (root != null)
            {
                playerCharacterController = root.GetComponentInChildren<CharacterController>(true);
                if (playerCharacterController != null)
                {
                    playerCharacterControllerInitialEnabled = playerCharacterController.enabled;
                    hasResolvedCharacterController = true;
                }
            }
        }

        if (playerCharacterController != null)
        {
            playerCharacterController.enabled = enabled ? playerCharacterControllerInitialEnabled : false;
        }
    }

    private static bool IsLocomotionBehaviour(Behaviour behaviour)
    {
        string typeName = behaviour.GetType().Name;

        return typeName.IndexOf("MoveProvider", System.StringComparison.OrdinalIgnoreCase) >= 0
            || typeName.IndexOf("TurnProvider", System.StringComparison.OrdinalIgnoreCase) >= 0
            || typeName.IndexOf("TeleportationProvider", System.StringComparison.OrdinalIgnoreCase) >= 0
            || typeName.IndexOf("Locomotion", System.StringComparison.OrdinalIgnoreCase) >= 0
            || typeName.IndexOf("JumpGravityMotor", System.StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private bool IsGameplayBehaviour(Behaviour behaviour)
    {
        if (!pauseGameplayBehaviours)
        {
            return false;
        }

        string typeName = behaviour.GetType().Name;
        return typeName == "PlayerInteractionInput"
            || typeName == "ZombieAI";
    }

    private void PlayClip(AudioClip clip)
    {
        if (clip == null || state == FlowState.Won || state == FlowState.Dead)
        {
            return;
        }

        if (oneShotAudioSource == null)
        {
            oneShotAudioSource = gameObject.GetComponent<AudioSource>();
            if (oneShotAudioSource == null)
            {
                oneShotAudioSource = gameObject.AddComponent<AudioSource>();
            }

            oneShotAudioSource.playOnAwake = false;
            oneShotAudioSource.spatialBlend = 0f;
        }

        oneShotAudioSource.PlayOneShot(clip);
    }

    private void FadeOutGameplayAudio(float duration)
    {
        StartCoroutine(FadeOutGameplayAudioRoutine(Mathf.Max(0f, duration)));
    }

    private IEnumerator FadeOutGameplayAudioRoutine(float duration)
    {
        AudioSource[] allSources = FindObjectsOfType<AudioSource>(true);
        List<AudioSource> sources = new List<AudioSource>();
        List<float> startVolumes = new List<float>();
        Transform musicRoot = GameMusicManager.Instance != null ? GameMusicManager.Instance.transform : null;

        for (int i = 0; i < allSources.Length; i++)
        {
            AudioSource source = allSources[i];
            if (source == null || !source.isPlaying)
            {
                continue;
            }

            if (musicRoot != null && (source.transform == musicRoot || source.transform.IsChildOf(musicRoot)))
            {
                continue;
            }

            sources.Add(source);
            startVolumes.Add(source.volume);
        }

        float elapsed = 0f;
        float safeDuration = Mathf.Max(0.01f, duration);
        while (elapsed < safeDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / safeDuration));
            for (int i = 0; i < sources.Count; i++)
            {
                if (sources[i] != null)
                {
                    sources[i].volume = Mathf.Lerp(startVolumes[i], 0f, t);
                }
            }

            yield return null;
        }

        for (int i = 0; i < sources.Count; i++)
        {
            AudioSource source = sources[i];
            if (source == null)
            {
                continue;
            }

            source.Stop();
            source.volume = startVolumes[i];
        }
    }

    private AudioClip GetIntroWakeupClip()
    {
        if (introWakeupClip == null && !string.IsNullOrEmpty(introWakeupClipResource))
        {
            introWakeupClip = Resources.Load<AudioClip>(introWakeupClipResource);
        }

        return introWakeupClip;
    }

    private AudioClip GetZombieRevealClip()
    {
        if (zombieRevealClip == null && !string.IsNullOrEmpty(zombieRevealClipResource))
        {
            zombieRevealClip = Resources.Load<AudioClip>(zombieRevealClipResource);
        }

        return zombieRevealClip;
    }

    private void EnsureDefaultUI()
    {
        if (!autoCreateStartMenu)
        {
            return;
        }

        Camera targetCamera = ResolveCamera();
        if (targetCamera == null)
        {
            return;
        }

        if (startMenu == null)
        {
            startMenu = CreateStartMenu(targetCamera);
        }

        if (fadeOverlay == null && useFadeOverlay)
        {
            fadeOverlay = CreateFadeOverlay(targetCamera);
        }

        if (winScreen == null)
        {
            winScreen = CreateResultImageScreen(targetCamera, "WinScreenCanvas", winScreenBackground, winScreenBackgroundResource,
                out winButton, out winButtonImage, out winButtonOutline, out winButtonCollider);
            SetCanvasVisible(winScreen, false);
        }

        if (deathScreen == null)
        {
            deathScreen = CreateResultImageScreen(targetCamera, "DeathScreenCanvas", deathScreenBackground, deathScreenBackgroundResource,
                out deathButton, out deathButtonImage, out deathButtonOutline, out deathButtonCollider);
            SetCanvasVisible(deathScreen, false);
        }

        if (startMenuVoid == null)
        {
            startMenuVoid = CreateStartMenuVoid(targetCamera);
        }

        EnsureEventSystem();
    }

    private CanvasGroup CreateStartMenu(Camera targetCamera)
    {
        GameObject canvasObject = new GameObject(
            "StartMenuCanvas",
            typeof(RectTransform),
            typeof(Canvas),
            typeof(CanvasGroup),
            typeof(CanvasScaler),
            typeof(GraphicRaycaster),
            typeof(TrackedDeviceGraphicRaycaster));

        SetupFixedWorldCanvas(canvasObject, targetCamera, startMenuDistance);

        CanvasGroup group = canvasObject.GetComponent<CanvasGroup>();
        RectTransform canvasRect = canvasObject.GetComponent<RectTransform>();
        canvasRect.sizeDelta = startMenuSize;

        Texture2D backgroundTexture = startMenuBackground;
        if (backgroundTexture == null && !string.IsNullOrEmpty(startMenuBackgroundResource))
        {
            backgroundTexture = Resources.Load<Texture2D>(startMenuBackgroundResource);
        }

        GameObject backgroundObject = new GameObject("TitleBackground", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
        backgroundObject.transform.SetParent(canvasObject.transform, false);

        RectTransform backgroundRect = backgroundObject.GetComponent<RectTransform>();
        backgroundRect.anchorMin = Vector2.zero;
        backgroundRect.anchorMax = Vector2.one;
        backgroundRect.offsetMin = Vector2.zero;
        backgroundRect.offsetMax = Vector2.zero;

        RawImage backgroundImage = backgroundObject.GetComponent<RawImage>();
        backgroundImage.texture = backgroundTexture;
        backgroundImage.color = backgroundTexture != null ? Color.white : new Color(0.02f, 0.025f, 0.03f, 1f);
        backgroundImage.raycastTarget = false;

        GameObject shadeObject = new GameObject("RightButtonShade", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        shadeObject.transform.SetParent(canvasObject.transform, false);

        RectTransform shadeRect = shadeObject.GetComponent<RectTransform>();
        shadeRect.anchorMin = new Vector2(0.5f, 0f);
        shadeRect.anchorMax = Vector2.one;
        shadeRect.offsetMin = new Vector2(-60f, 0f);
        shadeRect.offsetMax = Vector2.zero;

        Image shadeImage = shadeObject.GetComponent<Image>();
        shadeImage.color = new Color(0f, 0f, 0f, 0.28f);
        shadeImage.raycastTarget = false;

        startButton = CreateStartButton(canvasObject.transform);
        startButton.onClick.AddListener(StartGame);

        return group;
    }

    private CanvasGroup CreateResultImageScreen(Camera targetCamera, string objectName, Texture2D texture, string resourceName,
        out Button button, out Image buttonImage, out Outline buttonOutline, out Collider buttonCollider)
    {
        GameObject canvasObject = new GameObject(
            objectName,
            typeof(RectTransform),
            typeof(Canvas),
            typeof(CanvasGroup),
            typeof(CanvasScaler),
            typeof(GraphicRaycaster),
            typeof(TrackedDeviceGraphicRaycaster));

        SetupCameraLockedCanvas(canvasObject, targetCamera, startMenuDistance);

        RectTransform canvasRect = canvasObject.GetComponent<RectTransform>();
        canvasRect.sizeDelta = startMenuSize;

        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = startMenuSize;

        Texture2D backgroundTexture = texture;
        if (backgroundTexture == null && !string.IsNullOrEmpty(resourceName))
        {
            backgroundTexture = Resources.Load<Texture2D>(resourceName);
        }

        GameObject imageObject = new GameObject("Background", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
        imageObject.transform.SetParent(canvasObject.transform, false);

        RectTransform imageRect = imageObject.GetComponent<RectTransform>();
        imageRect.anchorMin = Vector2.zero;
        imageRect.anchorMax = Vector2.one;
        imageRect.offsetMin = Vector2.zero;
        imageRect.offsetMax = Vector2.zero;

        RawImage image = imageObject.GetComponent<RawImage>();
        image.texture = backgroundTexture;
        image.color = backgroundTexture != null ? Color.white : Color.black;
        image.raycastTarget = false;

        button = CreateMenuButton(
            canvasObject.transform,
            "DeathNewGameButton",
            deathButtonPosition,
            deathButtonSize,
            deathButtonText,
            out buttonImage,
            out buttonOutline,
            out buttonCollider);
        button.onClick.AddListener(QuitGame);

        return canvasObject.GetComponent<CanvasGroup>();
    }

    private Button CreateStartButton(Transform parent)
    {
        return CreateMenuButton(
            parent,
            "NewGameButton",
            startButtonPosition,
            startButtonSize,
            startButtonText,
            out startButtonImage,
            out startButtonOutline,
            out startButtonCollider);
    }

    private Button CreateMenuButton(
        Transform parent,
        string objectName,
        Vector2 anchoredPosition,
        Vector2 size,
        string labelText,
        out Image buttonImage,
        out Outline buttonOutline,
        out Collider buttonCollider)
    {
        GameObject buttonObject = new GameObject(objectName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(parent, false);

        RectTransform buttonRect = buttonObject.GetComponent<RectTransform>();
        buttonRect.anchorMin = new Vector2(0.5f, 0.5f);
        buttonRect.anchorMax = new Vector2(0.5f, 0.5f);
        buttonRect.anchoredPosition = anchoredPosition;
        buttonRect.sizeDelta = size;

        buttonImage = buttonObject.GetComponent<Image>();
        buttonImage.color = new Color(0.12f, 0.015f, 0.015f, 0.78f);
        buttonOutline = buttonObject.AddComponent<Outline>();
        buttonOutline.effectColor = new Color(0.95f, 0.12f, 0.08f, 0.9f);
        buttonOutline.effectDistance = new Vector2(4f, -4f);

        BoxCollider boxCollider = buttonObject.AddComponent<BoxCollider>();
        boxCollider.size = new Vector3(size.x, size.y, 30f);
        boxCollider.center = Vector3.zero;
        buttonCollider = boxCollider;

        Button button = buttonObject.GetComponent<Button>();
        ColorBlock colors = button.colors;
        colors.normalColor = new Color(0.12f, 0.015f, 0.015f, 0.78f);
        colors.highlightedColor = new Color(0.45f, 0.045f, 0.035f, 0.92f);
        colors.pressedColor = new Color(0.72f, 0.08f, 0.055f, 1f);
        colors.selectedColor = colors.highlightedColor;
        colors.disabledColor = new Color(0.08f, 0.08f, 0.08f, 0.45f);
        button.colors = colors;

        GameObject textObject = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        textObject.transform.SetParent(buttonObject.transform, false);

        RectTransform textRect = textObject.GetComponent<RectTransform>();
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = Vector2.zero;
        textRect.offsetMax = Vector2.zero;

        TextMeshProUGUI label = textObject.GetComponent<TextMeshProUGUI>();
        label.text = labelText;
        label.fontSize = 56f;
        label.fontStyle = FontStyles.Bold;
        label.alignment = TextAlignmentOptions.Center;
        label.color = new Color(0.93f, 0.9f, 0.84f, 1f);
        label.raycastTarget = false;

        return button;
    }

    private CanvasGroup CreateFadeOverlay(Camera targetCamera)
    {
        GameObject canvasObject = new GameObject(
            "GameFadeOverlayCanvas",
            typeof(RectTransform),
            typeof(Canvas),
            typeof(CanvasGroup),
            typeof(CanvasScaler),
            typeof(GraphicRaycaster));

        RectTransform canvasRect = canvasObject.GetComponent<RectTransform>();
        canvasRect.sizeDelta = startMenuSize;

        Canvas canvas = canvasObject.GetComponent<Canvas>();
        fadeOverlayCanvas = canvas;
        canvas.renderMode = RenderMode.ScreenSpaceCamera;
        canvas.worldCamera = targetCamera;
        canvas.planeDistance = Mathf.Max(0.01f, targetCamera.nearClipPlane + 0.01f);
        canvas.overrideSorting = true;
        canvas.sortingOrder = short.MaxValue;

        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = startMenuSize;

        GameObject fadeObject = new GameObject("BlackFade", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
        fadeObject.transform.SetParent(canvasObject.transform, false);

        RectTransform fadeRect = fadeObject.GetComponent<RectTransform>();
        fadeRect.anchorMin = Vector2.zero;
        fadeRect.anchorMax = Vector2.one;
        fadeRect.offsetMin = Vector2.zero;
        fadeRect.offsetMax = Vector2.zero;

        RawImage fadeImage = fadeObject.GetComponent<RawImage>();
        fadeImage.texture = Texture2D.whiteTexture;
        fadeImage.color = Color.black;
        fadeImage.raycastTarget = false;

        return canvasObject.GetComponent<CanvasGroup>();
    }

    private void SetupFixedWorldCanvas(GameObject canvasObject, Camera targetCamera, float distance)
    {
        canvasObject.transform.position = targetCamera.transform.position + targetCamera.transform.forward * distance;
        canvasObject.transform.rotation = targetCamera.transform.rotation;
        canvasObject.transform.localScale = Vector3.one * startMenuWorldScale;

        SetupCanvasRenderSettings(canvasObject, targetCamera);
    }

    private void SetupCameraLockedCanvas(GameObject canvasObject, Camera targetCamera, float distance)
    {
        canvasObject.transform.SetParent(targetCamera.transform, false);
        canvasObject.transform.localPosition = new Vector3(0f, 0f, distance);
        canvasObject.transform.localRotation = Quaternion.identity;
        canvasObject.transform.localScale = Vector3.one * startMenuWorldScale;

        SetupCanvasRenderSettings(canvasObject, targetCamera);
    }

    private static void SetupCanvasRenderSettings(GameObject canvasObject, Camera targetCamera)
    {
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = targetCamera;
        canvas.overrideSorting = true;
        canvas.sortingOrder = short.MaxValue;
    }

    private GameObject CreateStartMenuVoid(Camera targetCamera)
    {
        GameObject voidObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
        voidObject.name = "StartMenuBlackVoid";
        voidObject.transform.position = useExternalStartMenuStage ? startMenuStagePosition : targetCamera.transform.position;
        voidObject.transform.rotation = Quaternion.identity;
        voidObject.transform.localScale = Vector3.one * startMenuVoidSize;

        Collider voidCollider = voidObject.GetComponent<Collider>();
        if (voidCollider != null)
        {
            Destroy(voidCollider);
        }

        MeshRenderer renderer = voidObject.GetComponent<MeshRenderer>();
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null)
        {
            shader = Shader.Find("Unlit/Color");
        }

        Material material = new Material(shader);
        material.color = Color.black;
        material.renderQueue = 1000;
        if (material.HasProperty("_BaseColor"))
        {
            material.SetColor("_BaseColor", Color.black);
        }

        if (material.HasProperty("_Cull"))
        {
            material.SetInt("_Cull", (int)CullMode.Off);
        }

        renderer.sharedMaterial = material;
        return voidObject;
    }

    private void SetStartMenuVoidVisible(bool visible)
    {
        if (startMenuVoid != null)
        {
            startMenuVoid.SetActive(visible);
        }
    }

    private Camera ResolveCamera()
    {
        cachedCamera = Camera.main != null ? Camera.main : FindObjectOfType<Camera>();
        return cachedCamera;
    }

    private Transform ResolvePlayerRoot(Camera targetCamera)
    {
        GameObject taggedPlayer = GameObject.FindGameObjectWithTag(playerTag);
        if (taggedPlayer != null)
        {
            return taggedPlayer.transform;
        }

        if (targetCamera == null)
        {
            return null;
        }

        Transform root = targetCamera.transform;
        while (root.parent != null)
        {
            root = root.parent;
        }

        return root;
    }

    private static void EnsureEventSystem()
    {
        if (EventSystem.current != null)
        {
            if (EventSystem.current.GetComponent<XRUIInputModule>() == null)
            {
                EventSystem.current.gameObject.AddComponent<XRUIInputModule>();
            }

            return;
        }

        GameObject eventSystemObject = new GameObject("EventSystem", typeof(EventSystem), typeof(XRUIInputModule));
        EventSystem.current = eventSystemObject.GetComponent<EventSystem>();
    }
}
