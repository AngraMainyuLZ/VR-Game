using System.Collections;
using UnityEngine;

public sealed class GameMusicManager : MonoBehaviour
{
    public static GameMusicManager Instance { get; private set; }

    [SerializeField] private string titleMusicResource = "Audio/title";
    [SerializeField] private string idleMusicResource = "Audio/idle";
    [SerializeField] private string deathMusicResource = "Audio/death";
    [SerializeField] private string chaseMusicResource = "Audio/chase";
    [SerializeField] private float musicVolume = 0.55f;
    [SerializeField] private float defaultFadeDuration = 2.5f;
    [SerializeField] private float chaseFadeDuration = 0.65f;
    [SerializeField] private float deathFadeDuration = 1.2f;

    private AudioSource sourceA;
    private AudioSource sourceB;
    private AudioSource activeSource;
    private Coroutine transitionRoutine;
    private MusicState currentState = MusicState.None;

    private enum MusicState
    {
        None,
        Title,
        Idle,
        Chase,
        Death
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void CreateDefaultInstance()
    {
        if (FindObjectOfType<GameMusicManager>() != null)
        {
            return;
        }

        new GameObject("GameMusicManager", typeof(GameMusicManager));
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        sourceA = CreateMusicSource("MusicA");
        sourceB = CreateMusicSource("MusicB");
        activeSource = sourceA;
    }

    private void Start()
    {
        PlayTitle(0f);
    }

    public void PlayTitle(float fadeDuration = -1f)
    {
        CrossFadeTo(MusicState.Title, titleMusicResource, ResolveFade(fadeDuration));
    }

    public void PlayIdle(float fadeDuration = -1f)
    {
        CrossFadeTo(MusicState.Idle, idleMusicResource, ResolveFade(fadeDuration));
    }

    public void PlayChase()
    {
        if (currentState == MusicState.Death)
        {
            return;
        }

        CrossFadeTo(MusicState.Chase, chaseMusicResource, chaseFadeDuration);
    }

    public void PlayDeath()
    {
        CrossFadeTo(MusicState.Death, deathMusicResource, deathFadeDuration);
    }

    /// <summary>Fade whatever is currently playing down to silence over <paramref name="duration"/> seconds.</summary>
    public void FadeOutCurrent(float duration)
    {
        if (transitionRoutine != null)
        {
            StopCoroutine(transitionRoutine);
        }

        currentState = MusicState.None;
        transitionRoutine = StartCoroutine(FadeOutRoutine(Mathf.Max(0f, duration)));
    }

    private IEnumerator FadeOutRoutine(float duration)
    {
        AudioSource source = activeSource;
        if (source == null)
        {
            transitionRoutine = null;
            yield break;
        }

        float startVolume = source.volume;
        float elapsed = 0f;
        float safeDuration = Mathf.Max(0.01f, duration);

        while (elapsed < safeDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / safeDuration));
            source.volume = Mathf.Lerp(startVolume, 0f, t);
            yield return null;
        }

        source.volume = 0f;
        source.Stop();
        source.clip = null;
        transitionRoutine = null;
    }

    private float ResolveFade(float fadeDuration)
    {
        return fadeDuration >= 0f ? fadeDuration : defaultFadeDuration;
    }

    private void CrossFadeTo(MusicState nextState, string resourcePath, float fadeDuration)
    {
        if (currentState == nextState)
        {
            return;
        }

        AudioClip clip = Resources.Load<AudioClip>(resourcePath);
        if (clip == null)
        {
            return;
        }

        currentState = nextState;

        if (transitionRoutine != null)
        {
            StopCoroutine(transitionRoutine);
        }

        AudioSource nextSource = activeSource == sourceA ? sourceB : sourceA;
        transitionRoutine = StartCoroutine(CrossFadeRoutine(nextSource, clip, Mathf.Max(0f, fadeDuration)));
    }

    private IEnumerator CrossFadeRoutine(AudioSource nextSource, AudioClip nextClip, float fadeDuration)
    {
        AudioSource previousSource = activeSource;

        nextSource.clip = nextClip;
        nextSource.volume = 0f;
        nextSource.loop = true;
        nextSource.Play();

        float previousStartVolume = previousSource != null && previousSource.isPlaying ? previousSource.volume : 0f;
        float elapsed = 0f;
        float safeDuration = Mathf.Max(0.01f, fadeDuration);

        while (elapsed < safeDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / safeDuration));
            nextSource.volume = Mathf.Lerp(0f, musicVolume, t);

            if (previousSource != null)
            {
                previousSource.volume = Mathf.Lerp(previousStartVolume, 0f, t);
            }

            yield return null;
        }

        nextSource.volume = musicVolume;
        if (previousSource != null && previousSource != nextSource)
        {
            previousSource.Stop();
            previousSource.clip = null;
            previousSource.volume = 0f;
        }

        activeSource = nextSource;
        transitionRoutine = null;
    }

    private AudioSource CreateMusicSource(string sourceName)
    {
        GameObject sourceObject = new GameObject(sourceName);
        sourceObject.transform.SetParent(transform, false);

        AudioSource source = sourceObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = true;
        source.spatialBlend = 0f;
        source.volume = 0f;
        return source;
    }
}
