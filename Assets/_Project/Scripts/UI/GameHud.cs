using TMPro;
using UnityEngine;

namespace Espectros
{
    // Texto delante de la cámara con la ronda, el tiempo, las vidas, los fantasmas, la batería, las pelotas,
    // las estrellas, los puntos y el sonar, y un mensaje grande para los cambios de estado
    // (ronda nueva, furia, carambola, estrella...).
    public class GameHud : MonoBehaviour
    {
        [SerializeField] TMP_Text statusText;
        [SerializeField] TMP_Text messageText;
        [SerializeField] Flashlight flashlight;
        [Tooltip("Mira en el centro de la vista: adonde van la pelota y la pintura")]
        [SerializeField] TMP_Text crosshair;

        GameManager gm;
        GhostSpawner spawner;
        PlayerHealth health;
        float messageUntil;

        void Start()
        {
            gm = GameManager.Instance;
            spawner = GhostSpawner.Instance;
            health = PlayerHealth.Instance;
            if (flashlight == null) flashlight = FindAnyObjectByType<Flashlight>();
            if (gm != null) gm.StateChanged += OnStateChanged;
            if (ScoreManager.Instance != null) ScoreManager.Instance.Announcement += ShowShort;
            if (StarSpawner.Instance != null) StarSpawner.Instance.Rewarded += ShowShort;
            if (messageText != null) messageText.text = "";
        }

        void OnDestroy()
        {
            if (gm != null) gm.StateChanged -= OnStateChanged;
            if (ScoreManager.Instance != null) ScoreManager.Instance.Announcement -= ShowShort;
            if (StarSpawner.Instance != null) StarSpawner.Instance.Rewarded -= ShowShort;
        }

        void OnStateChanged(GameState s)
        {
            string msg = s switch
            {
                GameState.Title => "Caza de\nfantasmas",
                GameState.RoundIntro => $"Ronda {gm.RoundIndex + 1}",
                GameState.Enraged => "¡FURIA!",
                GameState.RoundWon => "¡Ronda superada!",
                GameState.PrizeHunt => "¡Busca el premio\nescondido!",
                GameState.GameOver => "Game over",
                GameState.Victory => "¡Victoria!",
                _ => null,
            };
            bool persistent = s == GameState.Title || s == GameState.GameOver || s == GameState.Victory;
            if (msg == null)
            {
                // Al salir de una pantalla (inicio o final) se quita su título
                if (messageUntil == float.MaxValue && messageText != null) { messageText.text = ""; messageUntil = 0f; }
                return;
            }
            Show(msg, persistent ? float.MaxValue : s == GameState.PrizeHunt ? 3.5f : 2.5f);
        }

        int Score => ScoreManager.Instance != null ? ScoreManager.Instance.Score : 0;

        void ShowShort(string msg) => Show(msg, 2f);

        void Show(string msg, float seconds)
        {
            if (messageText == null) return;
            messageText.text = msg;
            messageUntil = seconds == float.MaxValue ? float.MaxValue : Time.time + seconds;
        }

        void Update()
        {
            if (messageText != null && Time.time > messageUntil) messageText.text = "";
            if (crosshair != null)
            {
                var s = GameSettings.Instance;
                bool show = s.showCrosshair && (s.throwMode == ThrowMode.Motion || s.throwMode == ThrowMode.Pickup) && gm != null && (gm.IsPlaying || gm.State == GameState.Tutorial);
                crosshair.gameObject.SetActive(show);
                if (show) crosshair.color = new Color(1f, 0.6f, 0.25f, 0.9f);
            }
            if (statusText == null || gm == null) return;

            if (gm.State == GameState.Tutorial)
            {
                statusText.text = Panel($"<color={Accent}>TUTORIAL</color>");
                return;
            }
            if (ScreenText(out string screen))
            {
                statusText.text = screen;
                return;
            }

            int t = Mathf.CeilToInt(Mathf.Max(0f, gm.TimeLeft));
            string time = gm.IsEnraged ? "<color=#ff4a5a>¡FURIA!</color>"
                        : t <= 0 && !GameSettings.Instance.EnrageEnabled ? $"<color={Label}>SIN LÍMITE</color>"
                        : t <= 10 ? $"<color=#ff6a5a>{t / 60}:{t % 60:00}</color>"
                        : $"{t / 60}:{t % 60:00}";
            string hearts = health != null
                ? $"<color={Label}>VIDAS</color> <color=#ff6b8a>{Mathf.Max(0, health.Hearts)}</color><color={Label}>/{health.MaxHearts}</color>" : "";
            int ghosts = spawner != null ? spawner.RemainingCount : 0;
            float bat = flashlight != null ? flashlight.BatteryFraction : 0f;
            int balls = BallThrower.Instance != null ? BallThrower.Instance.Balls : 0;
            var pickups = BallPickups.Instance;
            bool pickupMode = GameSettings.Instance.throwMode == ThrowMode.Pickup && pickups != null;
            var sonar = Sonar.Instance;
            string sonarText = sonar == null ? "-" : sonar.IsReady ? "<color=#6fe6ff>LISTO</color>" : $"{sonar.CooldownLeft:0}s";
            string ballText = pickupMode
                ? (pickups.IsHoldingAny ? $"<color=#ffb060>{HeldName(pickups).ToUpper()}</color>" : Item("PELOTAS", pickups.OnFurniture.ToString()))
                : Item("PELOTAS", balls.ToString());

            // Línea principal grande y debajo una más pequeña con el resto, sobre un fondo oscuro translúcido
            string top = $"<color={Accent}>RONDA {gm.RoundIndex + 1}/{gm.RoundCount}</color>{Sep}{time}{Sep}{hearts}{Sep}<color=#ffd86b>{Score}</color> <color={Label}>PTS</color>";
            string bottom = $"<size=72%>{Item("FANTASMAS", ghosts.ToString())}{Sep}<color={Label}>LINTERNA</color> {Bar(bat)}{Sep}{ballText}" +
                            $"{Sep}{Item("ESTRELLAS", StarWallet.Stars.ToString())}{Sep}<color={Label}>SONAR</color> {sonarText}</size>";
            statusText.text = Panel(top) + "\n" + Panel(bottom);
        }

        // ---- Pantallas de inicio, final y búsqueda del premio (debajo del título grande de messageText) ----

        bool ScreenText(out string text)
        {
            text = null;
            string clap = gm.AcceptsStartGesture
                ? $"Da una <color={Accent}>PALMADA</color> para {(gm.State == GameState.Title ? "empezar" : "jugar otra vez")}"
                : $"<color={Label}>...</color>";
            switch (gm.State)
            {
                case GameState.WaitingScene:
                    text = Panel($"<color={Label}>Cargando la habitación...</color>");
                    return true;

                case GameState.Title:
                    text = Panel($"<size=72%><color={Label}>Los fantasmas se esconden en tu habitación. Encuéntralos y elimínalos con las manos.</color></size>")
                         + "\n" + Panel(clap);
                    return true;

                case GameState.GameOver:
                case GameState.Victory:
                    int d = Mathf.RoundToInt(gm.GameDuration);
                    string stats = $"<color=#ffd86b>{Score}</color> <color={Label}>PTS</color>{Sep}{Item("RONDAS", $"{gm.RoundsCleared}/{gm.RoundCount}")}" +
                                   $"{Sep}{Item("ESTRELLAS", StarWallet.Stars.ToString())}{Sep}{Item("TIEMPO", $"{d / 60}:{d % 60:00}")}";
                    text = Panel(stats) + "\n" + Panel(clap);
                    return true;

                case GameState.PrizeHunt:
                    int t = Mathf.FloorToInt(gm.StateTime);
                    string line = $"<color={Accent}>¡BUSCA EL PREMIO!</color>{Sep}{t / 60}:{t % 60:00}{Sep}<color={Label}>Escucha: suena donde está</color>";
                    var prize = StarSpawner.Instance != null ? StarSpawner.Instance.Prize : null;
                    string hint = "";
                    if (prize != null && gm.StateTime >= GameSettings.Instance.prizeHintTime)
                        hint = "\n" + Panel($"<size=72%>{Item("PISTA", PrizeHint(prize.transform.position))}</size>");
                    text = Panel(line) + hint;
                    return true;
            }
            return false;
        }

        // Hacia dónde está el premio respecto a la cabeza y a qué distancia
        static string PrizeHint(Vector3 p)
        {
            Vector3 to = Vector3.ProjectOnPlane(p - PlayerHead.Position, Vector3.up);
            Vector3 fwd = Vector3.ProjectOnPlane(PlayerHead.Forward, Vector3.up);
            float angle = Vector3.SignedAngle(fwd, to, Vector3.up);
            string dir = Mathf.Abs(angle) < 35f ? "delante de ti" : Mathf.Abs(angle) > 130f ? "detrás de ti"
                       : angle > 0f ? "a tu derecha" : "a tu izquierda";
            string height = p.y < PlayerHead.Position.y - 1.1f ? ", cerca del suelo" : "";
            return $"está {dir}{height}, a {to.magnitude:0.0} m";
        }

        // ---- Estilo del marcador ----
        const string Accent = "#8dff9a";   // verde ectoplasma
        const string Label = "#a9a3c9";    // lila apagado para las etiquetas
        const string Sep = "<color=#6b6488>   ·   </color>";

        static string Panel(string text) => $"<mark=#0c0816b8 padding=\"24,24,8,8\">{text}</mark>";
        static string Item(string label, string value) => $"<color={Label}>{label}</color> {value}";

        // Barra de batería con 10 rayitas: verde, amarilla o roja según lo que quede
        static string Bar(float f)
        {
            int n = Mathf.Clamp(Mathf.RoundToInt(f * 10f), 0, 10);
            string c = f > 0.5f ? "#8dff9a" : f > 0.2f ? "#ffd86b" : "#ff5a5a";
            return $"<color={c}>{new string('|', n)}</color><color=#3d3854>{new string('|', 10 - n)}</color>";
        }

        static string HeldName(BallPickups p)
        {
            foreach (var side in new[] { HandSide.Left, HandSide.Right })
                if (p.IsHolding(side))
                    switch (p.HeldKind(side))
                    {
                        case PickupKind.BigBall: return "Pelota grande";
                        case PickupKind.Bucket: return "Cubo de pintura";
                    }
            return "Pelota";
        }
    }
}
