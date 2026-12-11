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
                GameState.RoundIntro => $"Ronda {gm.RoundIndex + 1}",
                GameState.Enraged => "¡FURIA!",
                GameState.RoundWon => "¡Ronda superada!",
                GameState.GameOver => $"GAME OVER\n<size=50%>{Score} puntos</size>",
                GameState.Victory => $"¡Victoria!\n<size=50%>{Score} puntos</size>",
                _ => null,
            };
            if (msg == null) return;
            Show(msg, s == GameState.GameOver || s == GameState.Victory ? float.MaxValue : 2.5f);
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
                statusText.text = "Tutorial";
                return;
            }

            int t = Mathf.CeilToInt(Mathf.Max(0f, gm.TimeLeft));
            string time = gm.IsEnraged ? "<color=#ff4040>FURIA</color>"
                        : t <= 0 && !GameSettings.Instance.EnrageEnabled ? "Sin límite"
                        : $"{t / 60}:{t % 60:00}";
            string hearts = health != null ? $"<color=#ff5060>Vidas: {Mathf.Max(0, health.Hearts)}</color>" : "";
            int ghosts = spawner != null ? spawner.RemainingCount : 0;
            string battery = flashlight != null ? $"{flashlight.BatteryFraction * 100f:0}%" : "-";
            int balls = BallThrower.Instance != null ? BallThrower.Instance.Balls : 0;
            var pickups = BallPickups.Instance;
            bool pickupMode = GameSettings.Instance.throwMode == ThrowMode.Pickup && pickups != null;
            var sonar = Sonar.Instance;
            string sonarText = sonar == null ? "-" : sonar.IsReady ? "<color=#60e0ff>listo</color>" : $"{sonar.CooldownLeft:0}s";

            statusText.text = $"Ronda {gm.RoundIndex + 1}/{gm.RoundCount}   {time}   {hearts}   Puntos: {Score}\n" +
                              $"Fantasmas: {ghosts}   Linterna: {battery}   " +
                              (pickupMode ? (pickups.IsHoldingAny ? $"<color=#ffb060>{HeldName(pickups)} en la mano</color>" : $"Pelotas: {pickups.OnFurniture}")
                                          : $"Pelotas: {balls}") +
                              $"   Estrellas: {StarWallet.Stars}   Sonar: {sonarText}";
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
