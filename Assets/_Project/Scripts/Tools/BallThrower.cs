using System;
using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Espectros
{
    // Lanza pelotas con el gesto de puño y abrir la mano (HandGestureRouter.Thrown con ThrowKind.Fist).
    // En el editor: tecla B lanza desde la cámara hacia donde mira.
    // Usa un pool de pelotas y lleva la cuenta de las que quedan.
    public class BallThrower : MonoBehaviour
    {
        public static BallThrower Instance { get; private set; }

        [SerializeField] Ball ballPrefab;
        [SerializeField] HandGestureRouter router;
        [SerializeField] PhysicsMaterial ballMaterial;

        public int Balls { get; private set; }
        public event Action Thrown;
        // Para la depuración: origen, dirección de la mano, dirección final y velocidad
        public event Action<Vector3, Vector3, Vector3, float> ThrowDebug;
        public event Action Changed;

        readonly Queue<Ball> pool = new Queue<Ball>();
        GameSettings settings;
        float rechargeTimer;

        void Awake()
        {
            Instance = this;
            // Matriz de colisiones: las pelotas no chocan entre sí ni con las estrellas,
            // y los fantasmas no chocan con la habitación (la atraviesan)
            Physics.IgnoreLayerCollision(Layers.Projectile, Layers.Projectile, true);
            Physics.IgnoreLayerCollision(Layers.Projectile, Layers.Pickup, true);
            Physics.IgnoreLayerCollision(Layers.Ghost, Layers.SceneMesh, true);
            Physics.IgnoreLayerCollision(Layers.Ghost, Layers.Furniture, true);
        }

        void Start()
        {
            settings = GameSettings.Instance;
            if (router == null) router = FindAnyObjectByType<HandGestureRouter>();
            if (router != null) router.Thrown += OnThrown;
            ResetBalls();
        }

        void OnDestroy()
        {
            if (router != null) router.Thrown -= OnThrown;
        }

        public void ResetBalls()
        {
            Balls = GameSettings.Instance.ballsAtStart; // puede llamarse antes de Start (desde GameManager)
            Changed?.Invoke();
        }

        // Al empezar una ronda: al menos las pelotas iniciales (si tenía más por las estrellas, se las queda)
        public void RefillToStart()
        {
            Balls = Mathf.Max(Balls, GameSettings.Instance.ballsAtStart);
            rechargeTimer = 0f;
            Changed?.Invoke();
        }

        public void AddBalls(int n)
        {
            Balls = Mathf.Min(GameSettings.Instance.maxBalls, Balls + n);
            Changed?.Invoke();
        }

        void OnThrown(HandSide hand, ThrowKind kind, Vector3 origin, Vector3 velocity)
        {
            if (kind != ThrowKind.Fist) return; // el pellizco es para la pintura (extra)
            float speed = Mathf.Clamp(velocity.magnitude * settings.ballThrowMultiplier, settings.ballMinSpeed, settings.ballMaxSpeed);
            // Ayuda de puntería: hacia la mirada y, si hay uno cerca, hacia un fantasma travieso
            System.Func<GhostController, bool> target = g => g.Type != null && g.Weakness == GhostWeakness.Ball && g.IsSeenByPlayer();
            Vector3 dir = settings.UsesCrosshair
                ? AimAssist.GazeDirection(origin, target)          // hacia la mira
                : AimAssist.ThrowDirection(origin, velocity, target);
            if (settings.throwMode == ThrowMode.Pickup)
            {
                // Lanza la pelota cogida de la mesa (no gasta pelotas del contador).
                // Se comprueba antes de quitársela de la mano: si no se puede lanzar ahora, la sigue teniendo
                if (!CanThrowNow()) { Debug.Log($"[Espectros] Pelota no lanzada: estado {GameManager.Instance?.State}"); return; }
                if (BallPickups.Instance == null || !BallPickups.Instance.TryConsume(hand, out Vector3 held, out PickupKind heldKind))
                {
                    Debug.Log($"[Espectros] Lanzamiento sin pelota en la mano ({hand})");
                    return;
                }
                if (heldKind == PickupKind.Bucket)
                {
                    // Cubo de pintura: lanza una gota enorme
                    if (PaintThrower.Instance != null) PaintThrower.Instance.ThrowBucket(held, velocity);
                    return;
                }
                ThrowDebug?.Invoke(held, velocity.normalized, dir, speed);
                Throw(held + dir * 0.03f, dir * speed, false, heldKind == PickupKind.BigBall);
                return;
            }
            ThrowDebug?.Invoke(origin, velocity.normalized, dir, speed);
            // Nace unos centímetros por delante de la mano para no chocar con ella
            Throw(origin + dir * 0.08f, dir * speed);
        }

        void Update()
        {
            // Recarga automática: una pelota cada ballRechargeTime segundos hasta tener las iniciales
            if (settings != null && Balls < settings.ballsAtStart && settings.ballRechargeTime > 0f)
            {
                rechargeTimer += Time.deltaTime;
                if (rechargeTimer >= settings.ballRechargeTime)
                {
                    rechargeTimer = 0f;
                    Balls++;
                    Changed?.Invoke();
                }
            }
            else rechargeTimer = 0f;

#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null && kb.bKey.wasPressedThisFrame && PlayerHead.Transform != null)
            {
                var head = PlayerHead.Transform;
                Vector3 dir = (head.forward + Vector3.up * 0.1f).normalized;
                if (settings.throwMode == ThrowMode.Pickup)
                {
                    // En el editor: primero hay que acercarse a una pelota encima de un mueble
                    if (BallPickups.Instance != null && BallPickups.Instance.TryConsumeEditor(out Vector3 held, out PickupKind heldKind))
                    {
                        if (heldKind == PickupKind.Bucket) { if (PaintThrower.Instance != null) PaintThrower.Instance.ThrowBucket(held, dir * 5f); }
                        else Throw(held, dir * 6f, false, heldKind == PickupKind.BigBall);
                    }
                    else if (ScoreManager.Instance != null) ScoreManager.Instance.Announce("Coge una pelota de una mesa");
                }
                else Throw(head.position + head.forward * 0.3f - head.up * 0.1f, dir * 6f);
            }
#endif
        }

        public bool Throw(Vector3 origin, Vector3 velocity, bool useInventory = true, bool big = false)
        {
            if (ballPrefab == null) { Debug.LogError("[Espectros] BallThrower: falta el prefab de la pelota"); return false; }
            if (useInventory && Balls <= 0) return false;
            if (!CanThrowNow()) return false;

            if (useInventory) Balls--;
            var ball = pool.Count > 0 ? pool.Dequeue() : CreateBall();
            ball.Launch(this, origin, velocity, settings.ballLifetime, big);
            if (AudioManager.Instance != null) AudioManager.Instance.PlayAt(SfxLibrary.Throw, origin, 0.6f);
            Debug.Log($"[Espectros] Pelota lanzada a {velocity.magnitude:0.0} m/s (quedan {Balls})");
            Thrown?.Invoke();
            Changed?.Invoke();
            return true;
        }

        // Se puede lanzar durante el tutorial y toda la partida (también en el aviso de «Ronda N» y entre rondas);
        // solo no antes de tener la escena ni con la partida terminada
        public static bool CanThrowNow()
        {
            var gm = GameManager.Instance;
            if (gm == null) return true;
            return gm.State != GameState.WaitingScene && gm.State != GameState.GameOver && gm.State != GameState.Victory;
        }

        Ball CreateBall()
        {
            var b = Instantiate(ballPrefab);
            if (ballMaterial != null)
            {
                ballMaterial.bounciness = settings.ballBounciness;
                b.GetComponent<SphereCollider>().sharedMaterial = ballMaterial;
            }
            return b;
        }

        public void Return(Ball b) => pool.Enqueue(b);
    }
}
