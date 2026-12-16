using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Espectros
{
    // Pintura: se lanza empujando las dos manos hacia delante a la vez (HandGestureRouter.Thrown con ThrowKind.Pinch).
    // La gota vuela con gravedad; al chocar con la habitación deja una mancha que se adapta a la mesh
    // (SurfaceLiquid) y revela a los fantasmas invisibles cercanos. En el editor: tecla V.
    public class PaintThrower : MonoBehaviour
    {
        public static PaintThrower Instance { get; private set; }

        [SerializeField] PaintBlob blobPrefab;
        [SerializeField] HandGestureRouter router;
        [SerializeField] Color[] palette =
        {
            new Color(1f, 0.2f, 0.7f, 0.9f),   // magenta
            new Color(0.2f, 0.9f, 1f, 0.9f),   // cian
            new Color(1f, 0.9f, 0.1f, 0.9f),   // amarillo
            new Color(0.4f, 1f, 0.3f, 0.9f),   // verde
        };

        public event System.Action Thrown;

        // La pintura solo se puede usar a partir de que aparece el primer fantasma invisible (o el jefe)
        public static bool Unlocked { get; private set; }
        public static void ResetUnlock() => Unlocked = false;
        public Color NextColor => palette.Length > 0 ? palette[colorIndex % palette.Length] : Color.magenta;

        readonly Queue<PaintBlob> pool = new Queue<PaintBlob>();
        GameSettings settings;
        float lastThrow = -10f;
        int colorIndex;

        void Awake() => Instance = this;

        void Start()
        {
            settings = GameSettings.Instance;
            if (router == null) router = FindAnyObjectByType<HandGestureRouter>();
            if (router != null) router.Thrown += OnThrown;
            if (GhostSpawner.Instance != null) GhostSpawner.Instance.GhostSpawned += OnGhostSpawned;
        }

        void OnDestroy()
        {
            if (router != null) router.Thrown -= OnThrown;
            if (GhostSpawner.Instance != null) GhostSpawner.Instance.GhostSpawned -= OnGhostSpawned;
        }

        void OnGhostSpawned(GhostController g)
        {
            if (Unlocked || g == null || g.Type == null) return;
            if (g.Type.weakness != GhostWeakness.PaintThenFlashlight && !g.Type.isBoss) return;
            Unlocked = true;
            Debug.Log("[Espectros] Pintura desbloqueada");
            if (ScoreManager.Instance != null) ScoreManager.Instance.Announce("¡Pintura! Empuja las dos manos hacia delante");
        }

        void OnThrown(HandSide hand, ThrowKind kind, Vector3 origin, Vector3 velocity)
        {
            if (kind != ThrowKind.Pinch || !Unlocked) return;
            float speed = Mathf.Clamp(velocity.magnitude * settings.paintThrowMultiplier, settings.paintMinSpeed, settings.paintMaxSpeed);
            // Ayuda de puntería: hacia la mirada y, si hay uno cerca, hacia un fantasma invisible (aunque no se vea)
            System.Func<GhostController, bool> target = g => g.Type != null && g.Weakness == GhostWeakness.PaintThenFlashlight;
            Vector3 dir = settings.UsesCrosshair
                ? AimAssist.GazeDirection(origin, target)
                : AimAssist.ThrowDirection(origin, velocity, target);
            Throw(origin, Ballistic(origin, dir, speed));
        }

        void Update()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null && kb.vKey.wasPressedThisFrame && PlayerHead.Transform != null)
            {
                var head = PlayerHead.Transform;
                Vector3 dir = (head.forward + Vector3.up * 0.15f).normalized;
                Throw(head.position + head.forward * 0.3f - head.up * 0.1f, dir * 5f);
            }
#endif
        }

        public bool Throw(Vector3 origin, Vector3 velocity)
        {
            if (blobPrefab == null) { Debug.LogError("[Espectros] PaintThrower: falta el prefab de la pintura"); return false; }
            if (Time.time - lastThrow < settings.paintCooldown) return false;
            if (!BallThrower.CanThrowNow()) return false;
            lastThrow = Time.time;

            Color c = palette.Length > 0 ? palette[colorIndex++ % palette.Length] : Color.magenta;
            var blob = pool.Count > 0 ? pool.Dequeue() : Instantiate(blobPrefab);
            blob.Launch(this, origin, velocity, c);
            if (AudioManager.Instance != null) AudioManager.Instance.PlayAt(SfxLibrary.Throw, origin, 0.5f, 1.4f);
            Thrown?.Invoke();
            return true;
        }

        // Cubo de pintura (fase invisible del jefe): una gota enorme que revela al jefe. No tiene recarga
        // porque el cubo se gasta al lanzarlo (y sale otro en un mueble).
        public bool ThrowBucket(Vector3 origin, Vector3 handVelocity)
        {
            if (blobPrefab == null) { Debug.LogError("[Espectros] PaintThrower: falta el prefab de la pintura"); return false; }
            if (!BallThrower.CanThrowNow()) return false;
            float speed = Mathf.Clamp(handVelocity.magnitude * settings.paintThrowMultiplier, settings.paintMinSpeed, settings.paintMaxSpeed);
            System.Func<GhostController, bool> target = g => g.Type != null && g.Weakness == GhostWeakness.PaintThenFlashlight;
            Vector3 dir = settings.UsesCrosshair
                ? AimAssist.GazeDirection(origin, target)
                : AimAssist.ThrowDirection(origin, handVelocity, target);
            var blob = pool.Count > 0 ? pool.Dequeue() : Instantiate(blobPrefab);
            blob.Launch(this, origin + dir * 0.1f, Ballistic(origin, dir, speed), settings.bucketColor, true);
            if (AudioManager.Instance != null) AudioManager.Instance.PlayAt(SfxLibrary.Throw, origin, 0.8f, 0.8f);
            Debug.Log($"[Espectros] Cubo de pintura lanzado a {speed:0.0} m/s");
            Thrown?.Invoke();
            return true;
        }

        // Velocidad de salida para que la gota llegue a lo que hay en la dirección de la mira: se le suma
        // la velocidad hacia arriba que va a perder por la gravedad durante el vuelo
        Vector3 Ballistic(Vector3 origin, Vector3 dir, float speed)
        {
            Vector3 v = dir * speed;
            if (!settings.paintCompensateDrop || speed <= 0.01f) return v;
            float dist = 4f;
            if (Physics.Raycast(origin, dir, out var hit, 8f, Layers.OccluderMask | Layers.GhostMask, QueryTriggerInteraction.Collide))
                dist = Mathf.Max(0.3f, hit.distance);
            float t = dist / speed;
            float g = -Physics.gravity.y * settings.paintGravityScale;
            return v + Vector3.up * (0.5f * g * t);
        }

        public void Return(PaintBlob b) => pool.Enqueue(b);
    }
}
