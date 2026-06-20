using System;
using UnityEngine;

public sealed class PlayerInventory : MonoBehaviour
{
    public static PlayerInventory Instance { get; private set; }

    public event Action<bool> KeyStateChanged;

    [SerializeField] private bool startWithKey;

    public bool HasKey { get; private set; }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        HasKey = startWithKey;
        KeyStateChanged?.Invoke(HasKey);
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    public void CollectKey()
    {
        HasKey = true;
        KeyStateChanged?.Invoke(true);
    }

    public void ConsumeKey()
    {
        HasKey = false;
        KeyStateChanged?.Invoke(false);
    }
}
