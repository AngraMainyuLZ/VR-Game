using System.Collections;
using TMPro;
using UnityEngine;

/// <summary>
/// Head-locked subtitle bar for VR. Auto-creates a world-space canvas parented to the main
/// camera so subtitles always sit in the lower part of the player's view.
///
/// Usage:
///   SubtitleManager.Instance.ShowTimed("line", seconds);
///   SubtitleManager.Instance.ShowSequence(lines, totalSeconds); // splits time across lines by length
///   SubtitleManager.Instance.Hide();
/// </summary>
public sealed class SubtitleManager : MonoBehaviour
{
    public static SubtitleManager Instance { get; private set; }

    [SerializeField] private Vector3 localOffset = new Vector3(0f, -0.42f, 1.6f);
    [SerializeField] private float canvasScale = 0.0011f;
    [SerializeField] private float fadeDuration = 0.2f;

    private Camera cam;
    private Canvas canvas;
    private CanvasGroup group;
    private TMP_Text label;
    private Coroutine routine;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void CreateDefaultInstance()
    {
        if (FindObjectOfType<SubtitleManager>() != null)
        {
            return;
        }

        new GameObject("SubtitleManager", typeof(SubtitleManager));
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        BuildUI();
        SetVisible(false, true);
    }

    private void LateUpdate()
    {
        // Keep the bar attached to the active camera (XR rig camera can appear/recreate late).
        if (cam == null || canvas == null)
        {
            ResolveCamera();
            return;
        }

        if (canvas.transform.parent != cam.transform)
        {
            AttachToCamera();
        }
    }

    public void ShowTimed(string text, float duration)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        StartRoutine(ShowTimedRoutine(text, Mathf.Max(0.1f, duration)));
    }

    public void ShowSequence(string[] lines, float totalDuration)
    {
        if (lines == null || lines.Length == 0)
        {
            return;
        }

        StartRoutine(ShowSequenceRoutine(lines, Mathf.Max(0.1f, totalDuration)));
    }

    /// <summary>Show each line for an explicit number of seconds (index-matched to <paramref name="lines"/>).</summary>
    public void ShowSequenceTimed(string[] lines, float[] secondsPerLine)
    {
        if (lines == null || lines.Length == 0)
        {
            return;
        }

        StartRoutine(ShowSequenceTimedRoutine(lines, secondsPerLine));
    }

    public void Hide()
    {
        StartRoutine(HideRoutine());
    }

    private IEnumerator ShowSequenceTimedRoutine(string[] lines, float[] seconds)
    {
        SetText(lines[0]); // set the first line BEFORE fading in, so no stale line flashes
        yield return FadeTo(1f);
        for (int i = 0; i < lines.Length; i++)
        {
            SetText(lines[i]);
            float t = (seconds != null && i < seconds.Length) ? seconds[i] : 2f;
            yield return new WaitForSeconds(Mathf.Max(0.3f, t));
        }
        yield return FadeTo(0f);
        routine = null;
    }

    private void StartRoutine(IEnumerator next)
    {
        if (routine != null)
        {
            StopCoroutine(routine);
        }

        routine = StartCoroutine(next);
    }

    private IEnumerator ShowTimedRoutine(string text, float duration)
    {
        SetText(text);
        yield return FadeTo(1f);
        yield return new WaitForSeconds(duration);
        yield return FadeTo(0f);
        routine = null;
    }

    private IEnumerator ShowSequenceRoutine(string[] lines, float totalDuration)
    {
        // Split the total time across lines by a weight that counts both characters AND punctuation
        // pauses, so lines with commas/periods/ellipses (spoken slower) get proportionally more time.
        float totalWeight = 0f;
        float[] weights = new float[lines.Length];
        for (int i = 0; i < lines.Length; i++)
        {
            weights[i] = LineWeight(lines[i]);
            totalWeight += weights[i];
        }
        totalWeight = Mathf.Max(0.0001f, totalWeight);

        SetText(lines[0]); // set the first line BEFORE fading in, so no stale line flashes
        yield return FadeTo(1f);
        for (int i = 0; i < lines.Length; i++)
        {
            SetText(lines[i]);
            float lineTime = totalDuration * weights[i] / totalWeight;
            yield return new WaitForSeconds(Mathf.Max(0.4f, lineTime));
        }
        yield return FadeTo(0f);
        routine = null;
    }

    // Approximate spoken length: visible characters plus extra "pause weight" for punctuation.
    private static float LineWeight(string line)
    {
        if (string.IsNullOrEmpty(line))
        {
            return 1f;
        }

        float weight = line.Length;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == ',')
            {
                weight += 4f;   // short pause
            }
            else if (c == '.' || c == '?' || c == '!' || c == ';' || c == ':')
            {
                weight += 8f;   // longer pause (also covers "..." = three dots = 24)
            }
        }

        return weight;
    }

    private IEnumerator HideRoutine()
    {
        yield return FadeTo(0f);
        routine = null;
    }

    private IEnumerator FadeTo(float target)
    {
        if (group == null)
        {
            yield break;
        }

        if (target > 0f)
        {
            group.gameObject.SetActive(true);
        }

        float start = group.alpha;
        float elapsed = 0f;
        float safe = Mathf.Max(0.01f, fadeDuration);
        while (elapsed < safe)
        {
            elapsed += Time.deltaTime;
            group.alpha = Mathf.Lerp(start, target, Mathf.Clamp01(elapsed / safe));
            yield return null;
        }

        group.alpha = target;
        if (target <= 0f)
        {
            group.gameObject.SetActive(false);
        }
    }

    private void SetText(string text)
    {
        if (label != null)
        {
            label.text = text;
        }
    }

    private void SetVisible(bool visible, bool instant)
    {
        if (group == null)
        {
            return;
        }

        group.alpha = visible ? 1f : 0f;
        group.gameObject.SetActive(visible);
    }

    private void BuildUI()
    {
        ResolveCamera();

        GameObject canvasObject = new GameObject("SubtitleCanvas");
        canvas = canvasObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvasObject.AddComponent<UnityEngine.UI.CanvasScaler>();
        group = canvasObject.AddComponent<CanvasGroup>();
        group.interactable = false;
        group.blocksRaycasts = false;

        RectTransform canvasRect = canvas.GetComponent<RectTransform>();
        canvasRect.sizeDelta = new Vector2(1600f, 600f); // coordinate space only; the plate auto-fits below

        // Backing plate that auto-fits the text, so a short line gets a small box (not a wide bar).
        GameObject plate = new GameObject("Plate");
        plate.transform.SetParent(canvasObject.transform, false);
        UnityEngine.UI.Image plateImage = plate.AddComponent<UnityEngine.UI.Image>();
        plateImage.color = new Color(0f, 0f, 0f, 0.5f);

        UnityEngine.UI.HorizontalLayoutGroup layout = plate.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
        layout.padding = new RectOffset(40, 40, 14, 14);
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;

        UnityEngine.UI.ContentSizeFitter fitter = plate.AddComponent<UnityEngine.UI.ContentSizeFitter>();
        fitter.horizontalFit = UnityEngine.UI.ContentSizeFitter.FitMode.PreferredSize;
        fitter.verticalFit = UnityEngine.UI.ContentSizeFitter.FitMode.PreferredSize;

        RectTransform plateRect = plate.GetComponent<RectTransform>();
        plateRect.anchorMin = new Vector2(0.5f, 0.5f);
        plateRect.anchorMax = new Vector2(0.5f, 0.5f);
        plateRect.pivot = new Vector2(0.5f, 0.5f);
        plateRect.anchoredPosition = Vector2.zero;

        GameObject textObject = new GameObject("SubtitleText");
        textObject.transform.SetParent(plate.transform, false);
        label = textObject.AddComponent<TextMeshProUGUI>();
        label.alignment = TextAlignmentOptions.Center;
        label.enableWordWrapping = false; // lines are short; the box hugs each line
        label.fontSize = 50f;
        label.color = Color.white;
        label.fontStyle = FontStyles.Normal;
        label.outlineWidth = 0.18f;
        label.outlineColor = new Color32(0, 0, 0, 255);
        label.text = string.Empty;

        AttachToCamera();
    }

    private void AttachToCamera()
    {
        if (canvas == null)
        {
            return;
        }

        if (cam == null)
        {
            ResolveCamera();
        }

        Transform parent = cam != null ? cam.transform : null;
        canvas.transform.SetParent(parent, false);
        canvas.transform.localPosition = localOffset;
        canvas.transform.localRotation = Quaternion.identity;
        canvas.transform.localScale = Vector3.one * canvasScale;

        if (cam != null)
        {
            canvas.worldCamera = cam;
        }
    }

    private void ResolveCamera()
    {
        cam = Camera.main;
        if (cam == null)
        {
            cam = FindObjectOfType<Camera>();
        }

        if (cam != null && canvas != null && canvas.transform.parent != cam.transform)
        {
            AttachToCamera();
        }
    }
}
