using UnityEngine;

namespace Espectros
{
    // Pelota que rebota en la habitación real (mesh de la escena y cajas de los muebles).
    // Cuenta los rebotes: si da a un fantasma después de rebotar, es una carambola (bonus).
    // Rigidbody con colisión Continuous Dynamic y Physic Material con rebote 0,8.
    [RequireComponent(typeof(Rigidbody), typeof(SphereCollider))]
    public class Ball : MonoBehaviour
    {
        public static readonly System.Collections.Generic.List<Ball> ActiveBalls = new System.Collections.Generic.List<Ball>();
        public Vector3 Velocity => rb != null ? rb.linearVelocity : Vector3.zero;
        public int Bounces { get; private set; }
        public bool Active { get; private set; }
        // Pelota grande: la única que elimina al jefe en su fase de travieso
        public bool IsBig { get; private set; }

        Rigidbody rb;
        BallThrower owner;
        float despawnAt, slowSince;
        int sceneMeshLayer, furnitureLayer;
        float lastBounceSound;
        Vector3 lastPos;
        float radius, baseRadius;
        Vector3 baseScale;
        Renderer rend;
        MaterialPropertyBlock mpb;

        void Awake()
        {
            rb = GetComponent<Rigidbody>();
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            sceneMeshLayer = Layers.SceneMesh;
            furnitureLayer = Layers.Furniture;
            var sc = GetComponent<SphereCollider>();
            radius = sc.radius * Mathf.Max(transform.lossyScale.x, 0.0001f);
            baseRadius = radius;
            baseScale = transform.localScale;
            rend = GetComponentInChildren<Renderer>();
            // Solo choca con la habitación (mesh y muebles) y los fantasmas: así no rebota en los colliders
            // de las manos de la plantilla al salir de la palma
            int keep = Layers.SceneMeshMask | (1 << Layers.Furniture) | Layers.GhostMask;
            rb.excludeLayers = ~keep;
            sc.excludeLayers = ~keep;
        }

        public void Launch(BallThrower thrower, Vector3 position, Vector3 velocity, float lifetime, bool big = false)
        {
            owner = thrower;
            IsBig = big;
            var s = GameSettings.Instance;
            float k = big ? s.bigBallSize * 0.5f / Mathf.Max(0.0001f, baseRadius) : 1f;
            transform.localScale = baseScale * k;
            radius = baseRadius * k;
            if (rend != null)
            {
                if (mpb == null) mpb = new MaterialPropertyBlock();
                mpb.Clear();
                if (big) { mpb.SetColor("_BaseColor", s.bigBallColor); mpb.SetColor("_Color", s.bigBallColor); }
                rend.SetPropertyBlock(mpb);
            }
            Bounces = 0;
            Active = true;
            transform.position = position;
            lastPos = position;
            gameObject.SetActive(true);
            if (!ActiveBalls.Contains(this)) ActiveBalls.Add(this);
            rb.linearVelocity = velocity;
            rb.angularVelocity = Vector3.zero;
            despawnAt = Time.time + lifetime;
            slowSince = -1f;
            launchTime = Time.time;
            firstHit = true;
            LastPath.Clear();
            LastPath.Add(position);
            LastHits.Clear();
        }

        // Recorrido y choques de la última pelota (para la vista de depuración)
        public static readonly System.Collections.Generic.List<Vector3> LastPath = new System.Collections.Generic.List<Vector3>();
        public static readonly System.Collections.Generic.List<Vector3> LastHits = new System.Collections.Generic.List<Vector3>();
        float launchTime;
        bool firstHit;

        void Update()
        {
            if (!Active) return;
            if (Time.time >= despawnAt) { LeaveAsPickup(); return; }
            // Si se queda casi parada (en el suelo o en un mueble), se queda ahí para volver a cogerla
            if (rb.linearVelocity.sqrMagnitude < 0.04f)
            {
                if (slowSince < 0f) slowSince = Time.time;
                else if (Time.time - slowSince > 0.6f) LeaveAsPickup();
            }
            else slowSince = -1f;
        }

        void OnCollisionEnter(Collision c)
        {
            int layer = c.gameObject.layer;
            if (LastHits.Count < 20) LastHits.Add(c.GetContact(0).point);
            if (firstHit)
            {
                firstHit = false;
                Debug.Log($"[Espectros] Pelota: primer choque con '{c.collider.name}' (capa {LayerMask.LayerToName(layer)}) " +
                          $"a {Time.time - launchTime:0.00} s de lanzarla");
            }
            if (layer != sceneMeshLayer && layer != furnitureLayer) return;
            Bounces++;
            if (Time.time - lastBounceSound > 0.05f && AudioManager.Instance != null)
            {
                lastBounceSound = Time.time;
                float v = Mathf.Clamp01(c.relativeVelocity.magnitude / 6f);
                AudioManager.Instance.PlayAt(SfxLibrary.Bounce, c.GetContact(0).point, 0.3f + 0.7f * v, 0.9f + 0.2f * Random.value);
            }
        }

        // A velocidad alta la pelota avanza más que el tamaño del fantasma en un paso de física y el trigger
        // puede no detectarse: se comprueba todo el recorrido del paso con un SphereCast
        void FixedUpdate()
        {
            if (!Active) return;
            Vector3 pos = rb.position;
            if (LastPath.Count < 200) LastPath.Add(pos);
            if (GameSettings.Instance.ballKeepInRoom && KeepInRoom(ref pos)) { lastPos = pos; return; }
            Vector3 d = pos - lastPos;
            float dist = d.magnitude;
            if (dist > 0.0001f && Physics.SphereCast(lastPos, radius * 1.5f, d / dist, out var hit, dist,
                    Layers.GhostMask, QueryTriggerInteraction.Collide))
            {
                var ghost = hit.collider.GetComponentInParent<GhostController>();
                if (ghost != null) HitGhost(ghost);
            }
            lastPos = pos;
        }

        // ---------- Que no se salga de la habitación ----------
        // La mesh del escaneo tiene huecos (ventanas, zonas sin escanear) y a veces la física deja pasar la pelota.
        // 1) Si en este paso ha cruzado la mesh o un mueble sin rebotar, se devuelve al punto de choque y rebota.
        // 2) Si aun así está fuera de la caja que envuelve la habitación, rebota en el borde de esa caja.
        bool KeepInRoom(ref Vector3 pos)
        {
            Vector3 v = rb.linearVelocity;
            Vector3 d = pos - lastPos;
            float dist = d.magnitude;
            float bounce = GameSettings.Instance.ballBounciness;
            if (dist > 0.0001f && Physics.Raycast(lastPos, d / dist, out var hit, dist + radius,
                    Layers.SceneMeshMask | (1 << Layers.Furniture), QueryTriggerInteraction.Ignore)
                && Vector3.Dot(v, hit.normal) < 0f && hit.distance < dist)
            {
                pos = hit.point + hit.normal * (radius + 0.005f);
                rb.position = pos;
                transform.position = pos;
                rb.linearVelocity = Vector3.Reflect(v, hit.normal) * bounce;
                Bounces++;
                return true;
            }

            if (!RoomBounds(out Bounds room)) return false;
            if (room.Contains(pos)) return false;
            Vector3 c = room.ClosestPoint(pos);
            Vector3 n = (c - pos).normalized;
            pos = c + n * radius;
            rb.position = pos;
            transform.position = pos;
            rb.linearVelocity = Vector3.Reflect(v, n) * bounce;
            Bounces++;
            return true;
        }

        // Caja que envuelve toda la mesh de la habitación (se recalcula cada pocos segundos por si llega más mesh)
        static Bounds roomBounds;
        static bool hasRoom;
        static float nextRoomUpdate;

        public static bool RoomBounds(out Bounds b)
        {
            if (Time.time >= nextRoomUpdate)
            {
                nextRoomUpdate = Time.time + 3f;
                hasRoom = false;
                foreach (var mc in Object.FindObjectsByType<MeshCollider>())
                {
                    if (mc.gameObject.layer != Layers.SceneMesh || !mc.enabled) continue;
                    if (!hasRoom) { roomBounds = mc.bounds; hasRoom = true; }
                    else roomBounds.Encapsulate(mc.bounds);
                }
                // En horizontal, un poco más pequeña que la mesh (rebota antes de llegar a los huecos de las paredes);
                // en vertical, un poco más grande, para que la pelota apoyada en el suelo no cuente como fuera
                if (hasRoom) roomBounds.Expand(new Vector3(-0.05f, 0.1f, -0.05f));
            }
            b = roomBounds;
            return hasRoom && b.size.x > 0.5f && b.size.z > 0.5f;
        }

        // Los fantasmas tienen un collider trigger en la capa Ghost
        void OnTriggerEnter(Collider other)
        {
            if (!Active) return;
            var ghost = other.GetComponentInParent<GhostController>();
            if (ghost != null) HitGhost(ghost);
        }

        void HitGhost(GhostController ghost)
        {
            if (!Active || !ghost.IsAlive) return;
            bool kills = ghost.Type != null && ghost.KilledByBall(IsBig);
            ghost.HitByBall(Bounces, IsBig);
            var score = ScoreManager.Instance;
            if (kills && score != null) score.AddCarambola(Bounces);
            else if (!kills && score != null && ghost.Type != null)
            {
                // Explicar por qué no muere
                score.Announce(ghost.Weakness == GhostWeakness.Ball ? "¡Es demasiado grande! Coge la pelota grande"
                    : ghost.Weakness == GhostWeakness.Flashlight
                    ? "¡Aturdido! A este, con la linterna"
                    : "¡Aturdido! A este, con pintura y linterna");
            }
            Debug.Log($"[Espectros] Pelota da a fantasma {ghost.Type?.displayName} ({(kills ? "eliminado" : "aturdido")}, {Bounces} rebotes)");
            if (AudioManager.Instance != null) AudioManager.Instance.PlayAt(SfxLibrary.GhostHit, transform.position);
            Despawn();
        }

        // Al pararse: en el modo de coger pelotas se deja en ese sitio una pelota para coger (si está dentro de la habitación)
        void LeaveAsPickup()
        {
            Vector3 p = transform.position;
            bool inside = !RoomBounds(out Bounds room) || room.Contains(p);
            if (inside && BallPickups.Instance != null && GameSettings.Instance.throwMode == ThrowMode.Pickup)
                BallPickups.Instance.Drop(p, IsBig ? PickupKind.BigBall : PickupKind.Ball);
            Despawn();
        }

        public void Despawn()
        {
            if (!Active) return;
            Active = false;
            ActiveBalls.Remove(this);
            gameObject.SetActive(false);
            if (owner != null) owner.Return(this);
        }
    }
}
