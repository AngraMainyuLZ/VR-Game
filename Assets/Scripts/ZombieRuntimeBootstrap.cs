using UnityEngine;
using UnityEngine.AI;
using System.Reflection;

public sealed class ZombieRuntimeBootstrap : MonoBehaviour
{
    [SerializeField] private string[] zombieNames = { "Zombie_1", "Zombie_2", "Zombie_3", "Zombie_4" };
    [SerializeField] private string animatorControllerResource = "Zombie";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void CreateDefaultInstance()
    {
        if (FindObjectOfType<ZombieRuntimeBootstrap>() != null)
        {
            return;
        }

        new GameObject("ZombieRuntimeBootstrap", typeof(ZombieRuntimeBootstrap));
    }

    private void Start()
    {
        RuntimeAnimatorController fallbackController = null;
        if (!string.IsNullOrEmpty(animatorControllerResource))
        {
            fallbackController = Resources.Load<RuntimeAnimatorController>(animatorControllerResource);
        }

        ZombieAI template = FindConfiguredTemplateZombie();
        for (int i = 0; i < zombieNames.Length; i++)
        {
            ConfigureNamedZombie(zombieNames[i], fallbackController, template);
        }

        ZombieAI[] existingZombies = FindObjectsOfType<ZombieAI>(true);
        for (int i = 0; i < existingZombies.Length; i++)
        {
            ConfigureZombie(existingZombies[i].gameObject, fallbackController);
        }
    }

    private static void ConfigureNamedZombie(string zombieName, RuntimeAnimatorController fallbackController, ZombieAI template)
    {
        if (string.IsNullOrEmpty(zombieName))
        {
            return;
        }

        GameObject zombie = GameObject.Find(zombieName);
        if (zombie == null)
        {
            return;
        }

        // Zombie_1 / Zombie_2 already have scene-authored ZombieAI settings and patrol routes.
        // Never overwrite those with the runtime template; doing so can erase Zombie_2's
        // 24 -> -14 route and make it fall back to the generic 10 m out-and-back patrol.
        bool alreadyHadZombieAI = zombie.GetComponent<ZombieAI>() != null;
        ZombieAI zombieAI = ConfigureZombie(zombie, fallbackController);
        bool isRouteAuthoredZombie = zombie.name == "Zombie_1" || zombie.name == "Zombie_2";
        if (!alreadyHadZombieAI && !isRouteAuthoredZombie
            && template != null && zombieAI != null && zombieAI != template)
        {
            CopyZombieAISettings(template, zombieAI);
        }
    }

    private static ZombieAI ConfigureZombie(GameObject zombie, RuntimeAnimatorController fallbackController)
    {
        if (zombie == null)
        {
            return null;
        }

        Animator animator = zombie.GetComponentInChildren<Animator>(true);
        if (animator != null)
        {
            animator.applyRootMotion = false;
            if (animator.runtimeAnimatorController == null && fallbackController != null)
            {
                animator.runtimeAnimatorController = fallbackController;
            }
        }

        NavMeshAgent agent = zombie.GetComponent<NavMeshAgent>();
        if (agent == null)
        {
            agent = zombie.AddComponent<NavMeshAgent>();
        }

        agent.radius = Mathf.Max(agent.radius, 0.35f);
        agent.height = Mathf.Max(agent.height, 1.8f);
        agent.speed = 1.2f; // 巡逻初速（ZombieAI 会按 EffectivePatrolSpeed 再确认）
        agent.angularSpeed = Mathf.Max(agent.angularSpeed, 360f);
        agent.acceleration = Mathf.Max(agent.acceleration, 20f);

        CapsuleCollider capsule = zombie.GetComponent<CapsuleCollider>();
        if (capsule == null)
        {
            capsule = zombie.AddComponent<CapsuleCollider>();
        }

        capsule.isTrigger = true;
        capsule.center = new Vector3(0f, 0.95f, 0f);
        capsule.radius = Mathf.Max(capsule.radius, 0.45f);
        capsule.height = Mathf.Max(capsule.height, 1.8f);

        AudioSource audioSource = zombie.GetComponent<AudioSource>();
        if (audioSource == null)
        {
            audioSource = zombie.AddComponent<AudioSource>();
        }

        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 1f;
        audioSource.rolloffMode = AudioRolloffMode.Logarithmic;
        audioSource.minDistance = Mathf.Max(audioSource.minDistance, 4f);
        audioSource.maxDistance = Mathf.Max(audioSource.maxDistance, 30f);

        ZombieAI zombieAI = zombie.GetComponent<ZombieAI>();
        if (zombieAI == null)
        {
            zombieAI = zombie.AddComponent<ZombieAI>();
        }

        return zombieAI;
    }

    private static ZombieAI FindConfiguredTemplateZombie()
    {
        ZombieAI[] zombies = FindObjectsOfType<ZombieAI>(true);
        for (int i = 0; i < zombies.Length; i++)
        {
            if (zombies[i] == null || zombies[i].gameObject.name == "Zombie_1" || zombies[i].gameObject.name == "Zombie_2")
            {
                continue;
            }

            return zombies[i];
        }

        return zombies.Length > 0 ? zombies[0] : null;
    }

    private static void CopyZombieAISettings(ZombieAI source, ZombieAI target)
    {
        FieldInfo[] fields = typeof(ZombieAI).GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        for (int i = 0; i < fields.Length; i++)
        {
            FieldInfo field = fields[i];
            if (!IsSerializedConfigField(field))
            {
                continue;
            }

            field.SetValue(target, field.GetValue(source));
        }
    }

    private static bool IsSerializedConfigField(FieldInfo field)
    {
        if (field == null || field.IsStatic)
        {
            return false;
        }

        if (field.Name == "animator" || field.Name == "idleAudioSource")
        {
            return false;
        }

        if (field.IsPublic)
        {
            return true;
        }

        return field.GetCustomAttribute<SerializeField>() != null;
    }
}
