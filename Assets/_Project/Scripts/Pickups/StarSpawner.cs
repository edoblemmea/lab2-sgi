using System;
using System.Collections.Generic;
using UnityEngine;

namespace Espectros
{
    // Pone estrellas por la habitación durante la ronda, preferiblemente detrás o debajo de los muebles.
    // Hay dos tipos:
    //   - Dorada: StarWallet.Add() y cada starsPerHeart estrellas da un corazón (y pelotas si no se usan las de los muebles).
    //   - Azul (batería): recarga la linterna.
    public class StarSpawner : MonoBehaviour
    {
        public static StarSpawner Instance { get; private set; }

        [SerializeField] Star starPrefab;

        readonly List<Star> active = new List<Star>();
        readonly Queue<Star> pool = new Queue<Star>();
        float nextGold, nextBattery, nextLog;
        GameSettings settings;
        bool warnedPrefab;

        public event Action<string> Rewarded; // texto para el HUD

        void Awake() => Instance = this;

        void Start() => settings = GameSettings.Instance;

        void Update()
        {
            var gm = GameManager.Instance;
            bool playing = gm != null && gm.IsPlaying;
            if (!playing)
            {
                if (gm != null && gm.State != GameState.Tutorial) ClearAll();
                return;
            }
            if (starPrefab == null)
            {
                if (!warnedPrefab) { warnedPrefab = true; Debug.LogError("[Espectros] StarSpawner: falta el prefab de la estrella (ejecuta Espectros > Configurar juego)"); }
                return;
            }

            int gold = 0, battery = 0;
            foreach (var s in active) if (s.Kind == StarKind.Battery) battery++; else gold++;

            if (gold < settings.starsAtOnce && Time.time >= nextGold)
            {
                nextGold = Time.time + settings.starRespawnTime;
                SpawnOne(StarKind.Gold);
            }
            if (battery < settings.batteryStarsAtOnce && Time.time >= nextBattery)
            {
                nextBattery = Time.time + settings.batteryStarRespawnTime;
                SpawnOne(StarKind.Battery);
            }
        }

        void SpawnOne(StarKind kind)
        {
            if (!FindSpot(out HidingSpot spot))
            {
                if (Time.time >= nextLog)
                {
                    nextLog = Time.time + 10f;
                    Debug.LogWarning($"[Espectros] Estrellas: no encuentro sitio ({FurnitureInfo.All.Count} muebles)");
                }
                return;
            }
            var star = pool.Count > 0 ? pool.Dequeue() : Instantiate(starPrefab);
            star.Place(this, spot, kind);
            active.Add(star);
            Debug.Log($"[Espectros] Estrella {(kind == StarKind.Battery ? "azul" : "dorada")} en {spot.position} ({spot.kind}{(spot.hidden ? ", oculta" : "")})");
        }

        // 1) Un escondite detrás o debajo de un mueble que no se vea desde la cabeza (hay que buscarla).
        // 2) Si no queda ninguno libre, uno de esos aunque se vea.
        // 3) Si no hay escondites, junto a un mueble o en el suelo cerca de la jugadora.
        // Siempre a una altura a la que llega la mano.
        bool FindSpot(out HidingSpot spot)
        {
            spot = null;
            var finder = HidingSpotFinder.Instance;
            if (finder != null)
            {
                Func<HidingSpot, bool> ok = s => (s.kind == SpotKind.BehindFurniture || s.kind == SpotKind.UnderTable) && Reachable(s.position);
                spot = finder.Reserve(this, PlayerHead.Position, ok, requireHidden: true, allowFallback: false)
                    ?? finder.Reserve(this, PlayerHead.Position, ok, requireHidden: false, allowFallback: false);
                if (spot != null) return true;
            }

            for (int i = 0; i < 12; i++)
            {
                Vector3 from;
                var all = FurnitureInfo.All;
                if (all.Count > 0 && i < 8)
                {
                    // Al lado de un mueble, a ras de suelo
                    var f = all[UnityEngine.Random.Range(0, all.Count)];
                    if (f == null) continue;
                    Vector2 dir = UnityEngine.Random.insideUnitCircle.normalized;
                    var h = f.HalfExtents;
                    float r = Mathf.Max(h.x, h.z) + 0.25f;
                    from = f.Center + new Vector3(dir.x * r, 0f, dir.y * r);
                }
                else
                {
                    float a = UnityEngine.Random.value * Mathf.PI * 2f;
                    from = PlayerHead.Position + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * UnityEngine.Random.Range(0.8f, 2f);
                }
                from.y = PlayerHead.Position.y;
                if (!Physics.Raycast(from, Vector3.down, out var hit, 3f, Layers.SceneMeshMask, QueryTriggerInteraction.Ignore)) continue;
                if (hit.normal.y < 0.8f) continue;
                if (Ball.RoomBounds(out Bounds room) && !room.Contains(hit.point + Vector3.up * 0.1f)) continue;
                spot = new HidingSpot { position = hit.point + Vector3.up * 0.25f, kind = SpotKind.BehindFurniture, owner = this };
                return true;
            }
            return false;
        }

        // Entre 10 cm y 1,6 m por encima del suelo
        static bool Reachable(Vector3 p)
        {
            float floor = PlayerHead.Position.y - 1.5f;
            if (Physics.Raycast(PlayerHead.Position, Vector3.down, out var hit, 3f, Layers.SceneMeshMask, QueryTriggerInteraction.Ignore))
                floor = hit.point.y;
            float h = p.y - floor;
            return h > 0.1f && h < 1.6f;
        }

        public void Collect(Star star)
        {
            var kind = star.Kind;
            Remove(star);
            if (AudioManager.Instance != null) AudioManager.Instance.PlayAt(SfxLibrary.Star, star.transform.position, 1f, kind == StarKind.Battery ? 0.8f : 1f);

            string msg;
            if (kind == StarKind.Battery)
            {
                var fl = FindAnyObjectByType<Flashlight>();
                if (fl != null) fl.Recharge(settings.batteryStarRecharge);
                msg = "Linterna recargada";
            }
            else
            {
                StarWallet.Add();
                int per = Mathf.Max(1, settings.starsPerHeart);
                msg = $"Estrella {StarWallet.Stars % per}/{per}";
                var thrower = BallThrower.Instance;
                if (thrower != null && settings.throwMode != ThrowMode.Pickup)
                {
                    thrower.AddBalls(settings.starBalls);
                    msg += $" · +{settings.starBalls} pelotas";
                }
                if (settings.starsPerHeart > 0 && StarWallet.Stars % settings.starsPerHeart == 0 && PlayerHealth.Instance != null)
                {
                    PlayerHealth.Instance.AddHeart();
                    msg = "¡Corazón extra!";
                }
            }
            Debug.Log($"[Espectros] Estrella recogida ({kind}, {StarWallet.Stars}): {msg}");
            Rewarded?.Invoke(msg);
        }

        void Remove(Star star)
        {
            if (HidingSpotFinder.Instance != null) HidingSpotFinder.Instance.Release(star.Spot, this);
            active.Remove(star);
            star.gameObject.SetActive(false);
            pool.Enqueue(star);
        }

        public void ClearAll()
        {
            for (int i = active.Count - 1; i >= 0; i--) Remove(active[i]);
        }
    }
}
