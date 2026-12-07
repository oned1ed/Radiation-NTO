using UnityEngine;

namespace RadSandbox
{
    [CreateAssetMenu(fileName = "SimConfig", menuName = "RadSandbox/Sim Config")]
    public class SimConfig : ScriptableObject
    {
        [Header("Материалы дозных объектов")]
        public Material dosimeterMaterial;
        public Material criticalSourceMaterial;

        [Header("Освещение")]
        public Color backgroundColor = new Color(0.02f, 0.03f, 0.05f);
        public Color ambientColor = new Color(0.04f, 0.05f, 0.07f);
        public float sunIntensity = 0.15f;
        public Color sunColor = new Color(0.55f, 0.65f, 0.9f);

        [Header("Частицы")]
        public Material particleMaterial;
        [ColorUsage(true, true)]
        public Color particleColor = new Color(1f, 0.95f, 0.5f);
        [ColorUsage(true, true)]
        public Color particleEmission = new Color(1f, 0.68f, 0.12f) * 8f;
        public float particleSize = 0.2f;
    }
}