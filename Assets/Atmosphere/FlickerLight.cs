using UnityEngine;

namespace EscapeFactory.Atmosphere
{
    /// <summary>
    /// 让一盏灯像工厂里快坏掉的应急灯一样不规则明灭。
    /// 用法：把本脚本挂到任意带 Light 组件的物体上（Point / Spot 均可），运行即生效。
    /// 不依赖任何其它脚本，独立使用，零冲突。
    /// </summary>
    [RequireComponent(typeof(Light))]
    public class FlickerLight : MonoBehaviour
    {
        [Tooltip("正常状态下的亮度（灯没坏时的强度）")]
        public float baseIntensity = 1.5f;

        [Tooltip("闪烁时亮度的随机浮动范围")]
        public float flickerRange = 0.6f;

        [Tooltip("两次亮度变化之间的最短间隔（秒）")]
        public float minInterval = 0.04f;

        [Tooltip("两次亮度变化之间的最长间隔（秒）")]
        public float maxInterval = 0.15f;

        [Tooltip("灯彻底熄灭一下的概率（0~1），制造突然黑掉的恐怖感")]
        [Range(0f, 1f)]
        public float blackoutChance = 0.08f;

        private Light _light;
        private float _timer;

        private void Awake()
        {
            _light = GetComponent<Light>();
            if (baseIntensity <= 0f)
            {
                baseIntensity = _light.intensity;
            }
        }

        private void Update()
        {
            _timer -= Time.deltaTime;
            if (_timer > 0f)
            {
                return;
            }

            _timer = Random.Range(minInterval, maxInterval);

            if (Random.value < blackoutChance)
            {
                _light.intensity = 0f;
            }
            else
            {
                _light.intensity = Mathf.Max(0f, baseIntensity + Random.Range(-flickerRange, flickerRange));
            }
        }
    }
}
