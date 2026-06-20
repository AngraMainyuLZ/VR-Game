using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Patrol + chase AI for the Zombie.
///
/// Behaviour:
/// - Walks between the waypoints in <see cref="patrolWaypoints"/> in order (looping).
/// - Each frame checks whether the player is visible (within range, inside the
///   view cone, and not blocked by geometry). If so, switches to chasing.
/// - While chasing, runs toward the player. When the player has stayed out of
///   sight for <see cref="loseSightDelay"/> seconds, returns to the nearest
///   patrol point and resumes patrolling.
///
/// Requirements:
/// - A baked NavMesh covering the patrol area (Window > AI > Navigation, then Bake).
/// - A <see cref="NavMeshAgent"/> on the same GameObject (added automatically).
/// - The player root (XR Origin) must be tagged "Player".
///
/// The animator is optional. If assigned, states are played by name, so it works
/// with the existing Zombie.controller (which has no parameters).
/// </summary>
[RequireComponent(typeof(NavMeshAgent))]
public sealed class ZombieAI : MonoBehaviour
{
    public static bool AreZombiesActive { get; private set; }

    private enum State
    {
        Patrol,
        Chase,
    }

    [Header("Patrol")]
    [Tooltip("Default route, used while the player does NOT have the key. Empty Transforms placed in the scene.")]
    [SerializeField] private List<Transform> patrolWaypoints = new List<Transform>();

    [Tooltip("Alternate route, used once the player has picked up the key (PlayerInventory.HasKey == true). Falls back to the default route if left empty.")]
    [SerializeField] private List<Transform> patrolWaypointsWithKey = new List<Transform>();

    [Tooltip("How close (metres) the zombie must get to a waypoint before moving to the next one.")]
    [SerializeField] private float waypointArriveDistance = 0.6f;

    [Tooltip("Seconds to pause at each waypoint before continuing.")]
    [SerializeField] private float waypointWaitTime = 0.5f;

    [Tooltip("Move speed while patrolling.")]
    [SerializeField] private float patrolSpeed = 1.8f;

    [Tooltip("Runtime floor for patrol speed, so old scene instances that serialized a slow value still move at the intended pace.")]
    [SerializeField] private float minimumPatrolSpeed = 1.8f;

    [Header("Spawn Patrol")]
    [Tooltip("On activation (after the intro), move the named zombie's patrol waypoints to the Z values below. Keeps the normal checkpoint patrol.")]
    [SerializeField] private bool useFixedSpawnOnActivate = true;
    [Tooltip("Only the zombie GameObject with this name gets adjusted. Leave empty to apply to all.")]
    [SerializeField] private string fixedSpawnZombieName = "Zombie_2";
    [Tooltip("New Z for each patrol waypoint, index-matched. e.g. {24, -14} = patrol between z=24 and z=-14.")]
    [SerializeField] private float[] waypointZOverrides = { 24f, -14f };

    [Header("Key: Circle Patrol")]
    [Tooltip("When the player picks up the key, switch this zombie to circling the locker room.")]
    [SerializeField] private bool circlePatrolOnKey = true;
    [Tooltip("Radius (metres) of the circle the zombie walks around the locker room.")]
    [SerializeField] private float circleRadius = 7f;
    [Tooltip("How many points make up the circle (more = smoother loop).")]
    [SerializeField] private int circlePointCount = 8;
    [Tooltip("Circle center. Leave (0,0,0) to auto-use the cabinet/locker position in the scene.")]
    [SerializeField] private Vector3 circleCenterOverride = Vector3.zero;
    [Tooltip("Also teleport the zombie to the spawn position below on activation (starts at the first patrol point, no long walk-in).")]
    [SerializeField] private bool warpToSpawn = true;
    [Tooltip("Spawn position used when 'Warp To Spawn' is on.")]
    [SerializeField] private Vector3 spawnPosition = new Vector3(-9.8f, 0f, 24f);

    [Header("Chase")]
    [Tooltip("Move speed while chasing the player. Keep slightly above the player's move speed.")]
    [SerializeField] private float chaseSpeed = 5f;

    [Tooltip("Runtime safety floor for old scene instances that may still serialize chaseSpeed too low.")]
    [SerializeField] private float minimumChaseSpeed = 5f;

    [Tooltip("Seconds the player must stay out of sight before the zombie gives up the chase.")]
    [SerializeField] private float loseSightDelay = 3f;

    [Header("Vision")]
    [Tooltip("Player root must be tagged with this to be detected.")]
    [SerializeField] private string playerTag = "MainCamera";

    [Tooltip("Maximum distance the zombie can see the player.")]
    [SerializeField] private float sightRange = 10f;

    [Tooltip("Runtime cap on sight distance, so old scene instances that serialized a huge value still use a sane range.")]
    [SerializeField] private float maxSightRange = 30f;

    [Tooltip("Total horizontal field of view in degrees (e.g. 120 = 60 each side).")]
    [SerializeField] private float fieldOfView = 120f;

    [Tooltip("Runtime cap on field of view, so old scene instances that serialized a huge value still use a sane cone.")]
    [SerializeField] private float maxFieldOfView = 90f;

    [Tooltip("Local-space offset for the eyes, used as the raycast origin (roughly head height).")]
    [SerializeField] private Vector3 eyeOffset = new Vector3(0f, 1.6f, 0f);

    [Tooltip("How high above the player's root (XR Origin, at the floor) to aim the line-of-sight ray, i.e. roughly the player's chest. Avoids the ray hitting the floor at the player's feet.")]
    [SerializeField] private float playerSightHeight = 1.2f;

    // (Obstacle layers are forced to "everything" at runtime via EffectiveSightMask; no field needed.)

    [Header("Animation (optional)")]
    [SerializeField] private Animator animator;
    [Tooltip("Animation state used while patrolling.")]
    [SerializeField] private string walkStateName = "Z_Walk_InPlace";
    [Tooltip("Animation state used while chasing the player.")]
    [SerializeField] private string runStateName = "Z_Run_InPlace";
    [Tooltip("Animation state used when the zombie catches the player.")]
    [SerializeField] private string attackStateName = "Z_Attack";

    [Header("Catch Player")]
    [SerializeField] private bool killPlayerOnContact = true;
    [SerializeField] private float catchDistance = 0.85f;
    [SerializeField] private float deathDelay = 0.35f;
    [SerializeField] private bool chaseWithoutWaypoints = true;

    [Header("Idle Audio")]
    [SerializeField] private AudioSource idleAudioSource;
    [SerializeField] private AudioClip[] idleClips;
    [SerializeField] private string[] idleClipResources = { "Audio/zombieidle1", "Audio/zombieidle2" };
    [SerializeField] private float idleSoundInterval = 5f;
    [SerializeField] private float idleSoundVolume = 0.975f;
    [SerializeField] private float idleSoundMinDistance = 4f;
    [SerializeField] private float idleSoundMaxDistance = 30f;

    [Header("Attack Audio")]
    [SerializeField] private AudioClip[] attackClips;
    [SerializeField] private string[] attackClipResources = { "Audio/zombieattack1", "Audio/zombieattack2" };
    [SerializeField] private float attackSoundVolume = 1.5f;

    [Header("Debug")]
    [SerializeField] private bool drawGizmos = true;

    [Tooltip("Logs every frame why the player is or isn't visible. Turn off once the chase works.")]
    [SerializeField] private bool debugVision = true;

    private NavMeshAgent agent;
    private Transform player;
    private State state = State.Patrol;

    private int currentWaypointIndex;
    private float waypointWaitTimer;
    private float timeSinceLastSeen;
    private float idleSoundTimer;
    private string currentAnimState;
    private bool hasCaughtPlayer;
    private bool hasAppliedFixedSpawn;
    private bool externallyHeld;
    private bool stationaryUntilChase;
    private Vector3 fallbackPatrolStart;
    private Vector3 fallbackPatrolEnd;
    private int fallbackPatrolIndex;

    private float EffectiveChaseSpeed => Mathf.Max(chaseSpeed, minimumChaseSpeed);

    private float EffectivePatrolSpeed => Mathf.Max(patrolSpeed, minimumPatrolSpeed);

    private float EffectiveSightRange => Mathf.Min(sightRange, maxSightRange);

    // FORCED hard 90-degree ceiling, regardless of stale serialized / copied values (160 can't come back).
    private float EffectiveFieldOfView => Mathf.Min(Mathf.Min(fieldOfView, maxFieldOfView), 90f);

    // FORCED: line of sight is always blocked by any solid (non-trigger) collider on any layer,
    // independent of serialized/copied values (so old scenes can't reintroduce see-through walls).
    // Triggers are ignored at the raycast call, and IsPlayer() lets the player through.
    private int EffectiveSightMask => ~0;

    public static void SetZombiesActive(bool active)
    {
        AreZombiesActive = active;
        ZombieAI[] zombies = FindObjectsOfType<ZombieAI>(true);
        for (int i = 0; i < zombies.Length; i++)
        {
            if (zombies[i] != null)
            {
                zombies[i].ApplyActiveState(active);
            }
        }
    }

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();

        if (animator == null)
        {
            animator = GetComponentInChildren<Animator>(true);
        }

        if (animator != null)
        {
            animator.applyRootMotion = false;
        }

        if (gameObject.name == "Zombie_3")
        {
            externallyHeld = true;
            PlayAnimationState("Z_Idle");
        }
        else if (gameObject.name == "Zombie_4")
        {
            stationaryUntilChase = true;
            externallyHeld = true;
            PlayAnimationState("Z_Idle");
        }

        SetupIdleAudio();
        LoadAttackAudio();
        EnsureCatchCollider();
    }

    private void OnEnable()
    {
        if (PlayerInventory.Instance != null)
        {
            PlayerInventory.Instance.KeyStateChanged += HandleKeyStateChanged;
        }
    }

    private void OnDisable()
    {
        if (PlayerInventory.Instance != null)
        {
            PlayerInventory.Instance.KeyStateChanged -= HandleKeyStateChanged;
        }
    }

    private void Start()
    {
        ResolvePlayer();

        // PlayerInventory may have been created after our OnEnable; subscribe now if we missed it.
        if (PlayerInventory.Instance != null)
        {
            PlayerInventory.Instance.KeyStateChanged -= HandleKeyStateChanged;
            PlayerInventory.Instance.KeyStateChanged += HandleKeyStateChanged;
        }

        EnsureAgentOnNavMesh();
        EnsureNamedZombiePatrolRoute();
        InitializeFallbackPatrol();
        GoToNearestWaypoint();
        ApplyActiveState(AreZombiesActive);
    }

    // When the key is picked up, this zombie switches to circling the locker room.
    private void HandleKeyStateChanged(bool hasKey)
    {
        if (hasKey && circlePatrolOnKey
            && (string.IsNullOrEmpty(fixedSpawnZombieName) || gameObject.name == fixedSpawnZombieName))
        {
            BuildCirclePatrol();
        }

        if (state == State.Patrol)
        {
            waypointWaitTimer = 0f;
            GoToNearestWaypoint();
        }
    }

    // Build a ring of waypoints around the locker room (or the cabinet) for the player to sneak out of.
    private void BuildCirclePatrol()
    {
        Vector3 center = circleCenterOverride;
        if (center == Vector3.zero)
        {
            SearchableCabinet cabinet = FindObjectOfType<SearchableCabinet>();
            center = cabinet != null ? cabinet.transform.position : transform.position;
        }

        patrolWaypointsWithKey.Clear();
        GameObject holder = new GameObject(name + "_CirclePatrol");
        int count = Mathf.Max(3, circlePointCount);
        for (int i = 0; i < count; i++)
        {
            float angle = (Mathf.PI * 2f / count) * i;
            Vector3 p = center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * circleRadius;
            if (NavMesh.SamplePosition(p, out NavMeshHit hit, 4f, NavMesh.AllAreas))
            {
                p = hit.position;
            }

            Transform wp = new GameObject("cp" + i).transform;
            wp.SetParent(holder.transform);
            wp.position = p;
            patrolWaypointsWithKey.Add(wp);
        }
    }

    private void Update()
    {
        if (hasCaughtPlayer)
        {
            return;
        }

        if (externallyHeld)
        {
            HoldStill();
            return;
        }

        if (!AreZombiesActive)
        {
            ApplyActiveState(false);
            return;
        }

        if (player == null)
        {
            ResolvePlayer();
        }

        if (ShouldCatchPlayer())
        {
            CatchPlayer();
            return;
        }

        bool canSeePlayer = CanSeePlayer();

        switch (state)
        {
            case State.Patrol:
                if (canSeePlayer)
                {
                    EnterChase();
                }
                else if (stationaryUntilChase)
                {
                    HoldStill();
                }
                else
                {
                    TickPatrol();
                }
                break;

            case State.Chase:
                if (canSeePlayer)
                {
                    timeSinceLastSeen = 0f;
                }
                else
                {
                    timeSinceLastSeen += Time.deltaTime;
                    if (timeSinceLastSeen >= loseSightDelay)
                    {
                        EnterPatrol();
                        break;
                    }
                }

                TickChase();
                break;
        }

        UpdateAnimation();
        TickIdleAudio();
    }

    // Chooses the alternate route once the player has the key, otherwise the default route.
    private List<Transform> ActiveRoute
    {
        get
        {
            bool playerHasKey = PlayerInventory.Instance != null && PlayerInventory.Instance.HasKey;
            if (playerHasKey && patrolWaypointsWithKey.Count > 0)
            {
                return patrolWaypointsWithKey;
            }

            return patrolWaypoints;
        }
    }

    private void TickPatrol()
    {
        // remainingDistance/pathPending below require the agent to be on the NavMesh.
        // If it isn't (spawned off-mesh, NavMesh not baked here, etc.), try to recover and bail this frame.
        if (agent == null || !agent.isOnNavMesh)
        {
            EnsureAgentOnNavMesh();
            return;
        }

        List<Transform> route = ActiveRoute;
        if (route.Count == 0)
        {
            TickFallbackPatrol();
            return;
        }

        if (currentWaypointIndex >= route.Count)
        {
            currentWaypointIndex = 0;
        }

        Transform target = route[currentWaypointIndex];
        if (target == null)
        {
            AdvanceWaypoint();
            return;
        }

        if (!agent.pathPending && agent.remainingDistance <= waypointArriveDistance)
        {
            waypointWaitTimer += Time.deltaTime;
            if (waypointWaitTimer >= waypointWaitTime)
            {
                AdvanceWaypoint();
            }
        }
    }

    private void TickChase()
    {
        if (player == null)
        {
            EnterPatrol();
            return;
        }

        if (agent.isOnNavMesh)
        {
            float speed = EffectiveChaseSpeed;
            agent.isStopped = false;
            agent.autoBraking = false;
            agent.speed = speed;
            agent.acceleration = Mathf.Max(agent.acceleration, speed * 4f);
            SetChaseDestination();
        }
    }

    private void SetChaseDestination()
    {
        if (agent == null || player == null || !agent.isOnNavMesh)
        {
            return;
        }

        Vector3 destination = player.position;
        if (NavMesh.SamplePosition(player.position, out NavMeshHit playerHit, 2.5f, NavMesh.AllAreas))
        {
            destination = playerHit.position;
        }
        else
        {
            Vector3 towardPlayer = player.position - transform.position;
            towardPlayer.y = 0f;
            if (towardPlayer.sqrMagnitude > 0.001f)
            {
                destination = transform.position + towardPlayer.normalized * 2f;
                if (NavMesh.SamplePosition(destination, out NavMeshHit fallbackHit, 2f, NavMesh.AllAreas))
                {
                    destination = fallbackHit.position;
                }
            }
        }

        NavMeshPath path = new NavMeshPath();
        if (agent.CalculatePath(destination, path) && path.status == NavMeshPathStatus.PathComplete)
        {
            agent.SetDestination(destination);
            return;
        }

        if (path.corners != null && path.corners.Length > 1)
        {
            agent.SetDestination(path.corners[path.corners.Length - 1]);
        }
    }

    private void EnterChase()
    {
        state = State.Chase;
        timeSinceLastSeen = 0f;
        float speed = EffectiveChaseSpeed;
        agent.speed = speed;
        agent.acceleration = Mathf.Max(agent.acceleration, speed * 4f);
        agent.isStopped = false;
        agent.autoBraking = false;
        currentAnimState = null;
        UpdateAnimation();
        PlayAttackSound();
        if (GameMusicManager.Instance != null)
        {
            GameMusicManager.Instance.PlayChase();
        }

        if (debugVision)
        {
            Debug.Log($"[ZombieAI] Enter chase. speed={agent.speed:F1}, runState={runStateName}", this);
        }
    }

    private void CatchPlayer()
    {
        if (!AreZombiesActive || !killPlayerOnContact || hasCaughtPlayer)
        {
            return;
        }

        // Death only counts once the zombie is actually chasing - bumping into a patrolling
        // zombie (or the reveal moment) must not kill the player.
        if (state != State.Chase)
        {
            return;
        }

        hasCaughtPlayer = true;

        if (GameFlowManager.Instance != null)
        {
            GameFlowManager.Instance.BeginDeathGrabLock();
        }

        if (agent != null && agent.isOnNavMesh)
        {
            agent.ResetPath();
            agent.isStopped = true;
        }

        if (!string.IsNullOrEmpty(attackStateName))
        {
            currentAnimState = null;
            PlayAnimationState(attackStateName);
        }

        PlayAttackSound();
        StartCoroutine(DeathAfterCatchRoutine());
    }

    private bool ShouldCatchPlayer()
    {
        if (!killPlayerOnContact || state != State.Chase || player == null || SearchableCabinet.IsPlayerHidden)
        {
            return false;
        }

        Vector3 toPlayer = player.position - transform.position;
        toPlayer.y = 0f;
        return toPlayer.sqrMagnitude <= catchDistance * catchDistance;
    }

    private bool CanSensePlayerFallback()
    {
        if (player == null || SearchableCabinet.IsPlayerHidden)
        {
            return false;
        }

        Vector3 eyePosition = transform.TransformPoint(eyeOffset);
        Vector3 targetPoint = player.position + Vector3.up * playerSightHeight; // 瞄准胸口
        Vector3 toPlayer = targetPoint - eyePosition;
        float distance = toPlayer.magnitude;
        if (distance > EffectiveSightRange)
        {
            return false;
        }

        // Field-of-view test (same as CanSeePlayer) so it can't sense the player from behind.
        Vector3 flatToPlayer = new Vector3(toPlayer.x, 0f, toPlayer.z);
        Vector3 flatForward = new Vector3(transform.forward.x, 0f, transform.forward.z);
        if (flatToPlayer.sqrMagnitude > 0.0001f && flatForward.sqrMagnitude > 0.0001f)
        {
            if (Vector3.Angle(flatForward, flatToPlayer) > EffectiveFieldOfView * 0.5f)
            {
                return false;
            }
        }

        if (Physics.Raycast(eyePosition, toPlayer.normalized, out RaycastHit hit, distance, EffectiveSightMask, QueryTriggerInteraction.Ignore))
        {
            return IsPlayer(hit.collider);
        }

        return true;
    }

    private System.Collections.IEnumerator DeathAfterCatchRoutine()
    {
        yield return new WaitForSeconds(Mathf.Max(0f, deathDelay));

        if (GameFlowManager.Instance != null)
        {
            GameFlowManager.Instance.DieGame();
        }
    }

    private void EnterPatrol()
    {
        state = State.Patrol;
        agent.speed = EffectivePatrolSpeed;
        agent.isStopped = false;
        agent.autoBraking = true;
        waypointWaitTimer = 0f;
        currentAnimState = null;
        UpdateAnimation();
        GoToNearestWaypoint();
    }

    private void AdvanceWaypoint()
    {
        List<Transform> route = ActiveRoute;
        if (route.Count == 0)
        {
            return;
        }

        waypointWaitTimer = 0f;
        currentWaypointIndex = (currentWaypointIndex + 1) % route.Count;
        SetDestinationToCurrentWaypoint();
    }

    private void GoToNearestWaypoint()
    {
        EnsureAgentOnNavMesh();
        agent.speed = EffectivePatrolSpeed;

        List<Transform> route = ActiveRoute;
        if (route.Count == 0)
        {
            SetFallbackPatrolDestination();
            return;
        }

        int nearestIndex = 0;
        float nearestSqr = float.MaxValue;
        for (int i = 0; i < route.Count; i++)
        {
            Transform waypoint = route[i];
            if (waypoint == null)
            {
                continue;
            }

            float sqr = (waypoint.position - transform.position).sqrMagnitude;
            if (sqr < nearestSqr)
            {
                nearestSqr = sqr;
                nearestIndex = i;
            }
        }

        currentWaypointIndex = nearestIndex;
        SetDestinationToCurrentWaypoint();
    }

    private void EnsureAgentOnNavMesh()
    {
        if (agent == null || agent.isOnNavMesh)
        {
            return;
        }

        if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 2f, NavMesh.AllAreas))
        {
            agent.Warp(hit.position);
        }
    }

    private void SetDestinationToCurrentWaypoint()
    {
        List<Transform> route = ActiveRoute;
        if (currentWaypointIndex >= route.Count)
        {
            return;
        }

        Transform target = route[currentWaypointIndex];
        if (target != null && agent.isOnNavMesh)
        {
            agent.SetDestination(target.position);
        }
    }

    private void InitializeFallbackPatrol()
    {
        fallbackPatrolStart = transform.position;
        fallbackPatrolEnd = fallbackPatrolStart + transform.forward * 38f;

        if (NavMesh.SamplePosition(fallbackPatrolEnd, out NavMeshHit hit, 2f, NavMesh.AllAreas))
        {
            fallbackPatrolEnd = hit.position;
        }
    }

    private void EnsureNamedZombiePatrolRoute()
    {
        if (gameObject.name != "Zombie_2" || HasValidPatrolWaypoint())
        {
            return;
        }

        patrolWaypoints.Clear();

        GameObject holder = new GameObject("Zombie_2_RuntimePatrol");
        holder.transform.SetParent(transform.parent, true);

        float routeX = spawnPosition.x;
        float routeY = transform.position.y;
        int pointCount = Mathf.Max(2, waypointZOverrides != null ? waypointZOverrides.Length : 0);
        for (int i = 0; i < pointCount; i++)
        {
            float z = waypointZOverrides != null && i < waypointZOverrides.Length
                ? waypointZOverrides[i]
                : (i == 0 ? 24f : -14f);
            Vector3 point = new Vector3(routeX, routeY, z);
            if (NavMesh.SamplePosition(point, out NavMeshHit hit, 10f, NavMesh.AllAreas))
            {
                point = hit.position;
            }

            Transform waypoint = new GameObject("Zombie_2_RuntimePoint_" + (i + 1)).transform;
            waypoint.SetParent(holder.transform, true);
            waypoint.position = point;
            patrolWaypoints.Add(waypoint);
        }

        Debug.Log("[ZombieAI] Zombie_2 patrol references were missing; rebuilt the z=24 to z=-14 route.", this);
    }

    private bool HasValidPatrolWaypoint()
    {
        int validCount = 0;
        for (int i = 0; i < patrolWaypoints.Count; i++)
        {
            if (patrolWaypoints[i] != null)
            {
                validCount++;
            }
        }

        return validCount >= 2;
    }

    private void TickFallbackPatrol()
    {
        if (chaseWithoutWaypoints && CanSensePlayerFallback())
        {
            EnterChase();
            return;
        }

        if (!agent.isOnNavMesh)
        {
            return;
        }

        agent.speed = EffectivePatrolSpeed;
        agent.isStopped = false;
        agent.autoBraking = true;

        if (!agent.hasPath || (!agent.pathPending && agent.remainingDistance <= waypointArriveDistance))
        {
            fallbackPatrolIndex = 1 - fallbackPatrolIndex;
            SetFallbackPatrolDestination();
        }
    }

    private void SetFallbackPatrolDestination()
    {
        if (agent == null || !agent.isOnNavMesh)
        {
            return;
        }

        Vector3 target = fallbackPatrolIndex == 0 ? fallbackPatrolStart : fallbackPatrolEnd;
        agent.SetDestination(target);
    }

    private void ApplyActiveState(bool active)
    {
        if (agent == null)
        {
            return;
        }

        if (!active || externallyHeld)
        {
            if (agent.isOnNavMesh)
            {
                agent.ResetPath();
                agent.isStopped = true;
            }

            return;
        }

        // First time the zombies go active (after the intro): move the chosen zombie's waypoints into place.
        if (useFixedSpawnOnActivate && !hasAppliedFixedSpawn
            && (string.IsNullOrEmpty(fixedSpawnZombieName) || gameObject.name == fixedSpawnZombieName))
        {
            hasAppliedFixedSpawn = true;
            SetupSpawnWaypoints();
        }

        if (agent.isOnNavMesh)
        {
            if (stationaryUntilChase && state == State.Patrol)
            {
                HoldStill();
                PlayAnimationState("Z_Idle");
            }
            else
            {
                agent.isStopped = false;
                if (state == State.Patrol)
                {
                    GoToNearestWaypoint();
                }
            }
        }
    }

    public void PrepareStagedIdle()
    {
        externallyHeld = true;
        state = State.Patrol;
        currentAnimState = "Z_Idle";
        if (agent == null)
        {
            agent = GetComponent<NavMeshAgent>();
        }

        HoldStill();
        PlayAnimationState("Z_Idle");
    }

    public void BeginForcedChase()
    {
        externallyHeld = false;
        ResolvePlayer();
        EnsureAgentOnNavMesh();
        EnterChase();
    }

    public void ActivateStationarySentry()
    {
        stationaryUntilChase = true;
        externallyHeld = false;
        state = State.Patrol;
        currentAnimState = "Z_Idle";
        ResolvePlayer();
        EnsureAgentOnNavMesh();
        HoldStill();
        PlayAnimationState("Z_Idle");
    }

    private void HoldStill()
    {
        if (agent != null && agent.isOnNavMesh)
        {
            agent.ResetPath();
            agent.isStopped = true;
        }
    }

    private void SetupSpawnWaypoints()
    {
        // Move this zombie's patrol waypoints to the configured Z values; normal checkpoint patrol continues.
        for (int i = 0; i < patrolWaypoints.Count && i < waypointZOverrides.Length; i++)
        {
            Transform wp = patrolWaypoints[i];
            if (wp == null)
            {
                continue;
            }

            Vector3 p = wp.position;
            wp.position = new Vector3(p.x, p.y, waypointZOverrides[i]);
        }

        // Teleport the zombie to its spawn point so it starts right at the patrol, no long walk-in.
        if (warpToSpawn && agent != null)
        {
            if (!agent.Warp(spawnPosition))
            {
                if (NavMesh.SamplePosition(spawnPosition, out NavMeshHit hit, 10f, NavMesh.AllAreas))
                {
                    agent.Warp(hit.position);
                }
            }
        }
    }

    private bool CanSeePlayer()
    {
        if (player == null)
        {
            if (debugVision) Debug.Log("[ZombieAI] 看不到玩家：player 为 null（没找到 Player 标签的物体）", this);
            return false;
        }

        // While the player is hidden inside a cabinet, the zombie cannot detect them.
        if (SearchableCabinet.IsPlayerHidden)
        {
            if (debugVision) Debug.Log("[ZombieAI] 看不到玩家：玩家正躲在柜子里", this);
            return false;
        }

        Vector3 eyePosition = transform.TransformPoint(eyeOffset);
        Vector3 targetPoint = player.position + Vector3.up * playerSightHeight; // 瞄准胸口，别打到脚下地板
        Vector3 toPlayer = targetPoint - eyePosition;

        float distance = toPlayer.magnitude;
        if (distance > EffectiveSightRange)
        {
            if (debugVision) Debug.Log($"[ZombieAI] 看不到玩家：距离 {distance:F1} 超过 sightRange {EffectiveSightRange}", this);
            return false;
        }

        // Field-of-view test on the horizontal plane.
        Vector3 flatToPlayer = new Vector3(toPlayer.x, 0f, toPlayer.z);
        Vector3 flatForward = new Vector3(transform.forward.x, 0f, transform.forward.z);
        if (flatToPlayer.sqrMagnitude > 0.0001f && flatForward.sqrMagnitude > 0.0001f)
        {
            float angle = Vector3.Angle(flatForward, flatToPlayer);
            if (angle > EffectiveFieldOfView * 0.5f)
            {
                if (debugVision) Debug.Log($"[ZombieAI] 看不到玩家：视角 {angle:F0}° 超过半视锥 {EffectiveFieldOfView * 0.5f}°（玩家在侧/后方或朝向反了）", this);
                return false;
            }
        }

        // Line-of-sight test: any solid collider between us blocks vision (walls on any layer).
        if (Physics.Raycast(eyePosition, toPlayer.normalized, out RaycastHit hit, distance, EffectiveSightMask, QueryTriggerInteraction.Ignore))
        {
            if (!IsPlayer(hit.collider))
            {
                if (debugVision)
                {
                    Debug.Log($"[ZombieAI] 看不到玩家：视线被 '{hit.collider.name}'（层 {LayerMask.LayerToName(hit.collider.gameObject.layer)}）挡住", this);
                    Debug.DrawLine(eyePosition, hit.point, Color.red, 0.5f);
                }
                return false;
            }
        }

        if (debugVision)
        {
            Debug.Log("[ZombieAI] 看到玩家了，开始追逐！", this);
            Debug.DrawLine(eyePosition, player.position, Color.green, 0.5f);
        }
        return true;
    }

    private void UpdateAnimation()
    {
        if (animator == null)
        {
            return;
        }

        string targetState = state == State.Chase
            ? runStateName
            : (stationaryUntilChase ? "Z_Idle" : walkStateName);
        if (string.IsNullOrEmpty(targetState) || targetState == currentAnimState)
        {
            return;
        }

        currentAnimState = targetState;
        PlayAnimationState(targetState);
    }

    private void PlayAnimationState(string stateName)
    {
        if (animator == null || string.IsNullOrEmpty(stateName))
        {
            return;
        }

        animator.Play(stateName, 0, 0f);
        animator.Update(0f);
    }

    private void ResolvePlayer()
    {
        GameObject playerObject = GameObject.FindGameObjectWithTag(playerTag);
        if (playerObject != null)
        {
            player = playerObject.transform;
        }
    }

    private void SetupIdleAudio()
    {
        if (idleAudioSource == null)
        {
            idleAudioSource = GetComponent<AudioSource>();
            if (idleAudioSource == null)
            {
                idleAudioSource = gameObject.AddComponent<AudioSource>();
            }
        }

        idleAudioSource.playOnAwake = false;
        idleAudioSource.spatialBlend = 1f;
        idleAudioSource.rolloffMode = AudioRolloffMode.Logarithmic;
        idleAudioSource.minDistance = idleSoundMinDistance;
        idleAudioSource.maxDistance = idleSoundMaxDistance;
        idleAudioSource.volume = idleSoundVolume;

        if ((idleClips == null || idleClips.Length == 0) && idleClipResources != null)
        {
            List<AudioClip> loadedClips = new List<AudioClip>();
            for (int i = 0; i < idleClipResources.Length; i++)
            {
                if (string.IsNullOrEmpty(idleClipResources[i]))
                {
                    continue;
                }

                AudioClip clip = Resources.Load<AudioClip>(idleClipResources[i]);
                if (clip != null)
                {
                    loadedClips.Add(clip);
                }
            }

            idleClips = loadedClips.ToArray();
        }

        idleSoundTimer = Random.Range(0f, Mathf.Max(0.1f, idleSoundInterval));
    }

    private void TickIdleAudio()
    {
        if (!AreZombiesActive)
        {
            return;
        }

        if (idleAudioSource == null || idleClips == null || idleClips.Length == 0 || idleSoundInterval <= 0f)
        {
            return;
        }

        idleSoundTimer -= Time.deltaTime;
        if (idleSoundTimer > 0f)
        {
            return;
        }

        idleSoundTimer = idleSoundInterval;
        AudioClip clip = idleClips[Random.Range(0, idleClips.Length)];
        if (clip != null)
        {
            idleAudioSource.PlayOneShot(clip, idleSoundVolume);
        }
    }

    private void LoadAttackAudio()
    {
        if ((attackClips == null || attackClips.Length == 0) && attackClipResources != null)
        {
            List<AudioClip> loadedClips = new List<AudioClip>();
            for (int i = 0; i < attackClipResources.Length; i++)
            {
                if (string.IsNullOrEmpty(attackClipResources[i]))
                {
                    continue;
                }

                AudioClip clip = Resources.Load<AudioClip>(attackClipResources[i]);
                if (clip != null)
                {
                    loadedClips.Add(clip);
                }
            }

            attackClips = loadedClips.ToArray();
        }
    }

    private void PlayAttackSound()
    {
        if (idleAudioSource == null || attackClips == null || attackClips.Length == 0)
        {
            return;
        }

        AudioClip clip = attackClips[Random.Range(0, attackClips.Length)];
        if (clip != null)
        {
            idleAudioSource.volume = 1f;
            idleAudioSource.PlayOneShot(clip, attackSoundVolume);
        }
    }

    private bool IsPlayer(Collider other)
    {
        if (other.CompareTag(playerTag) || other.CompareTag("Player"))
        {
            return true;
        }

        Transform current = other.transform.parent;
        while (current != null)
        {
            if (current.CompareTag(playerTag) || current.CompareTag("Player"))
            {
                return true;
            }

            current = current.parent;
        }

        return false;
    }

    private void EnsureCatchCollider()
    {
        CapsuleCollider capsule = GetComponent<CapsuleCollider>();
        if (capsule == null)
        {
            capsule = gameObject.AddComponent<CapsuleCollider>();
            capsule.center = new Vector3(0f, 0.9f, 0f);
        }

        capsule.isTrigger = true;
        capsule.center = new Vector3(0f, 0.95f, 0f);
        capsule.radius = Mathf.Max(capsule.radius, 0.45f);
        capsule.height = Mathf.Max(capsule.height, 1.8f);
    }

    private void OnTriggerEnter(Collider other)
    {
        if (IsPlayer(other))
        {
            CatchPlayer();
        }
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (collision.collider != null && IsPlayer(collision.collider))
        {
            CatchPlayer();
        }
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        if (!drawGizmos)
        {
            return;
        }

        // Sight range and view cone.
        Vector3 eyePosition = Application.isPlaying ? transform.TransformPoint(eyeOffset) : transform.position + eyeOffset;
        Gizmos.color = Color.yellow;
        Vector3 leftBound = Quaternion.Euler(0f, -EffectiveFieldOfView * 0.5f, 0f) * transform.forward;
        Vector3 rightBound = Quaternion.Euler(0f, EffectiveFieldOfView * 0.5f, 0f) * transform.forward;
        Gizmos.DrawLine(eyePosition, eyePosition + leftBound * EffectiveSightRange);
        Gizmos.DrawLine(eyePosition, eyePosition + rightBound * EffectiveSightRange);

        // Patrol path.
        Gizmos.color = Color.cyan;
        for (int i = 0; i < patrolWaypoints.Count; i++)
        {
            Transform waypoint = patrolWaypoints[i];
            if (waypoint == null)
            {
                continue;
            }

            Gizmos.DrawWireSphere(waypoint.position, 0.3f);

            Transform next = patrolWaypoints[(i + 1) % patrolWaypoints.Count];
            if (next != null)
            {
                Gizmos.DrawLine(waypoint.position, next.position);
            }
        }
    }
#endif
}
