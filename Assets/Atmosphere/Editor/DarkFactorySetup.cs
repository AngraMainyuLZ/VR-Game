using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using EscapeFactory.Atmosphere;

namespace EscapeFactory.AtmosphereEditor
{
    /// <summary>
    /// 一键把"昏暗工厂氛围 + 丧尸 + 闪烁应急灯"装进当前打开的场景。
    /// 直接操作内存里的场景，不修改磁盘场景文件，安装后可用 Ctrl+Z 撤销，确认满意再 Ctrl+S 保存。
    /// 菜单位置：Tools ▸ EscapeFactory ▸ 安装昏暗工厂氛围
    /// </summary>
    public static class DarkFactorySetup
    {
        private const string ProfilePath = "Assets/Atmosphere/FactoryDarkProfile.asset";
        private const string ZombiePrefabPath = "Assets/NewPunch/ShirtlessZombieFree/Prefabs/ShirtlessZombie_FREE_URP.prefab";
        private const string HangingLightPrefabPath = "Assets/SciFi Warehouse Kit/Prefabs/Props/Misc Props/Hanging Light.prefab";

        // 暖黄；亮一些、范围大（衰减平缓、更接近现实灯泡）
        private static readonly Color WarmBulbColor = new Color(1f, 0.80f, 0.46f);
        private const float WarmBulbIntensity = 2.8f;
        private const float WarmBulbRange = 16f;
        private const float WarmBulbDropDown = 1.2f; // 光源相对吊灯向下的偏移，落到灯泡处

        [MenuItem("Tools/EscapeFactory/安装昏暗工厂氛围", false, 0)]
        public static void Setup()
        {
            int undoGroup = Undo.GetCurrentGroup();
            Undo.IncrementCurrentGroup();

            SetupVolume();
            SetupFogAndAmbient();
            EnablePostProcessingOnCameras();
            SetupFlickerLight();
            SetupZombies();

            Undo.CollapseUndoOperations(undoGroup);
            var scene = EditorSceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log("[DarkFactorySetup] 安装完成。检查无误后按 Ctrl+S 保存场景。不满意可 Ctrl+Z 撤销。");
        }

        [MenuItem("Tools/EscapeFactory/撒一批暖黄昏暗吊灯", false, 3)]
        public static void PlaceWarmLights()
        {
            if (GameObject.Find("WarmLights_Setup") != null)
            {
                Debug.LogWarning("[DarkFactorySetup] 已存在 WarmLights_Setup，想重撒请先删掉它再点。");
                Selection.activeGameObject = GameObject.Find("WarmLights_Setup");
                return;
            }

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(HangingLightPrefabPath);
            var parent = new GameObject("WarmLights_Setup");
            Undo.RegisterCreatedObjectUndo(parent, "Create Warm Lights");

            // 2 排 x 3 列网格，吊在天花板高度，互不重叠；位置可整体拖动
            float[] xs = { -4f, 0f, 4f };
            float[] zs = { 0f, 6f };
            const float ceilingY = 4f;

            foreach (var z in zs)
            {
                foreach (var x in xs)
                {
                    var pos = new Vector3(x, ceilingY, z);
                    GameObject fixtureGo;
                    if (prefab != null)
                    {
                        fixtureGo = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                        Undo.RegisterCreatedObjectUndo(fixtureGo, "Create Light Fixture");
                    }
                    else
                    {
                        // 找不到吊灯模型也不至于失败，退化成一个空物体只放灯
                        fixtureGo = new GameObject("Bulb");
                        Undo.RegisterCreatedObjectUndo(fixtureGo, "Create Bulb");
                    }
                    fixtureGo.transform.SetParent(parent.transform);
                    fixtureGo.transform.position = pos;

                    // 灯泡光源：挂在吊灯下方一点
                    var bulb = new GameObject("WarmBulbLight");
                    Undo.RegisterCreatedObjectUndo(bulb, "Create Warm Bulb Light");
                    bulb.transform.SetParent(fixtureGo.transform);
                    bulb.transform.localPosition = new Vector3(0f, -WarmBulbDropDown, 0f); // 往下落到灯泡处

                    var light = bulb.AddComponent<Light>();
                    light.type = LightType.Point;
                    light.color = WarmBulbColor;
                    light.intensity = WarmBulbIntensity;
                    light.range = WarmBulbRange;
                    light.shadows = LightShadows.None; // VR 性能：不带阴影
                    light.bounceIntensity = 0f;
                }
            }

            Selection.activeGameObject = parent;
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log("[DarkFactorySetup] 已撒 6 盏暖黄昏暗吊灯（WarmLights_Setup）。整体可拖动，单盏可调 Intensity/Range。Scene 里按 F 聚焦。");
        }

        // 整体底亮度+冷暗夜色（夜晚感的关键）。值越小越黑、灯越"跳"。冷蓝比例 b>g>r。
        private static readonly Color NightAmbient = new Color(0.012f, 0.018f, 0.035f, 1f);
        private static readonly Color NightFog = new Color(0.015f, 0.022f, 0.04f, 1f);

        [MenuItem("Tools/EscapeFactory/设置夜晚环境光(整体压暗)", false, 4)]
        public static void SetNightAmbient()
        {
            // 只动环境光与雾色，不碰任何灯/物体；冷暗由这里提供，滤镜不再染色
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = NightAmbient;
            RenderSettings.fog = true;
            RenderSettings.fogColor = NightFog;
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log($"[DarkFactorySetup] 环境光={NightAmbient}，雾={NightFog}（冷暗夜色）。暗处更黑、暖灯更突出。想再暗/再亮找我改 NightAmbient。");
        }

        [MenuItem("Tools/EscapeFactory/开关昏暗滤镜", false, 2)]
        public static void ToggleVolume()
        {
            var vol = GameObject.Find("DarkFactory_Volume");
            if (vol == null)
            {
                Debug.LogWarning("[DarkFactorySetup] 没找到 DarkFactory_Volume。");
                return;
            }
            Undo.RecordObject(vol, "Toggle Dark Filter");
            bool now = !vol.activeSelf;
            vol.SetActive(now);
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log($"[DarkFactorySetup] 昏暗滤镜已{(now ? "开启" : "关闭")}。");
        }

        [MenuItem("Tools/EscapeFactory/把丧尸移到原点", false, 1)]
        public static void MoveZombiesToOrigin()
        {
            var parent = GameObject.Find("Zombies_Setup");
            if (parent == null)
            {
                Debug.LogWarning("[DarkFactorySetup] 没找到 Zombies_Setup，先运行『安装昏暗工厂氛围』。");
                return;
            }

            Undo.RegisterFullObjectHierarchyUndo(parent, "Move Zombies To Origin");
            parent.transform.position = Vector3.zero;
            parent.transform.rotation = Quaternion.identity;

            // 在原点附近一字排开，互不重叠，方便你看到并选中
            int n = parent.transform.childCount;
            for (int i = 0; i < n; i++)
            {
                var child = parent.transform.GetChild(i);
                child.localPosition = new Vector3((i - (n - 1) * 0.5f) * 1.5f, 0f, 0f);
                child.localRotation = Quaternion.identity;
            }

            Selection.activeGameObject = parent; // 自动选中，方便在 Scene 视图按 F 聚焦
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log($"[DarkFactorySetup] 已把 {n} 只丧尸移到原点(0,0,0)。Scene 视图里按 F 可聚焦。");
        }

        // —— 后处理 Volume（昏暗色调/暗角/泛光）——
        private static void SetupVolume()
        {
            if (GameObject.Find("DarkFactory_Volume") != null) return;

            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfilePath);
            if (profile == null)
            {
                Debug.LogError($"[DarkFactorySetup] 找不到 Profile：{ProfilePath}");
                return;
            }

            var go = new GameObject("DarkFactory_Volume");
            Undo.RegisterCreatedObjectUndo(go, "Create DarkFactory Volume");
            var vol = Undo.AddComponent<Volume>(go);
            vol.isGlobal = true;
            vol.priority = 1f;
            vol.sharedProfile = profile;
        }

        // —— 场景雾 + 低环境光（让整体压暗、有空气感）——
        private static void SetupFogAndAmbient()
        {
            // 注意：RenderSettings 为静态全局设置，不纳入 Undo；如需还原请在 Window ▸ Rendering ▸ Lighting 里手动改回。
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.20f, 0.17f, 0.13f, 1f); // 暖灰，偏黄
            RenderSettings.fogDensity = 0.012f;                            // 更薄，能看清

            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.30f, 0.26f, 0.18f, 1f); // 偏暖的环境光，整体提亮
        }

        // —— 给所有相机打开后处理（XR 头显相机也包含在内）——
        private static void EnablePostProcessingOnCameras()
        {
            foreach (var cam in Object.FindObjectsOfType<Camera>(true))
            {
                var data = cam.GetUniversalAdditionalCameraData();
                if (data != null)
                {
                    Undo.RecordObject(data, "Enable Post Processing");
                    data.renderPostProcessing = true;
                }
            }
        }

        // —— 一盏会明灭的应急灯（已存在则更新参数，方便重调）——
        private static void SetupFlickerLight()
        {
            var go = GameObject.Find("EmergencyFlickerLight");
            if (go == null)
            {
                go = new GameObject("EmergencyFlickerLight");
                Undo.RegisterCreatedObjectUndo(go, "Create Flicker Light");
                go.transform.position = new Vector3(0f, 3f, 0f);
            }

            var light = go.GetComponent<Light>();
            if (light == null) light = Undo.AddComponent<Light>(go);
            Undo.RecordObject(light, "Tune Flicker Light");
            light.type = LightType.Point;
            light.color = new Color(1f, 0.80f, 0.45f); // 更黄的暖光
            light.range = 18f;
            light.intensity = 5f;                      // 更亮
            light.shadows = LightShadows.None;          // VR 性能：不带阴影

            var flicker = go.GetComponent<FlickerLight>();
            if (flicker == null) flicker = Undo.AddComponent<FlickerLight>(go);
            Undo.RecordObject(flicker, "Tune Flicker Light");
            flicker.baseIntensity = 5f;                // 跟随上面的亮度
            flicker.flickerRange = 1.2f;
            flicker.blackoutChance = 0.04f;            // 少黑屏，保证看得见
        }

        // —— 放几只丧尸 ——
        private static void SetupZombies()
        {
            if (GameObject.Find("Zombies_Setup") != null) return;

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ZombiePrefabPath);
            if (prefab == null)
            {
                Debug.LogError($"[DarkFactorySetup] 找不到丧尸预制体：{ZombiePrefabPath}");
                return;
            }

            var parent = new GameObject("Zombies_Setup");
            Undo.RegisterCreatedObjectUndo(parent, "Create Zombies Parent");

            // 在原点附近摆 3 只，位置可自行拖动调整
            Vector3[] spots =
            {
                new Vector3(2f, 0f, 3f),
                new Vector3(-2f, 0f, 4f),
                new Vector3(0f, 0f, 6f),
            };
            for (int i = 0; i < spots.Length; i++)
            {
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                Undo.RegisterCreatedObjectUndo(inst, "Create Zombie");
                inst.transform.SetParent(parent.transform);
                inst.transform.position = spots[i];
                inst.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
                inst.name = $"Zombie_{i + 1}";
            }
        }
    }
}
