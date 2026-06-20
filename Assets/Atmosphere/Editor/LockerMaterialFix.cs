using UnityEditor;
using UnityEngine;

namespace EscapeFactory.AtmosphereEditor
{
    /// <summary>
    /// One-click fix for the "purple/magenta" lockers: converts every material under Locker_HQ from the
    /// Built-in Standard shader to URP/Lit, remapping albedo/normal/metallic so the textures show again.
    /// Menu: Tools ▸ EscapeFactory ▸ 把 Locker 材质转成 URP
    /// </summary>
    public static class LockerMaterialFix
    {
        private const string SearchRoot = "Assets/Locker_HQ";

        [MenuItem("Tools/EscapeFactory/把 Locker 材质转成 URP")]
        public static void Convert()
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null)
            {
                Debug.LogError("[LockerMaterialFix] 找不到 'Universal Render Pipeline/Lit' 着色器，URP 没正确安装？");
                return;
            }

            string[] guids = AssetDatabase.FindAssets("t:Material", new[] { SearchRoot });
            int converted = 0;

            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null)
                {
                    continue;
                }

                // Read the old (Built-in Standard) properties BEFORE swapping the shader.
                Texture albedo = mat.HasProperty("_MainTex") ? mat.GetTexture("_MainTex") : null;
                Vector2 tiling = mat.HasProperty("_MainTex") ? mat.GetTextureScale("_MainTex") : Vector2.one;
                Vector2 offset = mat.HasProperty("_MainTex") ? mat.GetTextureOffset("_MainTex") : Vector2.zero;
                Color color = mat.HasProperty("_Color") ? mat.GetColor("_Color") : Color.white;
                Texture normal = mat.HasProperty("_BumpMap") ? mat.GetTexture("_BumpMap") : null;
                Texture metallic = mat.HasProperty("_MetallicGlossMap") ? mat.GetTexture("_MetallicGlossMap") : null;
                Texture occlusion = mat.HasProperty("_OcclusionMap") ? mat.GetTexture("_OcclusionMap") : null;

                mat.shader = urpLit;

                if (albedo != null)
                {
                    mat.SetTexture("_BaseMap", albedo);
                    mat.SetTextureScale("_BaseMap", tiling);
                    mat.SetTextureOffset("_BaseMap", offset);
                }
                mat.SetColor("_BaseColor", color);

                if (normal != null)
                {
                    mat.SetTexture("_BumpMap", normal);
                    mat.EnableKeyword("_NORMALMAP");
                }
                if (metallic != null)
                {
                    mat.SetTexture("_MetallicGlossMap", metallic);
                    mat.EnableKeyword("_METALLICSPECGLOSSMAP");
                }
                if (occlusion != null)
                {
                    mat.SetTexture("_OcclusionMap", occlusion);
                    mat.EnableKeyword("_OCCLUSIONMAP");
                }

                EditorUtility.SetDirty(mat);
                converted++;
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[LockerMaterialFix] 已把 {converted} 个 Locker 材质转成 URP/Lit。紫色应该没了。");
        }
    }
}
