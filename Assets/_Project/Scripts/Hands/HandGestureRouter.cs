using System;
using TMPro;
using UnityEngine;
using UnityEngine.XR.Hands;

namespace Espectros
{
    public enum ThrowKind { Fist, Pinch }

    // Recibe los gestos estáticos (HandShapeDetector) y los convierte en comandos del juego.
    // El lanzamiento y la palmada se calculan aquí con la velocidad de la palma de HandTracker.
    // El parámetro int de los métodos públicos es la mano: 0 = izquierda, 1 = derecha
    // (los UnityEvent del inspector no admiten enums).
    // TODO: mover los umbrales a GameSettings cuando exista.
    public class HandGestureRouter : MonoBehaviour
    {
        [SerializeField] HandTracker tracker;

        [Header("Lanzamiento")]
        // La velocidad mínima del lanzamiento está en GameSettings (Throw Min Speed)
        [Tooltip("Segundos tras soltar el puño o el pellizco en los que se acepta el lanzamiento")]
        [SerializeField] float throwWindow = 0.25f;

        [Header("Palmada")]
        [SerializeField] float clapDistance = 0.09f;
        [Tooltip("Velocidad mínima (m/s) a la que se acercan las palmas")]
        [SerializeField] float clapMinClosingSpeed = 0.8f;
        [SerializeField] float clapCooldown = 1f;

        [Header("Depuración (opcional)")]
        [SerializeField] TMP_Text debugText;

        public event Action<bool> FlashlightGesture;                        // palma derecha hacia delante
        public event Action<HandSide, ThrowKind, Vector3, Vector3> Thrown;  // mano, tipo, origen, velocidad
        public event Action Clapped;

        public bool FlashlightActive { get; private set; }
        // La linterna no se enciende justo después de lanzar pintura con las dos manos (la palma derecha
        // también mira hacia delante al empujar): hay que bajar la mano y volver a hacer el gesto
        public bool FlashlightBlockedByPaint { get; private set; }
        float paintBlockMinUntil;

        readonly bool[] holding = new bool[2];
        readonly ThrowKind[] holdKind = new ThrowKind[2];
        readonly float[] holdStart = new float[2];
        readonly float[] releaseDeadline = { -1f, -1f };
        readonly bool[] detectorFist = new bool[2];   // puño según la forma de XR Hands
        readonly bool[] gripClosed = new bool[2];     // puño según la distancia de los dedos a la palma
        readonly bool[] wasTracked = new bool[2];
        readonly float[] gripDistance = new float[2];
        readonly float[] closedTime = new float[2];     // tiempo seguido con la mano cerrada
        readonly bool[] needOpen = new bool[2];         // tras lanzar, hay que abrir la mano antes de volver a agarrar

        // Qué tiene en la mano (para mostrar la pelota o la pintura en la mano)
        public bool IsHolding(HandSide side) => holding[(int)side];
        public ThrowKind HeldKind(HandSide side) => holdKind[(int)side];
        static ThrowKind AmmoKind => GameSettings.Instance.throwAmmo == ThrowAmmo.Ball ? ThrowKind.Fist : ThrowKind.Pinch;

        // Pellizco del sistema (Meta Hand Tracking Aim): fuerza de cada dedo con el pulgar
        readonly float[] sysPinchIndex = new float[2];
        readonly float[] sysPinchMiddle = new float[2];
        public float SystemPinchIndex(HandSide side) => sysPinchIndex[(int)side];
        public float SystemPinchMiddle(HandSide side) => sysPinchMiddle[(int)side];

        // Para la vista de depuración
        public float GripDistance(HandSide side) => gripDistance[(int)side];
        public bool IsHoldingFist(HandSide side) => holding[(int)side] && holdKind[(int)side] == ThrowKind.Fist;
        public bool IsHoldingPinch(HandSide side) => holding[(int)side] && holdKind[(int)side] == ThrowKind.Pinch;
        float lastClapTime = -10f;

        // Historial corto de cada palma (posición y velocidad): el lanzamiento usa la velocidad máxima reciente
        // y la dirección del recorrido, no los valores del instante en que se abre la mano (ya está frenando)
        const int HistorySize = 40;
        readonly Vector3[,] velHistory = new Vector3[2, HistorySize];
        readonly Vector3[,] posHistory = new Vector3[2, HistorySize];
        readonly float[,] histTime = new float[2, HistorySize];
        readonly int[] histNext = new int[2];

        static readonly XRHandJointID[] Tips =
            { XRHandJointID.IndexTip, XRHandJointID.MiddleTip, XRHandJointID.RingTip, XRHandJointID.LittleTip };

        void Record(int h)
        {
            var side = (HandSide)h;
            int i = histNext[h];
            velHistory[h, i] = RelVelocity(side);
            posHistory[h, i] = tracker.PalmPose(side).position;
            histTime[h, i] = Time.time;
            histNext[h] = (i + 1) % HistorySize;
        }

        Vector3 PeakVelocity(int h, float window)
        {
            Vector3 best = Vector3.zero;
            for (int i = 0; i < HistorySize; i++)
            {
                if (Time.time - histTime[h, i] > window) continue;
                if (velHistory[h, i].sqrMagnitude > best.sqrMagnitude) best = velHistory[h, i];
            }
            return best;
        }

        // Último punto conocido y dirección del recorrido de la mano en los últimos 'window' segundos
        bool RecentPath(int h, float window, out Vector3 last, out Vector3 dir)
        {
            int newest = (histNext[h] - 1 + HistorySize) % HistorySize;
            last = posHistory[h, newest];
            float tNewest = histTime[h, newest];
            int oldest = newest;
            for (int k = 1; k < HistorySize; k++)
            {
                int i = (newest - k + HistorySize) % HistorySize;
                if (histTime[h, i] <= 0f || tNewest - histTime[h, i] > window) break;
                oldest = i;
            }
            Vector3 d = last - posHistory[h, oldest];
            dir = d.sqrMagnitude > 0.0004f ? d.normalized : Vector3.zero; // menos de 2 cm: no fiable
            return Time.time - tNewest < 0.5f;
        }

        void Awake()
        {
            if (tracker == null) tracker = FindAnyObjectByType<HandTracker>();
        }

        void Start()
        {
            // El texto de los gestos detectados solo se ve en el tutorial (o en depuración), debajo de las instrucciones
            if (debugText != null)
            {
                debugText.text = "";
                debugText.transform.localPosition = new Vector3(0f, -0.34f, 0.6f);
                debugText.fontSize = 0.26f;
                debugText.color = new Color(0.75f, 0.72f, 0.9f, 0.9f);
            }
        }

        // Velocidad de la cabeza (suavizada): se resta a la de las manos para que andar no cuente como lanzar
        Vector3 headVel, lastHeadPos;
        bool hasHeadPos;
        void UpdateHeadVelocity()
        {
            Vector3 p = PlayerHead.Position;
            if (hasHeadPos && Time.deltaTime > 0f)
                headVel = Vector3.Lerp(headVel, (p - lastHeadPos) / Time.deltaTime, 0.3f);
            lastHeadPos = p;
            hasHeadPos = true;
        }
        Vector3 RelVelocity(HandSide side) => tracker.PalmVelocity(side) - headVel;

        void UpdateDebugTextVisibility()
        {
            if (debugText == null) return;
            var gm = GameManager.Instance;
            bool show = GameSettings.Instance.debugMode || (gm != null && gm.State == GameState.Tutorial);
            if (debugText.gameObject.activeSelf != show) debugText.gameObject.SetActive(show);
        }

        // ---- Métodos para los eventos de HandShapeDetector ----

        public void PalmForwardPerformed() { FlashlightActive = true; FlashlightGesture?.Invoke(true); Show("Linterna ON"); }
        public void PalmForwardEnded() { FlashlightActive = false; FlashlightGesture?.Invoke(false); Show("Linterna OFF"); }

        // El puño se detecta de dos formas (la forma de XR Hands y la distancia de los dedos);
        // vale con cualquiera de las dos, así se pierden menos lanzamientos
        public void FistPerformed(int hand) { if (hand is 0 or 1 && !UsingSystemPinch) detectorFist[hand] = true; }
        public void FistEnded(int hand) { if (hand is 0 or 1) detectorFist[hand] = false; }
        // Si los dedos están recogidos (mano medio cerrada) es el gesto de la pelota, aunque el pulgar toque el índice
        public void PinchPerformed(int hand) { }

        bool UsingSystemPinch => GameSettings.Instance.throwMode == ThrowMode.SystemPinch;
        bool UsingMotion => GameSettings.Instance.throwMode == ThrowMode.Motion || GameSettings.Instance.throwMode == ThrowMode.Pickup;

        // En modo Pickup una mano solo lanza si tiene una pelota cogida (la pintura va con las dos manos)
        bool CanMotionThrow(int h)
        {
            if (GameSettings.Instance.throwMode != ThrowMode.Pickup) return true;
            return HoldsPickup(h);
        }

        static bool HoldsPickup(int h) => BallPickups.Instance != null && BallPickups.Instance.IsHolding((HandSide)h);

        // Qué lanza una mano sola: en Pickup siempre la pelota; en los otros modos, lo elegido en el menú
        static ThrowKind SingleHandKind => GameSettings.Instance.throwMode == ThrowMode.Pickup ? ThrowKind.Fist : AmmoKind;

        // ---- Pintura con las dos manos: las dos palmas empujan hacia delante a la vez ----
        float nextTwoHandPaint;

        void UpdateTwoHandPaint(GameSettings s)
        {
            if (s.throwMode != ThrowMode.Pickup || !PaintThrower.Unlocked || Time.time < nextTwoHandPaint) return;
            if (!tracker.IsTracked(HandSide.Left) || !tracker.IsTracked(HandSide.Right)) return;
            if (HoldsPickup(0) || HoldsPickup(1) || WristMenu.IsOpen) return; // con una pelota en la mano, se lanza la pelota

            Vector3 fwd = Vector3.ProjectOnPlane(PlayerHead.Forward, Vector3.up).normalized;
            Vector3 vl = PeakVelocity(0, 0.15f);
            Vector3 vr = PeakVelocity(1, 0.15f);
            bool Push(Vector3 v) => v.magnitude >= s.paintTwoHandSpeed && Vector3.Dot(v.normalized, fwd) >= s.motionForwardDot;
            if (!Push(vl) || !Push(vr)) return;
            // Las dos manos juntas delante (no un brazo cada uno por su lado)
            Vector3 pl = tracker.PalmPose(HandSide.Left).position, pr = tracker.PalmPose(HandSide.Right).position;
            if ((pl - pr).magnitude > 0.6f) return;
            // Empujar de verdad: las dos palmas mirando hacia delante y los brazos estirados delante de la cabeza
            // (si no, coger algo, recolocarse o andar con las manos delante lanzaba pintura sin querer)
            if (Vector3.Dot(tracker.PalmNormal(HandSide.Left), fwd) < s.paintPalmForwardDot
                || Vector3.Dot(tracker.PalmNormal(HandSide.Right), fwd) < s.paintPalmForwardDot) return;
            Vector3 head = PlayerHead.Position;
            if (Vector3.Dot(pl - head, fwd) < s.paintMinReach || Vector3.Dot(pr - head, fwd) < s.paintMinReach) return;

            nextTwoHandPaint = Time.time + s.paintTwoHandCooldown;
            FlashlightBlockedByPaint = true;
            paintBlockMinUntil = Time.time + s.paintFlashlightBlockTime;
            motionArmed[0] = motionArmed[1] = false;
            Thrown?.Invoke(HandSide.Right, ThrowKind.Pinch, (pl + pr) * 0.5f, (vl + vr) * 0.5f);
            Show($"Pintura con las dos manos {(vl.magnitude + vr.magnitude) * 0.5f:0.0} m/s");
        }

        // Modo Motion: se arma al superar la velocidad hacia delante y se lanza en el pico (cuando empieza a frenar)
        readonly bool[] motionArmed = new bool[2];
        readonly float[] motionPeak = new float[2];
        readonly Vector3[] motionPeakVel = new Vector3[2];
        readonly float[] nextMotionThrow = new float[2];
        public bool IsMotionArmed(HandSide side) => motionArmed[(int)side];

        void UpdateMotionThrow(int h, GameSettings s)
        {
            var side = (HandSide)h;
            // Con una pelota cogida siempre se puede lanzar; si no, la linterna (derecha) y el menú (izquierda) mandan
            bool holdsBall = HoldsPickup(h);
            bool allowed = Time.time >= nextMotionThrow[h]
                && CanMotionThrow(h)
                && (holdsBall || !(h == 1 && FlashlightActive))  // la derecha no lanza con la linterna encendida
                && (holdsBall || !(h == 0 && WristMenu.IsOpen)); // la izquierda no lanza con el menú abierto
            Vector3 v = RelVelocity(side);
            float speed = v.magnitude;
            Vector3 fwd = Vector3.ProjectOnPlane(PlayerHead.Forward, Vector3.up).normalized;
            bool forward = speed > 0.01f && Vector3.Dot(v / speed, fwd) >= s.motionForwardDot;

            if (!motionArmed[h])
            {
                if (allowed && forward && speed >= s.motionThrowSpeed)
                {
                    motionArmed[h] = true;
                    motionPeak[h] = speed;
                    motionPeakVel[h] = v;
                }
                return;
            }

            if (speed > motionPeak[h]) { motionPeak[h] = speed; motionPeakVel[h] = v; return; }
            if (speed < motionPeak[h] * 0.85f || !forward)
            {
                // Pasado el pico: lanza (la dirección final la decide el lanzador: hacia la mira)
                motionArmed[h] = false;
                nextMotionThrow[h] = Time.time + s.motionThrowCooldown;
                var kind = SingleHandKind;
                Thrown?.Invoke(side, kind, tracker.PalmPose(side).position, motionPeakVel[h]);
                Show($"Lanzamiento {kind} {side} {motionPeak[h]:0.0} m/s");
            }
        }

        // Lee la fuerza del pellizco del sistema de una mano (0 si no está disponible)
        void ReadSystemPinch(int h)
        {
            sysPinchIndex[h] = sysPinchMiddle[h] = 0f;
            var aim = h == 0 ? MetaAimHand.left : MetaAimHand.right;
            if (aim == null || !aim.added) return;
            var flags = (MetaAimFlags)aim.aimFlags.ReadValue();
            if ((flags & MetaAimFlags.Valid) == 0) return;
            sysPinchIndex[h] = aim.pinchStrengthIndex.ReadValue();
            sysPinchMiddle[h] = aim.pinchStrengthMiddle.ReadValue();
        }
        public void PinchEnded(int hand) { }

        void StartHold(int hand, ThrowKind kind)
        {
            if (hand < 0 || hand > 1) return;
            if (holding[hand] && holdKind[hand] == ThrowKind.Fist && kind == ThrowKind.Pinch) return; // el puño manda
            holding[hand] = true;
            holdKind[hand] = kind;
            holdStart[hand] = Time.time;
            releaseDeadline[hand] = -1f;
            Show(kind + " " + (HandSide)hand);
        }

        void Release(int hand, ThrowKind kind)
        {
            if (hand < 0 || hand > 1 || !holding[hand] || holdKind[hand] != kind) return;
            holding[hand] = false;
            releaseDeadline[hand] = Time.time + throwWindow;
        }

        void Update()
        {
            if (tracker == null) return;
            var s = GameSettings.Instance;
            UpdateHeadVelocity();
            UpdateDebugTextVisibility();
            if (FlashlightBlockedByPaint && !FlashlightActive && Time.time >= paintBlockMinUntil) FlashlightBlockedByPaint = false;

            for (int h = 0; h < 2; h++)
            {
                var side = (HandSide)h;
                bool tracked = tracker.IsTracked(side);
                if (tracked)
                {
                    Record(h);
                    UpdateGrip(h, s);
                    ReadSystemPinch(h);
                }

                if (UsingMotion)
                {
                    if (tracked) UpdateMotionThrow(h, s);
                    else motionArmed[h] = false;
                }
                else if (UsingSystemPinch)
                {
                    // Alternativa: pellizco del sistema (pulgar + índice) con la mano izquierda
                    if (h == 0 && tracked && !WristMenu.IsOpen)
                    {
                        if (!holding[h] && sysPinchIndex[h] >= s.systemPinchGrab) StartHold(h, AmmoKind);
                        else if (holding[h] && sysPinchIndex[h] <= s.systemPinchRelease) Release(h, holdKind[h]);
                    }
                }
                else if (tracked)
                {
                    // AGARRAR Y LANZAR: mano medio cerrada = coge la pelota (o la pintura, según el menú de muñeca)
                    bool closed = detectorFist[h] || gripClosed[h];
                    closedTime[h] = closed ? closedTime[h] + Time.deltaTime : 0f;
                    if (!closed) needOpen[h] = false;

                    if (!holding[h])
                    {
                        // Con el menú de muñeca abierto, la mano izquierda (la que lo sostiene) no agarra
                        bool blockedByMenu = h == 0 && WristMenu.IsOpen;
                        if (closed && !needOpen[h] && !blockedByMenu && closedTime[h] >= s.grabHoldTime)
                            StartHold(h, AmmoKind);
                    }
                    else if (!closed)
                    {
                        Release(h, holdKind[h]); // abre la mano: sale disparada
                    }
                    else
                    {
                        // Si el casco no detecta que se abre: sale al final del movimiento rápido (cuando la mano frena)
                        Vector3 peak = PeakVelocity(h, 0.25f);
                        float now = tracker.PalmVelocity(side).magnitude;
                        if (peak.magnitude >= s.swingReleaseSpeed && now < peak.magnitude * 0.55f)
                        {
                            Release(h, holdKind[h]);
                            needOpen[h] = true;
                        }
                    }
                }

                // Al lanzar rápido el casco a veces pierde la mano: si la perdió con el puño cerrado, cuenta como soltar
                if (!tracked && wasTracked[h] && holding[h])
                {
                    var kind = holdKind[h];
                    Release(h, kind);
                }
                wasTracked[h] = tracked;
            }

            // Lanzamiento: la mano se abre (o se pierde) mientras se mueve rápido
            for (int h = 0; h < 2; h++)
            {
                if (releaseDeadline[h] < 0f) continue;
                var side = (HandSide)h;
                if (Time.time > releaseDeadline[h]) { releaseDeadline[h] = -1f; continue; }

                Vector3 v = PeakVelocity(h, s.throwVelocityWindow + throwWindow);
                if (v.magnitude < s.throwMinSpeed) continue;
                if (!RecentPath(h, s.throwDirectionWindow, out Vector3 origin, out Vector3 dir)) { releaseDeadline[h] = -1f; continue; }

                // Dirección: el recorrido de la mano (más estable que la velocidad de un instante)
                if (dir == Vector3.zero || Vector3.Dot(dir, v.normalized) < 0f) dir = v.normalized;
                releaseDeadline[h] = -1f;
                needOpen[h] = true;
                Thrown?.Invoke(side, holdKind[h], origin, dir * v.magnitude);
                Show($"Lanzamiento {holdKind[h]} {side} {v.magnitude:0.0} m/s");
            }

            UpdateTwoHandPaint(s);
            DetectClap();
        }

        // Puño por distancia media de las puntas de los dedos a la palma, con histéresis
        void UpdateGrip(int h, GameSettings s)
        {
            var side = (HandSide)h;
            Vector3 palm = tracker.PalmPose(side).position;
            float sum = 0f;
            int n = 0;
            foreach (var id in Tips)
            {
                if (!tracker.TryGetJointPose(side, id, out var tip)) continue;
                sum += (tip.position - palm).magnitude;
                n++;
            }
            if (n < 3) return;
            float avg = sum / n;
            gripDistance[h] = avg;
            if (gripClosed[h] && avg > s.fistOpenDistance) gripClosed[h] = false;
            else if (!gripClosed[h] && avg < s.fistCloseDistance) gripClosed[h] = true;
        }

        void DetectClap()
        {
            if (!tracker.IsTracked(HandSide.Left) || !tracker.IsTracked(HandSide.Right)) return;
            if (Time.time - lastClapTime < clapCooldown) return;

            Vector3 delta = tracker.PalmPose(HandSide.Right).position - tracker.PalmPose(HandSide.Left).position;
            if (delta.magnitude > clapDistance) return;

            // Velocidad a la que se acercan las palmas (positiva si se juntan)
            Vector3 rel = tracker.PalmVelocity(HandSide.Right) - tracker.PalmVelocity(HandSide.Left);
            float closing = -Vector3.Dot(rel, delta.normalized);
            if (closing < clapMinClosingSpeed) return;

            lastClapTime = Time.time;
            Clapped?.Invoke();
            Show("Palmada");
        }

        void Show(string msg)
        {
            Debug.Log("[Espectros] Gesto: " + msg);
            if (debugText != null) debugText.text = "<size=75%>GESTO DETECTADO</size>\n" + msg;
        }
    }
}
