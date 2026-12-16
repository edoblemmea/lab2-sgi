using System;
using System.Collections.Generic;
using UnityEngine;

namespace Espectros
{
    public enum GameState { WaitingScene, Tutorial, RoundIntro, Playing, Enraged, RoundWon, GameOver, Victory, Title, PrizeHunt }

    // Rondas, temporizador, corazones y modo furia.
    // WaitingScene -> (Title) -> (Tutorial) -> RoundIntro -> Playing -> (Enraged) -> RoundWon -> ...
    //   -> (PrizeHunt: buscar el premio escondido) -> Victory / GameOver
    // En las pantallas de inicio y final se empieza (o se vuelve a jugar) con una palmada.
    public class GameManager : MonoBehaviour
    {
        public static GameManager Instance { get; private set; }

        [SerializeField] List<RoundConfig> rounds = new List<RoundConfig>();
        [SerializeField] GhostSpawner spawner;
        [SerializeField] PlayerHealth health;

        public GameState State { get; private set; } = GameState.WaitingScene;
        public int RoundIndex { get; private set; }
        public int RoundCount => rounds.Count;
        public float TimeLeft { get; private set; }
        public bool IsEnraged => State == GameState.Enraged;
        public bool IsPlaying => State == GameState.Playing || State == GameState.Enraged;
        public RoundConfig CurrentRound => rounds.Count > 0 ? rounds[Mathf.Clamp(RoundIndex, 0, rounds.Count - 1)] : null;

        public event Action<GameState> StateChanged;

        // Para la pantalla final
        public float GameDuration { get; private set; }
        public int RoundsCleared { get; private set; }
        public float StateTime => stateTimer;
        public bool AcceptsStartGesture => (State == GameState.Title || State == GameState.GameOver || State == GameState.Victory)
                                           && stateTimer >= (settings != null ? settings.screenInputDelay : 1.5f);

        GameSettings settings;
        float stateTimer;

        void Awake() => Instance = this;

        void Start()
        {
            settings = GameSettings.Instance;
            if (spawner == null) spawner = FindAnyObjectByType<GhostSpawner>();
            if (health == null) health = FindAnyObjectByType<PlayerHealth>();
            if (health != null) health.Died += OnPlayerDied;

            int missing = rounds.RemoveAll(r => r == null);
            if (missing > 0)
                Debug.LogError($"[Espectros] GameManager: {missing} rondas vacías en la lista. Vuelve a ejecutar el menú Espectros.");

            // Sin rondas configuradas: una ronda por defecto con el tipo del spawner
            if (rounds.Count == 0 && spawner != null && spawner.DefaultType != null)
            {
                var r = ScriptableObject.CreateInstance<RoundConfig>();
                r.ghosts.Add(new RoundConfig.Entry { type = spawner.DefaultType, count = 3 });
                rounds.Add(r);
            }

            // La palmada empieza la partida en las pantallas de inicio y final (en el editor, la tecla C del sonar)
            router = FindAnyObjectByType<HandGestureRouter>();
            if (router != null) router.Clapped += OnStartGesture;
            if (Sonar.Instance != null) Sonar.Instance.Fired += OnStartGesture;

            if (SceneReady.IsReady) OnSceneReady(); else SceneReady.OnSceneReady += OnSceneReady;
        }

        HandGestureRouter router;

        void OnStartGesture()
        {
            if (!AcceptsStartGesture) return;
            Debug.Log($"[Espectros] Palmada en la pantalla {State}: empieza la partida");
            StartGame();
        }

        // Lo llama StarSpawner al recoger el premio escondido
        public void PrizeFound()
        {
            if (State != GameState.PrizeHunt) return;
            Debug.Log($"[Espectros] Premio encontrado en {stateTimer:0} s");
            if (ScoreManager.Instance != null) ScoreManager.Instance.Add(settings.prizePoints);
            EndGame(GameState.Victory);
        }

        void EndGame(GameState s)
        {
            GameDuration = gameStartTime >= 0f ? Time.time - gameStartTime : 0f;
            RoundsCleared = s == GameState.Victory ? rounds.Count : RoundIndex;
            if (StarSpawner.Instance != null) StarSpawner.Instance.ClearPrize();
            SetState(s);
        }

        void OnDestroy()
        {
            SceneReady.OnSceneReady -= OnSceneReady;
            if (health != null) health.Died -= OnPlayerDied;
            if (router != null) router.Clapped -= OnStartGesture;
            if (Sonar.Instance != null) Sonar.Instance.Fired -= OnStartGesture;
        }

        void OnSceneReady()
        {
            if (settings.showTitleScreen) SetState(GameState.Title);
            else StartGame();
        }

        // ---------- Control (lo usa también el menú de muñeca) ----------

        public void StartGame()
        {
            StarWallet.Reset();
            PaintThrower.ResetUnlock();
            gameStartTime = Time.time;
            if (health != null) health.ResetHearts();
            if (ScoreManager.Instance != null) ScoreManager.Instance.ResetScore();
            if (BallThrower.Instance != null) BallThrower.Instance.ResetBalls();

            // La primera vez, tutorial de los gestos antes de la ronda 1
            var tutorial = TutorialManager.Instance;
            if (tutorial != null && settings.showTutorial && !tutorial.Done)
            {
                spawner.Clear();
                SetState(GameState.Tutorial);
                tutorial.Begin(() => StartRound(0));
                return;
            }
            StartRound(0);
        }

        public void RestartRound()
        {
            if (health != null && health.IsDead) health.ResetHearts();
            StartRound(RoundIndex);
        }

        public void StartRound(int index)
        {
            if (rounds.Count == 0 || spawner == null)
            {
                Debug.LogError("[Espectros] GameManager: faltan rondas o spawner");
                return;
            }
            RoundIndex = Mathf.Clamp(index, 0, rounds.Count - 1);
            spawner.Clear();
            if (StarSpawner.Instance != null) StarSpawner.Instance.ClearPrize();
            if (SurfaceLiquid.Instance != null) SurfaceLiquid.Instance.ClearAll();
            if (BallThrower.Instance != null) BallThrower.Instance.RefillToStart();
            SetState(GameState.RoundIntro);
        }

        // ---------- Bucle ----------

        void Update()
        {
            stateTimer += Time.deltaTime;
            switch (State)
            {
                case GameState.RoundIntro:
                    if (CurrentRound == null || spawner == null) break;
                    if (stateTimer >= settings.roundIntroTime)
                    {
                        TimeLeft = CurrentRound.duration * settings.RoundTimeMultiplier;
                        roundStartTime = Time.time;
                        spawner.StartRound(CurrentRound);
                        SetState(GameState.Playing);
                    }
                    break;

                case GameState.Playing:
                    TimeLeft -= Time.deltaTime;
                    if (CheckRoundWon()) break;
                    if (TimeLeft <= 0f)
                    {
                        TimeLeft = 0f;
                        // En fácil no hay furia: la ronda sigue sin límite de tiempo
                        if (settings.EnrageEnabled) SetState(GameState.Enraged); // +50 % de velocidad y sin esconderse
                    }
                    break;

                case GameState.Enraged:
                    CheckRoundWon();
                    break;

                case GameState.RoundWon:
                    if (stateTimer >= settings.roundWonTime)
                    {
                        if (RoundIndex + 1 < rounds.Count) StartRound(RoundIndex + 1);
                        else EndGame(GameState.Victory);
                    }
                    break;
            }
        }

        float roundStartTime, gameStartTime = -1f;

        bool CheckRoundWon()
        {
            if (spawner.RemainingCount > 0) return false;
            // Duración de cada ronda y de la partida en el log (para ajustar el ritmo con adb logcat)
            Debug.Log($"[Espectros] Ronda {RoundIndex + 1} superada en {Time.time - roundStartTime:0} s " +
                      $"(partida: {(gameStartTime >= 0f ? Time.time - gameStartTime : 0f) / 60f:0.0} min)");
            // Última ronda: para ganar hay que encontrar el premio escondido
            if (RoundIndex == rounds.Count - 1 && settings.finalPrize && StarSpawner.Instance != null && StarSpawner.Instance.SpawnPrize())
            {
                SetState(GameState.PrizeHunt);
                return true;
            }
            SetState(GameState.RoundWon);
            return true;
        }

        void OnPlayerDied()
        {
            spawner.Clear();
            EndGame(GameState.GameOver);
        }

        void SetState(GameState s)
        {
            State = s;
            stateTimer = 0f;
            Debug.Log($"[Espectros] Juego: {s} (ronda {RoundIndex + 1}/{rounds.Count})");
            StateChanged?.Invoke(s);
        }
    }
}
