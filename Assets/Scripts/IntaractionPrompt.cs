using TMPro;
using UnityEngine;

public class InteractionPromptUI : MonoBehaviour
{
    public static InteractionPromptUI Instance { get; private set; }

    [SerializeField] private TMP_Text promptText;

    private void Awake()
    {
        Instance = this;
        Hide();
    }

    public void Show(string message)
    {
        if (promptText == null)
        {
            Debug.LogWarning("InteractionPromptUI is missing promptText.");
            return;
        }

        promptText.text = message;
        promptText.gameObject.SetActive(true);
    }

    public void Hide()
    {
        if (promptText != null)
        {
            promptText.gameObject.SetActive(false);
        }
    }
}