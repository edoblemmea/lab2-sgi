using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Hands;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Espectros
{
    // Menú de muñeca mínimo (fase 2): al girar la mano izquierda y mirarse la cara interna de la muñeca
    // aparece un panel anclado a la muñeca con 3 botones: reiniciar ronda, dificultad y modo depuración.
    // Los botones se pulsan tocándolos con la punta del índice derecho.
    // En el editor: teclas 1 (reiniciar), 2 (dificultad), 3 (depuración) y M (abrir/cerrar).
    public class WristMenu : MonoBehaviour
    {
        [SerializeField] HandTracker tracker;
        HandGestureRouter router;
        [Tooltip("Raíz del panel (Canvas en espacio de mundo)")]
        [SerializeField] GameObject panel;
        [SerializeField] Button restartButton;
        [SerializeField] Button difficultyButton;
        [SerializeField] Button debugButton;
        [SerializeField] Button ammoButton;
        [SerializeField] TMP_Text ammoLabel;
        [SerializeField] TMP_Text difficultyLabel;
        [SerializeField] TMP_Text debugLabel;
        [Tooltip("Distancia del panel a la muñeca, hacia la cara interna (m)")]
        [SerializeField] float offsetFromWrist = 0.07f;
        [Tooltip("Distancia del dedo al panel para pulsar (m)")]
        [SerializeField] float pressDepth = 0.015f;

        GameSettings settings;
        float gestureTime, closeTime, lastPress;
        bool open, forcedOpen;
        Button[] buttons;

        public event System.Action Opened;
        public static bool IsOpen { get; private set; }

        void Start()
        {
            settings = GameSettings.Instance;
            if (tracker == null) tracker = FindAnyObjectByType<HandTracker>();
            router = FindAnyObjectByType<HandGestureRouter>();
            if (restartButton != null) restartButton.onClick.AddListener(OnRestart);
            if (difficultyButton != null) difficultyButton.onClick.AddListener(OnDifficulty);
            if (debugButton != null) debugButton.onClick.AddListener(OnDebug);
            if (ammoButton != null) ammoButton.onClick.AddListener(OnAmmo);
            buttons = new[] { ammoButton, restartButton, difficultyButton, debugButton };
            settings.Changed += RefreshLabels;
            ApplyStyle();
            RefreshLabels();
            SetOpen(false);
        }

        // Aspecto del menú (se aplica al arrancar, así no hace falta volver a montar la escena):
        // fondo oscuro morado con borde verde ectoplasma y botones oscuros que se iluminan en verde al tocarlos
        static readonly Color Ecto = new Color(0.55f, 1f, 0.6f, 1f);
        void ApplyStyle()
        {
            if (panel == null) return;
            var bg = panel.transform.Find("Background");
            if (bg != null && bg.TryGetComponent<Image>(out var bgImg))
            {
                bgImg.color = new Color(0.07f, 0.045f, 0.12f, 0.94f);
                if (!bg.TryGetComponent<Outline>(out var o)) o = bg.gameObject.AddComponent<Outline>();
                o.effectColor = new Color(Ecto.r, Ecto.g, Ecto.b, 0.85f);
                o.effectDistance = new Vector2(2.5f, -2.5f);
            }
            var title = panel.transform.Find("Title");
            if (title != null && title.TryGetComponent<TMP_Text>(out var tt))
            {
                tt.text = "CAZA DE FANTASMAS";
                tt.color = Ecto;
                tt.characterSpacing = 2f;
                // El nombre es más largo que antes: que se encoja si no cabe
                if (!tt.enableAutoSizing) { tt.fontSizeMax = tt.fontSize; tt.fontSizeMin = tt.fontSize * 0.4f; tt.enableAutoSizing = true; }
            }
            foreach (var b in new[] { ammoButton, restartButton, difficultyButton, debugButton })
            {
                if (b == null) continue;
                if (b.targetGraphic is Image img) img.color = Color.white; // el color lo pone el ColorBlock
                var c = b.colors;
                c.normalColor = new Color(0.17f, 0.12f, 0.27f, 1f);
                c.highlightedColor = new Color(0.26f, 0.5f, 0.32f, 1f);
                c.selectedColor = c.normalColor;
                c.pressedColor = Ecto;
                c.colorMultiplier = 1f;
                c.fadeDuration = 0.08f;
                b.colors = c;
                if (!b.TryGetComponent<Outline>(out var o)) o = b.gameObject.AddComponent<Outline>();
                o.effectColor = new Color(Ecto.r, Ecto.g, Ecto.b, 0.35f);
                o.effectDistance = new Vector2(1.5f, -1.5f);
                var label = b.GetComponentInChildren<TMP_Text>();
                if (label != null) label.color = new Color(0.93f, 0.95f, 1f, 1f);
            }
        }

        void OnDestroy()
        {
            if (settings != null) settings.Changed -= RefreshLabels;
        }

        void OnRestart() { if (GameManager.Instance != null) GameManager.Instance.RestartRound(); }
        void OnDifficulty() => settings.CycleDifficulty();
        void OnDebug() => settings.ToggleDebugMode();
        // El antiguo botón «Lanzar: Pelota/Pintura» (la pintura ahora va con las dos manos) borra los charcos y manchas
        void OnAmmo()
        {
            if (SurfaceLiquid.Instance != null) SurfaceLiquid.Instance.ClearAll();
            Debug.Log("[Espectros] Menú: manchas borradas");
        }

        void RefreshLabels()
        {
            string[] names = { "Fácil", "Normal", "Difícil" };
            if (difficultyLabel != null) difficultyLabel.text = $"Dificultad: <color=#8dff9a>{names[(int)settings.difficulty]}</color>";
            if (debugLabel != null) debugLabel.text = "Depuración: " + (settings.debugMode ? "<color=#8dff9a>ON</color>" : "<color=#8a84a8>OFF</color>");
            if (ammoLabel != null) ammoLabel.text = "Borrar manchas";
        }

        void Update()
        {
            HandleKeys();
            if (panel == null) return;

            bool gesture = DetectGesture(out Pose wrist, out Vector3 palmNormal);
            if (gesture)
            {
                gestureTime += Time.deltaTime;
                closeTime = 0f;
                if (!open && gestureTime >= settings.wristMenuHoldTime) SetOpen(true);
            }
            else
            {
                gestureTime = 0f;
                closeTime += Time.deltaTime;
                if (open && !forcedOpen && closeTime >= 0.3f) SetOpen(false);
            }

            if (!open) return;

            // Colocar el panel encima de la cara interna de la muñeca, mirando a la cabeza, con suavizado
            Vector3 head = PlayerHead.Position;
            Vector3 target;
            if (tracker != null && tracker.IsTracked(HandSide.Left))
                target = wrist.position + palmNormal * offsetFromWrist;
            else
                target = head + PlayerHead.Forward * 0.45f - Vector3.up * 0.2f; // editor o mano perdida
            Quaternion rot = Quaternion.LookRotation(target - head, Vector3.up);
            float k = 1f - Mathf.Exp(-15f * Time.deltaTime);
            panel.transform.position = Vector3.Lerp(panel.transform.position, target, k);
            panel.transform.rotation = Quaternion.Slerp(panel.transform.rotation, rot, k);

            HandlePoke();
        }

        // Palma izquierda hacia la cara (producto escalar > umbral) y mano casi quieta
        bool DetectGesture(out Pose wrist, out Vector3 palmNormal)
        {
            wrist = default;
            palmNormal = Vector3.up;
            if (tracker == null || !tracker.IsTracked(HandSide.Left)) return false;
            if (!tracker.TryGetJointPose(HandSide.Left, XRHandJointID.Wrist, out wrist)) return false;
            palmNormal = tracker.PalmNormal(HandSide.Left);
            Vector3 toHead = (PlayerHead.Position - wrist.position).normalized;
            bool facing = Vector3.Dot(palmNormal, toHead) > (open ? settings.wristMenuOpenDot - 0.15f : settings.wristMenuOpenDot);
            bool still = tracker.PalmVelocity(HandSide.Left).magnitude < settings.wristMenuMaxHandSpeed || open;
            // Solo con la mano abierta y sin nada agarrado: al cerrar la mano para coger la pelota no se abre (y se cierra)
            bool holdingBall = BallPickups.Instance != null && BallPickups.Instance.IsHolding(HandSide.Left);
            bool handOpen = !holdingBall && (router == null
                || (!router.IsHolding(HandSide.Left) && router.GripDistance(HandSide.Left) > settings.fistOpenDistance));
            return facing && still && handOpen;
        }

        // Pulsar con la punta del índice derecho
        void HandlePoke()
        {
            if (tracker == null || Time.time - lastPress < 0.5f) return;
            if (!tracker.TryGetJointPose(HandSide.Right, XRHandJointID.IndexTip, out Pose tip)) return;

            foreach (var b in buttons)
            {
                if (b == null) continue;
                var rt = (RectTransform)b.transform;
                Vector3 local = rt.InverseTransformPoint(tip.position);
                float depth = Mathf.Abs(Vector3.Dot(tip.position - rt.position, rt.forward));
                if (rt.rect.Contains(new Vector2(local.x, local.y)) && depth < pressDepth)
                {
                    lastPress = Time.time;
                    b.onClick.Invoke();
                    b.Select();
                    break;
                }
            }
        }

        void HandleKeys()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb == null) return;
            if (kb.digit1Key.wasPressedThisFrame) OnRestart();
            if (kb.digit2Key.wasPressedThisFrame) OnDifficulty();
            if (kb.digit3Key.wasPressedThisFrame) OnDebug();
            if (kb.digit4Key.wasPressedThisFrame) OnAmmo();
            if (kb.mKey.wasPressedThisFrame) { forcedOpen = !open; SetOpen(!open); }
#endif
        }

        void SetOpen(bool value)
        {
            if (value && !open) Opened?.Invoke();
            open = value;
            IsOpen = value;
            if (!value) forcedOpen = false;
            if (panel != null) panel.SetActive(value);
        }
    }
}
