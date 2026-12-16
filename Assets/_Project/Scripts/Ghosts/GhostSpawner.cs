using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Espectros
{
    // Hace aparecer a los fantasmas de cada ronda. Entran por la tele (bounding box de tipo pantalla)
    // o salen de las paredes; si no hay ninguna de las dos cosas, aparecen alrededor de la jugadora.
    public class GhostSpawner : MonoBehaviour
    {
        public static GhostSpawner Instance { get; private set; }

        [SerializeField] GhostController defaultPrefab;
        [SerializeField] GhostType defaultType;
        [Tooltip("Probabilidad de entrar por la tele si hay una")]
        [SerializeField, Range(0f, 1f)] float screenEntryChance = 0.5f;

        readonly List<GhostController> alive = new List<GhostController>();
        readonly List<GhostType> queue = new List<GhostType>();
        readonly List<GhostType> lateQueue = new List<GhostType>(); // salen cuando ya no queda ninguno de los demás
        Coroutine routine;

        public GhostType DefaultType => defaultType;
        public int AliveCount => alive.Count;
        public int PendingCount => queue.Count + lateQueue.Count;
        public int RemainingCount => alive.Count + queue.Count + lateQueue.Count;
        public event Action<GhostController> GhostDied;
        public event Action<GhostController> GhostSpawned;

        void Awake() => Instance = this;

        void Start()
        {
            if (defaultPrefab == null || defaultType == null)
                Debug.LogError($"[Espectros] GhostSpawner: falta {(defaultPrefab == null ? "el prefab" : "")} " +
                               $"{(defaultType == null ? "el tipo de fantasma" : "")}. Vuelve a ejecutar el menú Espectros.");
        }

        public void StartRound(RoundConfig cfg)
        {
            Clear();
            // Ronda del jefe: si está activado, solo sale el jefe (la partida se hace más corta)
            bool bossOnly = GameSettings.Instance.lastRoundBossOnly && cfg.ghosts.Exists(x => x.type != null && x.type.isBoss);
            foreach (var e in cfg.ghosts)
                if (e.type != null && (!bossOnly || e.type.isBoss))
                    for (int i = 0, n = GameSettings.Instance.GhostCount(e.count); i < n; i++)
                        (e.spawnAfterOthers ? lateQueue : queue).Add(e.type);
            // Primera ronda: alguno más del primer tipo (en fácil se quedaba con uno solo)
            var gm = GameManager.Instance;
            if (gm != null && gm.RoundIndex == 0 && cfg.ghosts.Count > 0 && cfg.ghosts[0].type != null && !bossOnly)
                for (int i = 0; i < GameSettings.Instance.firstRoundExtraGhosts; i++) queue.Add(cfg.ghosts[0].type);
            Debug.Log($"[Espectros] Ronda con {queue.Count + lateQueue.Count} fantasmas (dificultad {GameSettings.Instance.difficulty})");
            // Mezclar el orden de los tipos
            for (int i = queue.Count - 1; i > 0; i--)
            {
                int j = UnityEngine.Random.Range(0, i + 1);
                (queue[i], queue[j]) = (queue[j], queue[i]);
            }
            routine = StartCoroutine(SpawnRoutine(cfg));
        }

        IEnumerator SpawnRoutine(RoundConfig cfg)
        {
            while (queue.Count > 0)
            {
                while (alive.Count >= Mathf.Max(1, GameSettings.Instance.MaxAlive(cfg.maxAlive))) yield return null;
                var type = queue[0];
                queue.RemoveAt(0);
                Spawn(type, cfg.ghostSpeedMultiplier);
                yield return WaitNext(cfg);
            }

            // Los que salen al final: cuando ya no queda ningún otro fantasma vivo
            if (lateQueue.Count > 0)
            {
                while (alive.Count > 0) yield return null;
                yield return new WaitForSeconds(1f);
                Debug.Log($"[Espectros] Aparecen los últimos fantasmas de la ronda ({lateQueue.Count})");
                while (lateQueue.Count > 0)
                {
                    while (alive.Count >= Mathf.Max(1, GameSettings.Instance.MaxAlive(cfg.maxAlive))) yield return null;
                    var type = lateQueue[0];
                    lateQueue.RemoveAt(0);
                    Spawn(type, cfg.ghostSpeedMultiplier);
                    yield return WaitNext(cfg);
                }
            }
            routine = null;
        }

        // Espera entre un fantasma y el siguiente; si no queda ninguno vivo, se acorta (para no estar esperando sin nada que hacer)
        IEnumerator WaitNext(RoundConfig cfg)
        {
            var s = GameSettings.Instance;
            float wait = Mathf.Min(cfg.spawnInterval * s.SpawnIntervalMultiplier, s.maxSpawnInterval);
            float t = 0f;
            while (t < wait)
            {
                if (s.spawnNextWhenEmpty && alive.Count == 0 && t >= s.emptySpawnDelay) yield break;
                t += Time.deltaTime;
                yield return null;
            }
        }

        public GhostController Spawn(GhostType type, float speedMultiplier = 1f)
        {
            if (type == null) type = defaultType;
            var prefab = type != null && type.prefab != null ? type.prefab : defaultPrefab;
            if (prefab == null || type == null)
            {
                Debug.LogError("[Espectros] GhostSpawner: falta el prefab o el tipo de fantasma");
                return null;
            }

            ChooseEntry(out Vector3 entry, out Vector3 exit);
            var ghost = Instantiate(prefab, entry, Quaternion.identity);
            ghost.Init(type, entry, exit, speedMultiplier);
            ghost.Died += OnGhostDied;
            alive.Add(ghost);
            Debug.Log($"[Espectros] Aparece fantasma {type.displayName} (vivos {alive.Count}, por salir {queue.Count} + {lateQueue.Count} al final)");
            GhostSpawned?.Invoke(ghost);
            return ghost;
        }

        // Hace aparecer un fantasma en un punto concreto (los que suelta el jefe al dividirse)
        public GhostController SpawnAt(GhostType type, Vector3 position, Vector3 exit, float speedMultiplier = 1f)
        {
            var prefab = type != null && type.prefab != null ? type.prefab : defaultPrefab;
            if (prefab == null || type == null) return null;
            var ghost = Instantiate(prefab, position, Quaternion.identity);
            ghost.Init(type, position, exit, speedMultiplier);
            ghost.Died += OnGhostDied;
            alive.Add(ghost);
            Debug.Log($"[Espectros] Aparece fantasma {type.displayName} (del jefe)");
            GhostSpawned?.Invoke(ghost);
            return ghost;
        }

        void ChooseEntry(out Vector3 entry, out Vector3 exit)
        {
            Vector3 head = PlayerHead.Position;

            // 1) Por la tele
            var screens = new List<FurnitureInfo>();
            foreach (var f in FurnitureInfo.All) if (f != null && f.kind == FurnitureKind.Screen) screens.Add(f);
            if (screens.Count > 0 && UnityEngine.Random.value < screenEntryChance)
            {
                var s = screens[UnityEngine.Random.Range(0, screens.Count)];
                entry = s.Center;
                Vector3 toRoom = Vector3.ProjectOnPlane(head - entry, Vector3.up).normalized;
                exit = entry + toRoom * 0.6f;
                return;
            }

            // 2) Desde dentro de un mueble: sale por encima de él hacia la habitación
            var furniture = new List<FurnitureInfo>();
            foreach (var f in FurnitureInfo.All) if (f != null && f.kind != FurnitureKind.Screen) furniture.Add(f);
            if (furniture.Count > 0 && UnityEngine.Random.value < GameSettings.Instance.furnitureEntryChance)
            {
                var f = furniture[UnityEngine.Random.Range(0, furniture.Count)];
                entry = f.Center;
                Vector3 toRoom = Vector3.ProjectOnPlane(head - entry, Vector3.up).normalized;
                exit = entry + toRoom * (Mathf.Max(f.HalfExtents.x, f.HalfExtents.z) + 0.3f);
                exit.y = f.Top + 0.25f;
                return;
            }

            // 3) Desde dentro de una pared cualquiera
            var wall = HidingSpotFinder.Instance != null ? HidingSpotFinder.Instance.RandomWallSpot() : null;
            if (wall != null)
            {
                entry = wall.position;
                exit = wall.peekPosition;
                return;
            }

            // 4) Alrededor de la jugadora
            float a = UnityEngine.Random.value * Mathf.PI * 2f;
            Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            entry = head + dir * 2.5f + Vector3.down * 0.3f;
            exit = head + dir * 1.8f + Vector3.down * 0.3f;
        }

        void OnGhostDied(GhostController g)
        {
            alive.Remove(g);
            GhostDied?.Invoke(g);
        }

        public void Clear()
        {
            if (routine != null) StopCoroutine(routine);
            routine = null;
            queue.Clear();
            lateQueue.Clear();
            foreach (var g in alive) if (g != null) Destroy(g.gameObject);
            alive.Clear();
        }
    }
}
