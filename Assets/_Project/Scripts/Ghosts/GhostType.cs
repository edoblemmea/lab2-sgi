using UnityEngine;

namespace Espectros
{
    public enum GhostWeakness { Flashlight, Ball, Water, PaintThenFlashlight }

    // Tipo de fantasma: color, velocidad, vida, herramienta a la que es vulnerable y sonidos.
    [CreateAssetMenu(fileName = "GhostType", menuName = "Espectros/Ghost Type")]
    public class GhostType : ScriptableObject
    {
        public string displayName = "Blanco";
        public Color color = new Color(0.9f, 0.95f, 1f, 1f);
        [Tooltip("Velocidad base (m/s)")]
        public float speed = 0.6f;
        [Tooltip("Vida (con la linterna: segundos de luz a 1 de daño por segundo)")]
        public float health = 1.5f;
        public GhostWeakness weakness = GhostWeakness.Flashlight;
        [Tooltip("Altura del fantasma (m)")]
        public float size = 0.45f;
        [Tooltip("Aviso que se muestra la primera vez que aparece este tipo")]
        [TextArea] public string hint = "";
        [Tooltip("Prefab del fantasma (si está vacío se usa el del spawner)")]
        public GhostController prefab;

        [Header("Comportamiento")]
        [Tooltip("Multiplicador de la velocidad al acercarse a la jugadora")]
        public float approachSpeedMultiplier = 1f;
        [Tooltip("Zigzag al moverse: amplitud (m). 0 = en línea recta")]
        public float zigzagAmplitude = 0f;
        [Tooltip("Zigzag: veces por segundo")]
        public float zigzagFrequency = 4f;
        [Tooltip("Probabilidad de esquivar una pelota que viene hacia él (0-1)")]
        [Range(0f, 1f)] public float dodgeChance = 0f;
        [Tooltip("Multiplicador del tiempo que pasa escondido (menos = sale antes)")]
        public float hideTimeMultiplier = 1f;
        [Tooltip("Multiplicador del tiempo que pasa asomado")]
        public float peekTimeMultiplier = 1f;
        [Tooltip("Se ríe al asomarse, esquivar o huir")]
        public bool giggles = false;

        [Header("Jefe final")]
        public bool isBoss = false;
        [Tooltip("Tipos por los que va pasando (su debilidad y color cambian con cada uno)")]
        public GhostType[] bossPhases;
        [Tooltip("Segundos en cada tipo antes de cambiar al siguiente")]
        public float bossPhaseDuration = 10f;
        [Tooltip("Veces que hay que dañarlo: cada vez se divide; la última muere")]
        public int bossSegments = 3;
        [Tooltip("Fantasmas pequeños que suelta al dividirse")]
        public int bossSplitCount = 2;
        [Tooltip("Vida de cada segmento (con la linterna: segundos de luz a 1 de daño por segundo)")]
        public float bossSegmentHealth = 3f;
        [Tooltip("Puntos extra al eliminarlo")]
        public int bossBonus = 1000;

        [Header("Sonidos (opcionales)")]
        public AudioClip appearSound;
        public AudioClip scareSound;
        public AudioClip hurtSound;
        public AudioClip dieSound;
    }
}
