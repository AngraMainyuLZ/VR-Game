using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Adds a white outline material directly to the target renderers while highlighted.
/// Changing an individual renderer's material list also removes it from static batching,
/// preventing one bookshelf from drawing the whole static batch as an outline.
/// </summary>
public sealed class InteractionOutline : MonoBehaviour
{
    private const string OutlineShaderName = "EscapeFactory/Interaction Outline";

    [SerializeField] private Color outlineColor = Color.white;
    [SerializeField, Range(0.001f, 0.1f)] private float outlineWidth = 0.025f;

    private readonly List<RendererState> rendererStates = new List<RendererState>();
    private Material outlineMaterial;
    private Transform targetRoot;
    private Transform excludedRoot;
    private Renderer explicitRenderer;
    private bool highlighted;
    private bool built;

    private sealed class RendererState
    {
        public Renderer Renderer;
        public Material[] OriginalMaterials;
        public Material[] HighlightMaterials;
    }

    public void Configure(Transform target, Transform excluded = null)
    {
        if (built)
        {
            return;
        }

        targetRoot = target;
        excludedRoot = excluded;
    }

    public void ConfigureRenderer(Renderer renderer)
    {
        if (built)
        {
            return;
        }

        explicitRenderer = renderer;
    }

    public void SetHighlighted(bool value)
    {
        if (!built)
        {
            BuildTargets();
        }

        if (highlighted == value)
        {
            return;
        }

        highlighted = value;
        ApplyState();
    }

    private void OnDisable()
    {
        highlighted = false;
        ApplyState();
    }

    private void OnDestroy()
    {
        highlighted = false;
        ApplyState();

        if (outlineMaterial != null)
        {
            Destroy(outlineMaterial);
        }
    }

    private void BuildTargets()
    {
        built = true;

        Shader shader = Shader.Find(OutlineShaderName);
        if (shader == null)
        {
            Debug.LogWarning($"{nameof(InteractionOutline)}: shader '{OutlineShaderName}' was not found.", this);
            return;
        }

        outlineMaterial = new Material(shader)
        {
            name = "Interaction Outline (Runtime)"
        };
        outlineMaterial.SetColor("_OutlineColor", outlineColor);
        outlineMaterial.SetFloat("_OutlineWidth", outlineWidth);

        Renderer[] renderers;
        if (explicitRenderer != null)
        {
            renderers = new[] { explicitRenderer };
        }
        else
        {
            Transform root = targetRoot != null ? targetRoot : transform;
            renderers = root.GetComponentsInChildren<Renderer>(true);
        }

        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer renderer = renderers[i];
            if (renderer == null || IsExcluded(renderer.transform))
            {
                continue;
            }

            // Use instantiated materials so this renderer is detached from Unity's static batch.
            Material[] originals = renderer.materials;
            Material[] highlightedMaterials = new Material[originals.Length + 1];
            for (int materialIndex = 0; materialIndex < originals.Length; materialIndex++)
            {
                highlightedMaterials[materialIndex] = originals[materialIndex];
            }
            highlightedMaterials[highlightedMaterials.Length - 1] = outlineMaterial;

            rendererStates.Add(new RendererState
            {
                Renderer = renderer,
                OriginalMaterials = originals,
                HighlightMaterials = highlightedMaterials
            });
        }
    }

    private void ApplyState()
    {
        for (int i = 0; i < rendererStates.Count; i++)
        {
            RendererState state = rendererStates[i];
            if (state.Renderer != null)
            {
                state.Renderer.materials = highlighted
                    ? state.HighlightMaterials
                    : state.OriginalMaterials;
            }
        }
    }

    private bool IsExcluded(Transform candidate)
    {
        return excludedRoot != null
            && (candidate == excludedRoot || candidate.IsChildOf(excludedRoot));
    }
}
