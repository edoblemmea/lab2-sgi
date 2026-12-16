using System.Collections.Generic;
using UnityEngine;

namespace Espectros
{
    // Pelotas apoyadas encima de los muebles reales (mesas, estanterías...). Se cogen tocándolas con la mano
    // (sin cerrar el puño) y se lanzan con el movimiento de lanzar. Al coger una, al rato aparece otra
    // en otro mueble: hay que moverse por la habitación para recargar.
    // Las pelotas lanzadas, cuando se paran (en el suelo o en un mueble), se quedan ahí y se pueden volver a coger.
    // Sin manos (editor): se cogen acercando la cabeza y se lanzan con la tecla B.
    // Ball: pelota normal. BigBall y Bucket solo salen en las fases del jefe que los necesitan
    public enum PickupKind { Ball, BigBall, Bucket }

    public class BallPickups : MonoBehaviour
    {
        public static BallPickups Instance { get; private set; }

        [SerializeField] Material ballMaterial;
        [SerializeField] float ballSize = 0.08f;
        [Tooltip("Modelo del cubo de pintura (si falta, se usa un cilindro)")]
        [SerializeField] GameObject bucketPrefab;
        [Tooltip("Textura del cubo (si falta, se intenta sacar del material del modelo)")]
        [SerializeField] Texture bucketTexture;

        class Pickup
        {
            public Transform t;
            public int heldBy = -1; // -1 = en el mueble; 0/1 = mano izquierda/derecha; 2 = cámara (editor)
            public bool active;
            public Vector3 restPos;
            public bool dropped;     // pelota lanzada que se ha quedado parada (no cuenta para las de los muebles)
            public float droppedAt;
            public float lostSince = -1f; // desde cuándo no se ve la mano que la tiene
            public PickupKind kind;
        }

        readonly List<Pickup> pickups = new List<Pickup>();
        readonly Pickup[] held = new Pickup[3];
        float nextSpawn;
        GameSettings settings;
        HandTracker tracker;

        public bool IsHolding(HandSide side) => held[(int)side] != null;
        public bool IsHoldingAny => held[0] != null || held[1] != null || held[2] != null;
        // Pelotas que se pueden coger ahora (en los muebles y las lanzadas que se han quedado en el suelo)
        public int OnFurniture { get { int n = 0; foreach (var p in pickups) if (p.active && p.heldBy < 0 && p.kind == PickupKind.Ball) n++; return n; } }
        public PickupKind HeldKind(HandSide side) => held[(int)side] != null ? held[(int)side].kind : PickupKind.Ball;

        void Awake() => Instance = this;

        void Start()
        {
            settings = GameSettings.Instance;
            tracker = FindAnyObjectByType<HandTracker>();
        }

        bool Enabled => settings != null && settings.throwMode == ThrowMode.Pickup;
        bool warnedMode;
        float nextNoSpotLog, nextStatusLog;

        void Update()
        {
            var gm = GameManager.Instance;
            if (!Enabled && !warnedMode && settings != null)
            {
                warnedMode = true;
                Debug.LogWarning($"[Espectros] Pelotas en las mesas desactivadas: Throw Mode es {settings.throwMode} (tiene que ser Pickup)");
            }
            // También en el aviso de «Ronda N» y entre rondas: así no se pierde la pelota que se tiene en la mano
            bool playing = Enabled && gm != null && BallThrower.CanThrowNow();
            if (!playing)
            {
                foreach (var p in pickups) Hide(p);
                return;
            }

            // Siempre hay pickupBallsAtOnce en los muebles: cuando se coge una, al rato aparece otra
            int onFurniture = 0;
            foreach (var p in pickups) if (p.active && !p.dropped && p.heldBy < 0 && p.kind == PickupKind.Ball) onFurniture++;
            if (onFurniture < settings.pickupBallsAtOnce && Time.time >= nextSpawn) Spawn();
            UpdateSpecial();

            // Estado en el log cada 15 s (para depurar con adb logcat)
            if (Time.time >= nextStatusLog)
            {
                nextStatusLog = Time.time + 15f;
                int dropped = 0;
                foreach (var p in pickups) if (p.active && p.dropped && p.heldBy < 0) dropped++;
                Debug.Log($"[Espectros] Pelotas: {onFurniture} en muebles, {dropped} en el suelo, " +
                          $"mano izq {(held[0] != null ? "sí" : "no")}, der {(held[1] != null ? "sí" : "no")}");
            }

            bool hands = tracker != null && (tracker.IsTracked(HandSide.Left) || tracker.IsTracked(HandSide.Right));
            foreach (var p in pickups)
            {
                if (!p.active) continue;
                if (p.heldBy < 0)
                {
                    // Las de los muebles flotan un poco para que se vean; las del suelo se quedan quietas
                    p.t.position = p.dropped ? p.restPos
                        : p.restPos + Vector3.up * (Mathf.Sin(Time.time * 2.5f + p.restPos.x * 5f) * 0.01f);
                    TryPick(p, hands);
                }
                else Follow(p);
            }
        }

        void TryPick(Pickup p, bool hands)
        {
            float d = settings.pickupDistance + ExtraRadius(p.kind);
            if (hands)
            {
                for (int h = 0; h < 2; h++)
                {
                    var side = (HandSide)h;
                    if (held[h] != null || !tracker.IsTracked(side)) continue;
                    bool touch = (tracker.PalmPose(side).position - p.t.position).sqrMagnitude < d * d;
                    if (!touch && tracker.TryGetJointPose(side, UnityEngine.XR.Hands.XRHandJointID.IndexTip, out var tip))
                        touch = (tip.position - p.t.position).sqrMagnitude < d * d;
                    if (touch) { Grab(p, h); return; }
                }
            }
#if UNITY_EDITOR
            // Solo en el editor sin manos: se coge acercando la cámara. En el casco no, porque al agacharse
            // con las manos fuera de la vista la pelota se quedaba pegada a la cara.
            else if (held[2] == null)
            {
                float dn = settings.starPickupDistanceNoHands;
                if ((PlayerHead.Position - p.t.position).sqrMagnitude < dn * dn) Grab(p, 2);
            }
#endif
        }

        void Grab(Pickup p, int who)
        {
            // Si era de un mueble, empieza a contar para que salga otra
            if (!p.dropped) nextSpawn = Mathf.Max(nextSpawn, Time.time + settings.pickupRespawnTime);
            p.dropped = false;
            p.lostSince = -1f;
            p.heldBy = who;
            held[who] = p;
            if (AudioManager.Instance != null) AudioManager.Instance.PlayAt(SfxLibrary.Click, p.t.position, 0.7f, 1.4f);
            Debug.Log($"[Espectros] Pelota cogida ({(who == 2 ? "editor" : ((HandSide)who).ToString())})");
        }

        void Follow(Pickup p)
        {
            if (p.heldBy == 2)
            {
#if !UNITY_EDITOR
                // En el casco nunca debería pasar: si pasa, la pelota se suelta donde está
                Vector3 at = p.t.position;
                Hide(p);
                Drop(at);
#else
                var head = PlayerHead.Transform;
                if (head != null) p.t.position = head.position + head.forward * 0.35f + head.right * 0.12f - head.up * 0.15f;
#endif
                return;
            }
            var side = (HandSide)p.heldBy;
            if (tracker != null && tracker.IsTracked(side))
            {
                p.t.position = tracker.PalmPose(side).position + tracker.PalmNormal(side) * (0.045f + ExtraRadius(p.kind));
                p.lostSince = -1f;
                return;
            }
            // Si el casco pierde la mano mucho rato, la pelota se queda donde estaba (si no, esa mano no podría coger otra)
            if (p.lostSince < 0f) p.lostSince = Time.time;
            else if (Time.time - p.lostSince > settings.pickupLostHandTime)
            {
                Vector3 pos = p.t.position;
                Debug.Log($"[Espectros] Mano {side} perdida con la pelota: se queda en {pos}");
                Hide(p);
                Drop(pos);
            }
        }

        // El lanzador se queda con la pelota de esa mano (o de la cámara en el editor). Devuelve dónde estaba.
        public bool TryConsume(HandSide side, out Vector3 position) => TryConsume((int)side, out position, out _);
        public bool TryConsume(HandSide side, out Vector3 position, out PickupKind kind) => TryConsume((int)side, out position, out kind);
        public bool TryConsumeEditor(out Vector3 position) => TryConsume(2, out position, out _);
        public bool TryConsumeEditor(out Vector3 position, out PickupKind kind) => TryConsume(2, out position, out kind);

        bool TryConsume(int who, out Vector3 position, out PickupKind kind)
        {
            position = default;
            kind = PickupKind.Ball;
            var p = held[who];
            if (p == null) return false;
            position = p.t.position;
            kind = p.kind;
            held[who] = null;
            Hide(p);
            return true;
        }

        // Una pelota lanzada se ha parado aquí: se queda para volver a cogerla
        public void Drop(Vector3 position, PickupKind kind = PickupKind.Ball)
        {
            if (!Enabled) return;
            // Límite de pelotas en el suelo: si hay demasiadas, desaparece la más antigua
            int dropped = 0;
            Pickup oldest = null;
            foreach (var o in pickups)
            {
                if (!o.active || !o.dropped || o.heldBy >= 0 || o.kind != PickupKind.Ball) continue;
                dropped++;
                if (oldest == null || o.droppedAt < oldest.droppedAt) oldest = o;
            }
            if (dropped >= settings.pickupMaxDropped && oldest != null) Hide(oldest);

            var p = GetFree(kind);
            p.dropped = true;
            p.droppedAt = Time.time;
            Place(p, position + Vector3.up * ExtraRadius(kind));
        }

        void Hide(Pickup p)
        {
            if (p.heldBy >= 0 && held[p.heldBy] == p) held[p.heldBy] = null;
            p.heldBy = -1;
            p.active = false;
            if (p.t != null) p.t.gameObject.SetActive(false);
        }

        // ---------- Dónde aparecen: encima de los muebles reales ----------

        void Spawn()
        {
            nextSpawn = Time.time + 1f;
            if (!FindSpot(out Vector3 pos)) return;

            var p = GetFree(PickupKind.Ball);
            p.dropped = false;
            Place(p, pos + Vector3.up * (ballSize * 0.5f));
            Debug.Log($"[Espectros] Pelota colocada en {pos} ");
        }

        Pickup GetFree(PickupKind kind)
        {
            Pickup p = pickups.Find(x => !x.active && x.kind == kind);
            if (p == null)
            {
                GameObject go;
                if (kind == PickupKind.Bucket) go = CreateBucket();
                else
                {
                    go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    Destroy(go.GetComponent<Collider>());
                }
                go.name = kind + "Pickup";
                go.transform.SetParent(transform, false);
                if (kind != PickupKind.Bucket) go.transform.localScale = Vector3.one * Size(kind);
                foreach (var r in go.GetComponentsInChildren<Renderer>())
                {
                    if (kind == PickupKind.Bucket)
                    {
                        // El modelo del cubo usa un material del pipeline antiguo (en URP se vería rosa):
                        // se hace uno de URP con su textura original, en todas las ranuras de material
                        r.sharedMaterials = BucketMaterials(r);
                        continue;
                    }
                    if (ballMaterial != null) r.sharedMaterial = ballMaterial;
                    if (kind != PickupKind.Ball)
                    {
                        var mpb = new MaterialPropertyBlock();
                        Color c = kind == PickupKind.BigBall ? settings.bigBallColor : settings.bucketColor;
                        mpb.SetColor("_BaseColor", c);
                        mpb.SetColor("_Color", c);
                        r.SetPropertyBlock(mpb);
                    }
                }
                p = new Pickup { t = go.transform, kind = kind };
                pickups.Add(p);
            }
            return p;
        }

        Material bucketMat;
        Material[] BucketMaterials(Renderer r)
        {
            if (bucketMat == null && ballMaterial != null)
            {
                Texture tex = bucketTexture;
                if (tex == null)
                    foreach (var m in r.sharedMaterials)
                        if (m != null && m.HasProperty("_MainTex") && m.GetTexture("_MainTex") != null) { tex = m.GetTexture("_MainTex"); break; }
                bucketMat = new Material(ballMaterial) { name = "M_Bucket (runtime)" };
                if (bucketMat.HasProperty("_BaseColor")) bucketMat.SetColor("_BaseColor", tex != null ? Color.white : new Color(0.75f, 0.75f, 0.8f));
                if (tex != null && bucketMat.HasProperty("_BaseMap")) bucketMat.SetTexture("_BaseMap", tex);
                Debug.Log($"[Espectros] Cubo de pintura: material URP {(tex != null ? "con su textura" : "sin textura (gris)")}");
            }
            var mats = new Material[Mathf.Max(1, r.sharedMaterials.Length)];
            for (int i = 0; i < mats.Length; i++) mats[i] = bucketMat;
            return mats;
        }

        float Size(PickupKind k) => k == PickupKind.BigBall ? settings.bigBallSize : k == PickupKind.Bucket ? settings.bucketSize : ballSize;
        // Lo que es más grande que una pelota normal (para cogerlo y para separarlo de la palma)
        float ExtraRadius(PickupKind k) => k == PickupKind.Ball ? 0f : Mathf.Max(0f, (Size(k) - ballSize) * 0.5f);

        // Cubo: el modelo del paquete Low Poly Casual Bucket escalado para que su lado mayor mida bucketSize
        // y centrado en el pivote; si no está asignado, un cilindro
        GameObject CreateBucket()
        {
            var root = new GameObject("Bucket");
            float size = settings.bucketSize;
            if (bucketPrefab != null)
            {
                var model = Instantiate(bucketPrefab, root.transform, false);
                foreach (var c in model.GetComponentsInChildren<Collider>()) Destroy(c);
                var rs = model.GetComponentsInChildren<Renderer>();
                if (rs.Length > 0)
                {
                    Bounds b = rs[0].bounds;
                    foreach (var r in rs) b.Encapsulate(r.bounds);
                    float k = size / Mathf.Max(0.0001f, Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z)));
                    Vector3 p0 = model.transform.localPosition;
                    model.transform.localScale *= k;
                    model.transform.localPosition = -k * (b.center - p0);
                }
            }
            else
            {
                var c = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Destroy(c.GetComponent<Collider>());
                c.transform.SetParent(root.transform, false);
                c.transform.localScale = new Vector3(size * 0.85f, size * 0.5f, size * 0.85f);
            }
            return root;
        }

        // Pelota grande o cubo de pintura: hay uno en un mueble mientras el jefe está en la fase que lo necesita
        float nextSpecialSpawn;
        void UpdateSpecial()
        {
            bool needAny = false;
            PickupKind need = PickupKind.Ball;
            foreach (var g in GhostController.All)
            {
                if (g == null || !g.IsAlive || !g.IsBoss) continue;
                if (g.Weakness == GhostWeakness.Ball) { need = PickupKind.BigBall; needAny = true; }
                else if (g.Weakness == GhostWeakness.PaintThenFlashlight) { need = PickupKind.Bucket; needAny = true; }
                break;
            }
            bool have = false;
            foreach (var p in pickups)
            {
                if (!p.active || p.kind == PickupKind.Ball) continue;
                if (needAny && p.kind == need) have = true;
                else Hide(p); // ya no hace falta (otra fase del jefe o jefe derrotado)
            }
            if (!needAny) return;
            if (need == PickupKind.BigBall)
                foreach (var b in Ball.ActiveBalls) if (b != null && b.IsBig) have = true; // la que está volando
            if (have || Time.time < nextSpecialSpawn) return;
            nextSpecialSpawn = Time.time + 1f;
            if (!FindSpot(out Vector3 pos)) return;
            var sp = GetFree(need);
            sp.dropped = false;
            Place(sp, pos + Vector3.up * (Size(need) * 0.5f));
            Debug.Log($"[Espectros] {(need == PickupKind.BigBall ? "Pelota grande" : "Cubo de pintura")} colocado en {pos}");
        }

        void Place(Pickup p, Vector3 center)
        {
            p.restPos = center;
            p.t.position = p.restPos;
            p.heldBy = -1;
            p.active = true;
            p.t.gameObject.SetActive(true);
        }

        bool FindSpot(out Vector3 pos)
        {
            // Muebles con superficie a una altura cómoda (mesas, estanterías bajas, sofás...), medida desde el suelo
            float floor = FloorY();
            var candidates = new List<FurnitureInfo>();
            foreach (var f in FurnitureInfo.All)
                if (f != null && f.kind != FurnitureKind.Screen && f.kind != FurnitureKind.Chair
                    && f.Top - floor > 0.3f && f.Top - floor < 1.5f)
                    candidates.Add(f);

            for (int attempt = 0; attempt < 20; attempt++)
            {
                // Los primeros intentos solo valen sitios que se ven desde la cabeza
                bool needVisible = attempt < 10;
                if (candidates.Count > 0 && attempt < 14)
                {
                    var f = candidates[Random.Range(0, candidates.Count)];
                    // Un punto al azar dentro de la caja del mueble (en horizontal), con margen
                    var h = f.HalfExtents;
                    Vector3 local = new Vector3(Random.Range(-h.x * 0.7f, h.x * 0.7f), 0f, Random.Range(-h.z * 0.7f, h.z * 0.7f));
                    Vector3 p = f.transform.TransformPoint(local);
                    // Rayo desde bien arriba (por si la caja no está centrada donde creemos) hasta el suelo,
                    // y nos quedamos con la primera superficie horizontal por encima de 30 cm
                    Vector3 from = new Vector3(p.x, Mathf.Max(f.Top, f.Center.y) + 1f, p.z);
                    var hits = Physics.RaycastAll(from, Vector3.down, 3f, Layers.SceneMeshMask, QueryTriggerInteraction.Ignore);
                    System.Array.Sort(hits, (x, y) => x.distance.CompareTo(y.distance));
                    foreach (var hit in hits)
                    {
                        if (hit.normal.y < 0.8f) continue;
                        float height = hit.point.y - floor;
                        if (height > 1.5f) continue;   // algo que está por encima (balda, lámpara...): seguir bajando
                        if (height < 0.3f) break;      // ya es el suelo: el mueble no tiene superficie aquí
                        if (TooClose(hit.point) || !InsideRoom(hit.point)) break;
                        if (needVisible && !Visible(hit.point)) break; // dentro de una estantería, detrás de algo...
                        pos = hit.point;
                        return true;
                    }
                }
                else
                {
                    // Sin muebles (o sin sitio en ellos): en el suelo, delante de la jugadora para que la vea
                    Vector3 fwd = Vector3.ProjectOnPlane(PlayerHead.Forward, Vector3.up);
                    if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
                    Vector3 dir = Quaternion.Euler(0f, Random.Range(-60f, 60f), 0f) * fwd.normalized;
                    Vector3 from = PlayerHead.Position + dir * Random.Range(0.6f, 1.5f);
                    if (Physics.Raycast(from, Vector3.down, out var hit, 3f, Layers.SceneMeshMask, QueryTriggerInteraction.Ignore)
                        && hit.normal.y > 0.8f && !TooClose(hit.point) && InsideRoom(hit.point)
                        && (attempt >= 18 || Visible(hit.point)))
                    {
                        pos = hit.point;
                        return true;
                    }
                }
            }
            pos = default;
            if (Time.time >= nextNoSpotLog)
            {
                nextNoSpotLog = Time.time + 10f;
                Debug.LogWarning($"[Espectros] Pelotas: no encuentro sitio ({candidates.Count} muebles candidatos de {FurnitureInfo.All.Count})");
            }
            return false;
        }

        // Altura del suelo debajo de la cabeza (se vuelve a medir cada pocos segundos, por si al principio no había mesh)
        float floorY = float.NaN, nextFloorCheck;
        float FloorY()
        {
            if ((float.IsNaN(floorY) || Time.time >= nextFloorCheck)
                && Physics.Raycast(PlayerHead.Position, Vector3.down, out var hit, 3f, Layers.SceneMeshMask, QueryTriggerInteraction.Ignore)
                && hit.normal.y > 0.8f)
            {
                floorY = hit.point.y;
                nextFloorCheck = Time.time + 5f;
            }
            return float.IsNaN(floorY) ? PlayerHead.Position.y - 1.5f : floorY;
        }

        // Se ve desde la cabeza (nada de la habitación ni de los muebles en medio)
        static bool Visible(Vector3 surfacePoint)
        {
            Vector3 target = surfacePoint + Vector3.up * 0.06f;
            // Solo la mesh: la caja del mueble suele ser más alta que su superficie real y taparía la pelota
            return !Physics.Linecast(PlayerHead.Position, target, Layers.SceneMeshMask, QueryTriggerInteraction.Ignore);
        }

        // Dentro de la caja de la habitación (si aún no hay mesh, vale cualquier sitio)
        static bool InsideRoom(Vector3 p) => !Ball.RoomBounds(out Bounds room) || room.Contains(p + Vector3.up * 0.05f);

        bool TooClose(Vector3 p)
        {
            foreach (var o in pickups)
                if (o.active && (o.restPos - p).sqrMagnitude < 0.2f * 0.2f) return true;
            return false;
        }
    }
}
