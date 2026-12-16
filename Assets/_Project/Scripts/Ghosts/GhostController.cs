using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace Espectros
{
    public enum GhostState { Entering, SeekingHide, Hidden, Peeking, Approaching, Scaring, Fleeing, Dying }

    // Fantasma: máquina de estados con enum + switch.
    // Vuela en línea recta y atraviesa paredes y muebles (sin NavMesh). El pivote es el centro del fantasma.
    [RequireComponent(typeof(SphereCollider))]
    public class GhostController : MonoBehaviour
    {
        static readonly List<GhostController> all = new List<GhostController>();
        public static IReadOnlyList<GhostController> All => all;

        [SerializeField] Animator animator;
        [Tooltip("Hijo con el modelo: se balancea arriba y abajo")]
        [SerializeField] Transform visual;
        [SerializeField] AudioSource audioSource;
        [Tooltip("Texto de depuración (si está vacío se crea solo)")]
        [SerializeField] TMP_Text debugLabel;
        [Tooltip("Capa de color del tipo de fantasma (Custom/GhostOverlay)")]
        [SerializeField] Material tintMaterial;
        [Tooltip("Manchas de pintura pegadas al fantasma (Custom/GhostPaint)")]
        [SerializeField] Material paintMaterial;

        public GhostType Type { get; private set; }
        // Tipo actual: el jefe va cambiando de tipo (y con él, de debilidad y de color)
        GhostType phaseType;
        public GhostType Kind => phaseType != null ? phaseType : Type;
        public GhostWeakness Weakness => Kind != null ? Kind.weakness : GhostWeakness.Flashlight;
        public Color CurrentColor => Kind != null ? Kind.color : Color.white;
        public bool IsBoss => Type != null && Type.isBoss;

        // Jefe
        int bossPhase, bossSegmentsLeft;
        float bossPhaseTimer;
        // Pícaro
        float dodgeUntil, nextGiggle;
        Vector3 dodgeTarget;
        Ball lastBallChecked;
        public GhostState State { get; private set; } = GhostState.Entering;
        public float Health { get; private set; }
        public Vector3 Center => transform.position;
        public bool IsAlive => State != GhostState.Dying;
        public bool IsRevealed => Time.time < revealedUntil;

        public event Action<GhostController> Died;

        GameSettings settings;
        HidingSpotFinder finder;
        SphereCollider col;
        Renderer[] renderers;
        MaterialPropertyBlock mpb;
        static readonly int ColorId = Shader.PropertyToID("_Color");
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int IntensityId = Shader.PropertyToID("_Intensity");

        HidingSpot spot;
        Vector3 exitPoint;
        float speedMultiplier = 1f;
        float stateTime, hiddenDuration, seenTimer, stunTimer, flashTimer, revealedUntil = -1f;
        bool litThisFrame;
        Material[][] baseMaterials;
        Material silhouetteMaterial;
        float silhouetteUntil = -1f;
        bool silhouetteShown;
        AudioSource ambient;

        // Manchas de pintura: posición relativa al fantasma, color y cuándo se pegó
        const int MaxPaint = 4;
        readonly Vector3[] paintLocal = new Vector3[MaxPaint];
        readonly Color[] paintColor = new Color[MaxPaint];
        readonly float[] paintRadius = new float[MaxPaint];
        int paintCount, paintNext;
        bool paintShown;
        readonly Vector4[] paintPointsBuf = new Vector4[MaxPaint];
        readonly Vector4[] paintColorsBuf = new Vector4[MaxPaint];
        static readonly int PaintPointsId = Shader.PropertyToID("_PaintPoints");
        static readonly int PaintColorsId = Shader.PropertyToID("_PaintColors");
        float lastLitTime = -10f;

        // Paralizado por la luz: no se mueve ni puede huir mientras lo iluminan y un rato después
        bool StunnedByLight => Time.time - lastLitTime < settings.lightStunTime;
        Vector3 visualBasePos;
        float bobPhase;

        // ---------- Inicio ----------

        void Awake()
        {
            col = GetComponent<SphereCollider>();
            col.isTrigger = true;
            renderers = GetComponentsInChildren<Renderer>();
            baseMaterials = new Material[renderers.Length][];
            for (int i = 0; i < renderers.Length; i++) baseMaterials[i] = renderers[i].sharedMaterials;
            mpb = new MaterialPropertyBlock();
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (visual != null) visualBasePos = visual.localPosition;
            bobPhase = UnityEngine.Random.value * 10f;
        }

        void OnEnable() => all.Add(this);
        void OnDisable() => all.Remove(this);

        public void Init(GhostType type, Vector3 entryPoint, Vector3 exit, float speedMult)
        {
            settings = GameSettings.Instance;
            finder = HidingSpotFinder.Instance;
            Type = type;
            Health = type.health;
            speedMultiplier = speedMult;
            transform.position = entryPoint;
            exitPoint = exit;
            // El tamaño del tipo escala el modelo (el prefab está hecho a 45 cm)
            transform.localScale = Vector3.one * (type.size / 0.45f);
            col.radius = 0.18f;
            if (type.isBoss && type.bossPhases != null && type.bossPhases.Length > 0)
            {
                bossPhase = 0;
                phaseType = type.bossPhases[0];
                bossSegmentsLeft = Mathf.Max(1, type.bossSegments);
                Health = settings.bossByPhases ? BossPhaseHealth(phaseType) : type.bossSegmentHealth;
                bossPhaseTimer = 0f;
            }
            if (debugLabel == null) CreateDebugLabel();
            RefreshMaterials();
            ApplyColor(0f);
            StartAmbient();
            Play(type.appearSound, SfxLibrary.GhostAppear);
            SetState(GhostState.Entering);
        }

        // ---------- Bucle ----------

        void Update()
        {
            if (Type == null || State == GhostState.Dying) return;

            stateTime += Time.deltaTime;
            if (stunTimer > 0f) stunTimer -= Time.deltaTime;
            if (IsBoss) UpdateBossPhase();
            if (TryDodge()) { UpdateVisuals(); litThisFrame = false; return; }
            bool enraged = GameManager.Instance != null && GameManager.Instance.IsEnraged;

            switch (State)
            {
                case GhostState.Entering:
                    if (MoveTo(exitPoint, Speed * 0.7f)) SetState(GhostState.SeekingHide);
                    break;

                case GhostState.SeekingHide:
                    if (enraged || finder == null) { SetState(GhostState.Approaching); break; }
                    if (spot == null) spot = finder.Reserve(this, transform.position);
                    if (MoveTo(spot.position, Speed)) SetState(GhostState.Hidden);
                    break;

                case GhostState.Hidden:
                    if (enraged) { SetState(GhostState.Approaching); break; }
                    // Si la jugadora se ha movido y ahora lo ve, se va a otro sitio
                    if (CountSeen(IsSeenByPlayer()) >= settings.seenToFlee) { SetState(GhostState.Fleeing); break; }
                    if (stateTime >= hiddenDuration) SetState(GhostState.Peeking);
                    break;

                case GhostState.Peeking:
                    MoveTo(spot != null ? spot.peekPosition : transform.position, Speed * 0.5f);
                    if (CountSeen(IsSeenByPlayer()) >= settings.seenToFlee)
                    {
                        PlayAnim("surprised");
                        SetState(GhostState.Fleeing);
                    }
                    else if (stateTime >= settings.peekDuration * Kind.peekTimeMultiplier + 1f)
                    {
                        SetState(GhostState.Approaching); // nadie lo ha visto: a por ella
                    }
                    break;

                case GhostState.Approaching:
                    bool seen = !enraged && IsSeenByPlayer();
                    // Cuando lo miras se queda quieto; si lo miras un rato, huye
                    if (CountSeen(seen) >= settings.seenToFlee * 3f) { SetState(GhostState.Fleeing); break; }
                    if (!seen)
                    {
                        Vector3 target = PlayerHead.Position - Vector3.up * 0.15f;
                        MoveTo(target, Speed * (enraged ? 1f : settings.approachSpeedFactor) * Kind.approachSpeedMultiplier);
                        if ((PlayerHead.Position - transform.position).magnitude < settings.scareDistance)
                            SetState(GhostState.Scaring);
                    }
                    break;

                case GhostState.Scaring:
                    if (stateTime >= 0.8f) SetState(GhostState.Fleeing);
                    break;

                case GhostState.Fleeing:
                    if (spot == null) SetState(GhostState.SeekingHide);
                    else if (MoveTo(spot.position, Speed * settings.fleeSpeedFactor)) SetState(GhostState.Hidden);
                    break;
            }

            UpdateVisuals();
            litThisFrame = false;
        }

        float Speed
        {
            get
            {
                float s = Type.speed * speedMultiplier * settings.GhostSpeedMultiplier;
                if (GameManager.Instance != null && GameManager.Instance.IsEnraged) s *= settings.enragedSpeedFactor;
                return s;
            }
        }

        // Vuela en línea recta hacia el destino. Devuelve true al llegar.
        bool MoveTo(Vector3 target, float speed)
        {
            if (stunTimer > 0f || StunnedByLight) return false; // la luz lo deja paralizado
            Vector3 goal = target;
            float amp = Kind.zigzagAmplitude;
            Vector3 to = target - transform.position;
            float dist = to.magnitude;
            if (amp > 0f && dist > 0.3f)
            {
                // Zigzag de lado a lado (más suave al llegar)
                Vector3 side = Vector3.Cross(to / dist, Vector3.up);
                if (side.sqrMagnitude < 0.01f) side = Vector3.right;
                goal += side.normalized * (Mathf.Sin((Time.time + bobPhase) * Kind.zigzagFrequency * Mathf.PI * 2f) * amp * Mathf.Min(1f, dist - 0.3f));
            }
            transform.position = Vector3.MoveTowards(transform.position, goal, speed * Time.deltaTime);
            return (transform.position - target).sqrMagnitude < 0.0025f || (amp > 0f && dist < 0.06f);
        }

        float CountSeen(bool seen)
        {
            if (StunnedByLight) return 0f; // iluminado no puede escapar
            seenTimer = seen ? seenTimer + Time.deltaTime : Mathf.Max(0f, seenTimer - Time.deltaTime);
            return seenTimer;
        }

        void SetState(GhostState s)
        {
            State = s;
            stateTime = 0f;
            seenTimer = 0f;

            switch (s)
            {
                case GhostState.Entering:
                case GhostState.SeekingHide:
                case GhostState.Approaching:
                    PlayAnim("move");
                    break;

                case GhostState.Hidden:
                    hiddenDuration = UnityEngine.Random.Range(settings.hiddenTime.x, settings.hiddenTime.y) * settings.HideTimeMultiplier * Kind.hideTimeMultiplier;
                    PlayAnim("idle");
                    break;

                case GhostState.Peeking:
                    PlayAnim("idle");
                    Giggle();
                    break;

                case GhostState.Scaring:
                    PlayAnim("attack");
                    Play(Type.scareSound, SfxLibrary.GhostScare);
                    if (PlayerHealth.Instance != null) PlayerHealth.Instance.Scare();
                    break;

                case GhostState.Fleeing:
                    PlayAnim("move");
                    if (finder != null)
                    {
                        finder.Release(spot, this);
                        float minDist = settings.fleeMinDistance;
                        spot = finder.Reserve(this, transform.position,
                            sp => (sp.position - PlayerHead.Position).magnitude >= minDist);
                    }
                    else spot = null;
                    break;
            }
        }

        // ---------- Visibilidad ----------

        // Está en el campo de visión y no lo tapa la mesh ni un mueble (comprueba el centro y la parte de arriba)
        public bool IsSeenByPlayer()
        {
            var cam = PlayerHead.Camera;
            if (cam == null) return false;
            if (Type != null && Weakness == GhostWeakness.PaintThenFlashlight && !IsRevealed) return false;

            Vector3 vp = cam.WorldToViewportPoint(Center);
            if (vp.z <= 0f || vp.x < -0.05f || vp.x > 1.05f || vp.y < -0.05f || vp.y > 1.05f) return false;

            Vector3 head = cam.transform.position;
            int mask = Layers.OccluderMask;
            float up = Type != null ? Type.size * 0.35f : 0.15f;
            return !Physics.Linecast(head, Center, mask, QueryTriggerInteraction.Ignore)
                || !Physics.Linecast(head, Center + Vector3.up * up, mask, QueryTriggerInteraction.Ignore);
        }

        // ---------- Contrato con las herramientas ----------

        public void ApplyLight(float amount)
        {
            if (!IsAlive) return;
            if (Weakness == GhostWeakness.PaintThenFlashlight && !IsRevealed) return; // invisible: la luz lo atraviesa
            litThisFrame = true;
            bool vulnerable = Weakness == GhostWeakness.Flashlight
                              || (Weakness == GhostWeakness.PaintThenFlashlight && IsRevealed);
            if (!vulnerable)
            {
                // No le hace daño, pero lo espanta
                if (State == GhostState.Approaching || State == GhostState.Peeking) SetState(GhostState.Fleeing);
                return;
            }

            if (!StunnedByLight) PlayAnim("surprised");
            lastLitTime = Time.time;
            flashTimer = 0.1f;
            Damage(amount);
        }

        public void HitByBall(int bounces) => HitByBall(bounces, false);

        // ¿La pelota lo elimina? Al jefe en su fase de travieso solo le vale la pelota grande
        public bool KilledByBall(bool big) => Weakness == GhostWeakness.Ball && (!IsBoss || big);

        public void HitByBall(int bounces, bool big)
        {
            if (!IsAlive) return;
            if (Weakness == GhostWeakness.Ball && !KilledByBall(big)) { stunTimer = 1f; return; }
            if (Weakness == GhostWeakness.Ball)
            {
                Debug.Log($"[Espectros] Pelota: fantasma {Type.displayName} eliminado con {bounces} rebotes");
                Damage(Health);
            }
            else stunTimer = 1f;
        }

        public void HitByWater()
        {
            if (!IsAlive) return;
            if (Weakness == GhostWeakness.Water) Damage(Health);
            else stunTimer = 0.5f;
        }

        public void Reveal(float seconds) => revealedUntil = Mathf.Max(revealedUntil, Time.time + seconds);

        // La pintura que le da se queda pegada como una mancha que se mueve con él (y lo revela)
        // El jefe invisible es demasiado grande: solo se revela con el cubo de pintura
        public bool NeedsBucket => IsBoss && Weakness == GhostWeakness.PaintThenFlashlight;
        float nextBucketHint;

        public void AddPaint(Color color, Vector3 worldPoint, float radius, float revealSeconds, bool bucket = false)
        {
            if (!IsAlive) return;
            if (NeedsBucket && !bucket)
            {
                if (ScoreManager.Instance != null && Time.time >= nextBucketHint)
                {
                    nextBucketHint = Time.time + 4f;
                    ScoreManager.Instance.Announce("¡Es demasiado grande! Coge el cubo de pintura");
                }
                return;
            }
            Reveal(revealSeconds);
            radius *= Mathf.Max(1f, transform.localScale.x); // en el jefe (más grande) las manchas también lo son
            int i = paintNext;
            paintNext = (paintNext + 1) % MaxPaint;
            paintCount = Mathf.Min(MaxPaint, paintCount + 1);
            paintLocal[i] = transform.InverseTransformPoint(worldPoint);
            paintColor[i] = color;
            paintRadius[i] = radius;
            RefreshMaterials();
        }

        // Las manchas duran lo que dura el revelado y se desvanecen en el último segundo
        void UpdatePaint()
        {
            if (paintCount == 0) return;
            float left = revealedUntil - Time.time;
            if (left <= 0f)
            {
                paintCount = 0;
                RefreshMaterials();
                return;
            }
            float fade = Mathf.Clamp01(left);
            for (int k = 0; k < MaxPaint; k++)
            {
                if (k < paintCount)
                {
                    Vector3 w = transform.TransformPoint(paintLocal[k]);
                    paintPointsBuf[k] = new Vector4(w.x, w.y, w.z, paintRadius[k]);
                    var c = paintColor[k];
                    paintColorsBuf[k] = new Vector4(c.r, c.g, c.b, fade);
                }
                else
                {
                    paintPointsBuf[k] = Vector4.zero;
                    paintColorsBuf[k] = Vector4.zero;
                }
            }
            mpb.SetVectorArray(PaintPointsId, paintPointsBuf);
            mpb.SetVectorArray(PaintColorsId, paintColorsBuf);
        }

        void Damage(float amount)
        {
            Health -= amount;
            // El jefe suelta un fantasma pequeño a mitad de cada fase
            if (IsBoss && settings.bossByPhases && settings.bossMinionAtHalfHealth && !halfMinionDone && Health > 0f
                && Health <= BossPhaseHealth(phaseType) * 0.5f)
            {
                halfMinionDone = true;
                SpawnMinions(1, Kind);
                if (ScoreManager.Instance != null) ScoreManager.Instance.Announce("¡El jefe suelta un fantasma pequeño!");
            }
            if (Health > 0f) return;
            if (IsBoss && settings.bossByPhases && Type.bossPhases != null && bossPhase < Type.bossPhases.Length - 1) BossNextPhase();
            else if (IsBoss && !settings.bossByPhases && bossSegmentsLeft > 1) BossSplit();
            else Die();
        }

        // ---------- Pícaro: esquivar pelotas y reírse ----------

        bool TryDodge()
        {
            if (Time.time < dodgeUntil)
            {
                transform.position = Vector3.MoveTowards(transform.position, dodgeTarget, Speed * 6f * Time.deltaTime);
                return true;
            }
            if (Kind.dodgeChance <= 0f || stunTimer > 0f || StunnedByLight || IsBoss) return false; // el jefe es demasiado grande para esquivar
            foreach (var b in Ball.ActiveBalls)
            {
                if (b == null || b == lastBallChecked) continue;
                Vector3 toMe = transform.position - b.transform.position;
                float d = toMe.magnitude;
                Vector3 v = b.Velocity;
                if (d > 1.6f || d < 0.05f || v.sqrMagnitude < 1f) continue;
                if (Vector3.Dot(v.normalized, toMe / d) < 0.85f) continue; // no viene hacia él
                lastBallChecked = b;                                      // una tirada por pelota
                if (UnityEngine.Random.value > Kind.dodgeChance) return false;
                Vector3 side = Vector3.Cross(v.normalized, Vector3.up).normalized;
                if (UnityEngine.Random.value < 0.5f) side = -side;
                dodgeTarget = transform.position + side * 0.6f + Vector3.up * 0.15f;
                dodgeUntil = Time.time + 0.25f;
                PlayAnim("surprised");
                Giggle(true);
                Debug.Log($"[Espectros] El fantasma {Kind.displayName} esquiva la pelota");
                return true;
            }
            return false;
        }

        void Giggle(bool force = false)
        {
            if (!Kind.giggles || (!force && Time.time < nextGiggle)) return;
            nextGiggle = Time.time + 2f;
            float vol = settings != null ? settings.effectsVolume : 1f;
            if (audioSource != null) { audioSource.pitch = UnityEngine.Random.Range(1.1f, 1.3f); audioSource.PlayOneShot(SfxLibrary.Giggle, vol); }
        }

        // ---------- Jefe final ----------

        void UpdateBossPhase()
        {
            if (settings.bossByPhases) return; // por fases: solo cambia al derrotar cada una
            var phases = Type.bossPhases;
            if (phases == null || phases.Length < 2) return;
            bossPhaseTimer += Time.deltaTime;
            if (bossPhaseTimer < Type.bossPhaseDuration) return;
            bossPhaseTimer = 0f;
            bossPhase = (bossPhase + 1) % phases.Length;
            phaseType = phases[bossPhase];
            ApplyColor(0f);
            PlayAnim("attack");
            Play(null, SfxLibrary.GhostAppear);
            if (ScoreManager.Instance != null)
                ScoreManager.Instance.Announce($"¡El jefe cambia! Ahora es {phaseType.displayName.ToLower()}");
            Debug.Log($"[Espectros] Jefe: cambia a {phaseType.displayName}");
        }

        float BossPhaseHealth(GhostType phase) => (phase != null ? phase.health : 1.5f) * settings.bossPhaseHealthMultiplier;

        // Jefe por fases: al derrotar una, crece y pasa al siguiente tipo (linterna → pelota grande → cubo de pintura y linterna)
        void BossNextPhase()
        {
            var beaten = phaseType;
            halfMinionDone = false;
            SpawnMinions(settings.bossMinionsPerPhase, beaten);
            bossPhase++;
            phaseType = Type.bossPhases[bossPhase];
            Health = BossPhaseHealth(phaseType);
            transform.localScale *= settings.bossGrowthPerPhase;
            revealedUntil = -1f;
            paintCount = 0;
            stunTimer = 1.5f;
            ApplyColor(0f);
            RefreshMaterials();
            PlayAnim("attack");
            Play(null, SfxLibrary.GhostAppear);
            string msg = phaseType.weakness == GhostWeakness.Ball ? "¡El jefe crece! Ahora es travieso: lánzale la pelota grande"
                : phaseType.weakness == GhostWeakness.PaintThenFlashlight ? "¡El jefe se vuelve invisible! Píntalo con el cubo y luego linterna"
                : $"¡El jefe crece! Ahora es {phaseType.displayName.ToLower()}";
            if (ScoreManager.Instance != null) ScoreManager.Instance.Announce(msg);
            Debug.Log($"[Espectros] Jefe: fase {bossPhase + 1}/{Type.bossPhases.Length} ({phaseType.displayName}), escala {transform.localScale.x:0.00}");
            SetState(GhostState.Fleeing);
        }

        bool halfMinionDone;

        // Fantasmas pequeños que salen del jefe según se le va venciendo. Nunca invisibles: sin pintura no se podrían matar
        void SpawnMinions(int n, GhostType t)
        {
            if (GhostSpawner.Instance == null || n <= 0 || t == null) return;
            if (t.weakness == GhostWeakness.PaintThenFlashlight && Type.bossPhases != null && Type.bossPhases.Length > 0) t = Type.bossPhases[0];
            for (int i = 0; i < n; i++)
            {
                float a = (i + UnityEngine.Random.value * 0.5f) * Mathf.PI * 2f / n;
                Vector3 off = new Vector3(Mathf.Cos(a), 0.1f, Mathf.Sin(a)) * 0.6f;
                var m = GhostSpawner.Instance.SpawnAt(t, transform.position, transform.position + off, speedMultiplier);
                if (m != null) m.MakeMinion(settings.bossMinionScale, settings.bossMinionHealth);
            }
            Debug.Log($"[Espectros] Jefe: suelta {n} fantasmas pequeños ({t.displayName})");
        }

        public void MakeMinion(float scale, float healthMultiplier)
        {
            transform.localScale *= scale;
            Health *= healthMultiplier;
        }

        void BossSplit()
        {
            bossSegmentsLeft--;
            Health = Type.bossSegmentHealth;
            transform.localScale *= 0.85f;
            stunTimer = 1f;
            PlayAnim("surprised");
            Play(null, SfxLibrary.GhostDie);
            // Suelta fantasmas pequeños del tipo que tiene ahora
            if (GhostSpawner.Instance != null)
                for (int i = 0; i < Type.bossSplitCount; i++)
                {
                    float a = (i + UnityEngine.Random.value * 0.5f) * Mathf.PI * 2f / Mathf.Max(1, Type.bossSplitCount);
                    Vector3 off = new Vector3(Mathf.Cos(a), 0.1f, Mathf.Sin(a)) * 0.5f;
                    GhostSpawner.Instance.SpawnAt(Kind, transform.position, transform.position + off, speedMultiplier);
                }
            if (ScoreManager.Instance != null)
                ScoreManager.Instance.Announce($"¡El jefe se divide! Le quedan {bossSegmentsLeft}");
            Debug.Log($"[Espectros] Jefe: se divide, le quedan {bossSegmentsLeft} segmentos");
            SetState(GhostState.Fleeing);
        }

        // ---------- Muerte: se encoge, cae como una gota y deja un charco que se adapta a la mesh ----------

        public void Die()
        {
            if (!IsAlive) return;
            State = GhostState.Dying;
            if (finder != null) finder.Release(spot, this);
            col.enabled = false;
            Play(Type.dieSound, SfxLibrary.GhostDie);
            if (ambient != null) ambient.Stop();
            PlayAnim("dissolve");
            Debug.Log($"[Espectros] Fantasma {Type.displayName} eliminado");
            StartCoroutine(DieRoutine());
        }

        IEnumerator DieRoutine()
        {
            Vector3 startScale = transform.localScale;
            for (float t = 0f; t < 0.4f; t += Time.deltaTime)
            {
                transform.localScale = Vector3.Lerp(startScale, startScale * 0.2f, t / 0.4f);
                ApplyColor(1f - t / 0.4f);
                yield return null;
            }

            // Si ha muerto dentro de una pared o un mueble, sale primero hacia la jugadora
            // (desde dentro de la geometría los rayos no chocan con la mesh y no habría charco)
            int mask = Layers.SceneMeshMask;
            for (int i = 0; i < 20 && Physics.CheckSphere(transform.position, 0.04f, Layers.OccluderMask, QueryTriggerInteraction.Ignore); i++)
                transform.position = Vector3.MoveTowards(transform.position, PlayerHead.Position, 0.05f);

            // Cae como una gota hasta tocar la mesh
            float v = 0f, fallen = 0f;
            RaycastHit hit = default;
            bool landed = false;
            while (fallen < 4f)
            {
                v += 9.81f * Time.deltaTime;
                float step = v * Time.deltaTime;
                if (Physics.Raycast(transform.position, Vector3.down, out hit, step + 0.02f, mask, QueryTriggerInteraction.Ignore))
                {
                    landed = true;
                    break;
                }
                transform.position += Vector3.down * step;
                fallen += step;
                yield return null;
            }

            // Si no ha encontrado suelo (agujero en el escaneo), busca la mesh más cercana por debajo con una esfera
            if (!landed)
                landed = Physics.SphereCast(transform.position + Vector3.up * 0.3f, 0.25f, Vector3.down, out hit, 4f, mask, QueryTriggerInteraction.Ignore);

            if (landed && SurfaceLiquid.Instance != null)
            {
                var puddle = SurfaceLiquid.Instance.Spawn(hit.point, hit.normal, CurrentColor, settings.puddleRadius * (IsBoss ? 2.2f : 1f));
                if (puddle == null) Debug.LogWarning($"[Espectros] No se pudo crear el charco en {hit.point} (sobre {hit.collider.name})");
            }
            else Debug.LogWarning($"[Espectros] El fantasma no ha encontrado la mesh debajo en {transform.position}: sin charco");

            if (IsBoss && ScoreManager.Instance != null)
            {
                ScoreManager.Instance.Add(Type.bossBonus);
                ScoreManager.Instance.Announce("¡Has vencido al jefe!");
            }
            Died?.Invoke(this);
            Destroy(gameObject);
        }

        // ---------- Aspecto ----------

        void UpdateVisuals()
        {
            // Siempre mira a la jugadora
            Vector3 toHead = PlayerHead.Position - transform.position;
            toHead.y = 0f;
            if (toHead.sqrMagnitude > 0.001f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(toHead), 5f * Time.deltaTime);

            if (visual != null)
            {
                visual.localPosition = visualBasePos + Vector3.up * Mathf.Sin((Time.time + bobPhase) * (Kind.zigzagAmplitude > 0f ? 4f : 2f)) * 0.03f;
                // El pícaro se balancea de lado a lado
                visual.localRotation = Kind.zigzagAmplitude > 0f
                    ? Quaternion.Euler(0f, 0f, Mathf.Sin((Time.time + bobPhase) * 6f) * 15f)
                    : Quaternion.identity;
            }

            // El invisible solo se ve si está revelado (o en modo depuración)
            bool silhouette = Time.time < silhouetteUntil;
            if (silhouette != silhouetteShown) RefreshMaterials();
            bool visible = Weakness != GhostWeakness.PaintThenFlashlight || IsRevealed || settings.debugMode || silhouette;
            foreach (var r in renderers) if (r != null) r.enabled = visible;

            UpdatePaint();
            if (flashTimer > 0f) flashTimer -= Time.deltaTime;
            // El invisible, cuando está revelado, se ve más claro y con más brillo para distinguirlo bien
            bool revealedInvisible = Weakness == GhostWeakness.PaintThenFlashlight && IsRevealed;
            float white = flashTimer > 0f || litThisFrame ? 0.6f : 0f;
            if (revealedInvisible) white = Mathf.Max(white, settings.revealedBrightness);
            if (tintMaterial != null)
                mpb.SetFloat(IntensityId, revealedInvisible ? settings.revealedGlow : tintMaterial.GetFloat(IntensityId));
            ApplyColor(white);

            if (debugLabel != null)
            {
                debugLabel.gameObject.SetActive(settings.debugMode);
                if (settings.debugMode) debugLabel.text = $"{State}\n{Health:0.0}";
            }
        }

        void ApplyColor(float whiteFlash)
        {
            if (Type == null) return;
            Color c = Color.Lerp(CurrentColor, Color.white, whiteFlash);
            mpb.SetColor(ColorId, c);
            mpb.SetColor(BaseColorId, c);
            foreach (var r in renderers) if (r != null) r.SetPropertyBlock(mpb);
        }

        void PlayAnim(string state)
        {
            if (animator == null || animator.runtimeAnimatorController == null) return;
            int hash = Animator.StringToHash(state);
            if (animator.HasState(0, hash)) animator.CrossFade(hash, 0.1f, 0);
        }

        void Play(AudioClip clip, AudioClip fallback = null)
        {
            if (clip == null) clip = fallback;
            if (clip == null) return;
            float vol = settings != null ? settings.effectsVolume : 1f;
            if (audioSource != null) audioSource.PlayOneShot(clip, vol);
            else if (AudioManager.Instance != null) AudioManager.Instance.PlayAt(clip, transform.position);
        }

        // Lamento en bucle con sonido espacial: se oye de dónde viene aunque esté escondido detrás de un mueble
        void StartAmbient()
        {
            if (ambient == null)
            {
                ambient = AudioManager.Make3D(gameObject.AddComponent<AudioSource>());
                ambient.loop = true;
                ambient.maxDistance = 6f;
            }
            ambient.clip = SfxLibrary.GhostMoan;
            ambient.volume = settings.ghostAmbientVolume;
            // Cada tipo con un tono distinto (el travieso, más agudo)
            ambient.pitch = (Weakness == GhostWeakness.Ball ? 1.5f : 1f) * UnityEngine.Random.Range(0.9f, 1.1f);
            ambient.time = UnityEngine.Random.Range(0f, ambient.clip.length * 0.9f);
            ambient.Play();
        }

        // ---------- Silueta del sonar (se ve a través de los muebles) ----------

        public void ShowSilhouette(float seconds, Material mat)
        {
            if (mat == null) return;
            silhouetteMaterial = mat;
            silhouetteUntil = Time.time + seconds;
            RefreshMaterials();
        }

        // Materiales del modelo + capa de color del tipo + silueta (si el sonar está activo)
        void RefreshMaterials()
        {
            silhouetteShown = Time.time < silhouetteUntil && silhouetteMaterial != null;
            paintShown = paintCount > 0 && paintMaterial != null;
            for (int i = 0; i < renderers.Length; i++)
            {
                var r = renderers[i];
                if (r == null) continue;
                var mats = new List<Material>(baseMaterials[i]);
                if (tintMaterial != null) mats.Add(tintMaterial);
                if (silhouetteShown) mats.Add(silhouetteMaterial);
                if (paintShown) mats.Add(paintMaterial);
                r.sharedMaterials = mats.ToArray();
            }
        }

        void CreateDebugLabel()
        {
            var go = new GameObject("DebugLabel");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = Vector3.up * 0.32f;
            var tmp = go.AddComponent<TextMeshPro>();
            tmp.fontSize = 0.6f;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.rectTransform.sizeDelta = new Vector2(0.6f, 0.2f);
            tmp.color = Color.yellow;
            debugLabel = tmp;
            go.AddComponent<FaceCamera>();
            go.SetActive(false);
        }
    }
}
