using System;
using UnityEngine;

namespace Espectros
{
    public enum Difficulty { Easy, Normal, Hard }
    public enum ThrowAmmo { Ball, Paint }
    // Motion: movimiento de lanzar hacia donde miras (sin cerrar la mano). Grab: agarrar y lanzar. SystemPinch: pellizco.
    // Pickup: coger la pelota de una mesa tocándola y lanzarla con el movimiento (recomendado).
    public enum ThrowMode { Motion, Grab, SystemPinch, Pickup }

    // Todos los valores ajustables del juego en un único sitio (editable en el inspector).
    // El menú de muñeca solo tiene que cambiar estos valores y llamar a NotifyChanged().
    [DefaultExecutionOrder(-100)]
    public class GameSettings : MonoBehaviour
    {
        static GameSettings instance;

        // Si no hay ninguno en la escena se crea uno con los valores por defecto
        public static GameSettings Instance
        {
            get
            {
                if (instance == null)
                {
                    instance = FindAnyObjectByType<GameSettings>();
                    if (instance == null && Application.isPlaying)
                        instance = new GameObject("GameSettings (auto)").AddComponent<GameSettings>();
                }
                return instance;
            }
        }

        public event Action Changed;

        [Header("General")]
        public Difficulty difficulty = Difficulty.Easy;
        [Tooltip("Muestra la mesh, los escondites y el estado de cada fantasma")]
        public bool debugMode = false;

        [Header("Dificultad (multiplicadores: fácil, normal, difícil)")]
        public Vector3 ghostSpeedByDifficulty = new Vector3(0.65f, 1f, 1.3f);
        public Vector3 hideTimeByDifficulty = new Vector3(1f, 0.8f, 0.6f);
        public Vector3 roundTimeByDifficulty = new Vector3(1.6f, 1f, 0.8f);
        [Tooltip("Multiplicador del número de fantasmas de cada tipo por ronda (se redondea hacia abajo, mínimo 1)")]
        public Vector3 ghostCountByDifficulty = new Vector3(0.5f, 1f, 1f);
        [Tooltip("Multiplicador del tiempo entre la aparición de un fantasma y el siguiente")]
        public Vector3 spawnIntervalByDifficulty = new Vector3(0.6f, 0.6f, 0.5f);
        [Tooltip("Multiplicador del daño de la linterna")]
        public Vector3 flashlightDamageByDifficulty = new Vector3(1.75f, 1f, 1f);
        [Tooltip("Multiplicador del gasto de batería de la linterna")]
        public Vector3 batteryDrainByDifficulty = new Vector3(1f, 1f, 1.2f);
        [Header("Solo en fácil")]
        [Tooltip("Fantasmas a la vez como máximo en fácil")]
        public int easyMaxAlive = 2;
        [Tooltip("Corazones extra en fácil")]
        public int easyExtraHearts = 2;
        [Tooltip("En fácil, al acabarse el tiempo los fantasmas no entran en furia")]
        public bool easyNoEnrage = true;
        [Tooltip("Ayuda de puntería en fácil: ángulo (grados) y fuerza (0-1)")]
        public float easyAimAssistAngle = 35f;
        [Range(0f, 1f)] public float easyAimAssistStrength = 0.9f;

        [Header("Fantasmas")]
        [Tooltip("Distancia a la cabeza a la que el fantasma asusta (m)")]
        public float scareDistance = 0.45f;
        [Tooltip("Tiempo escondido antes de asomarse (s, mínimo y máximo)")]
        public Vector2 hiddenTime = new Vector2(1f, 2.5f);
        [Tooltip("Tiempo que pasa asomado (s)")]
        public float peekDuration = 4f;
        [Tooltip("Tiempo que lo tienes que mirar para que huya (s)")]
        public float seenToFlee = 2f;
        [Tooltip("Multiplicador de velocidad al acercarse")]
        public float approachSpeedFactor = 0.6f;
        [Tooltip("Multiplicador de velocidad al huir")]
        public float fleeSpeedFactor = 1.2f;
        [Tooltip("Multiplicador de velocidad en modo furia")]
        public float enragedSpeedFactor = 1.5f;
        [Tooltip("Distancia mínima a la cabeza del escondite al que huye (m)")]
        public float fleeMinDistance = 1.5f;

        [Header("Escondites")]
        public float hidingUpdateInterval = 0.5f;
        [Tooltip("Separación entre el mueble y el escondite (m)")]
        public float spotOffset = 0.25f;
        [Tooltip("Distancia mínima entre escondites (m)")]
        public float spotMinSeparation = 0.3f;
        [Tooltip("Profundidad dentro de la pared de los escondites de pared (m)")]
        public float wallSpotDepth = 0.15f;
        [Tooltip("Rayos horizontales para buscar paredes")]
        public int wallRayCount = 24;

        [Header("Linterna")]
        public float flashlightRange = 4f;
        [Tooltip("Ángulo total del cono (grados)")]
        public float flashlightAngle = 50f;
        [Tooltip("Daño por segundo de luz (un fantasma blanco tiene 1,5 de vida)")]
        public float flashlightDamagePerSecond = 4f;
        [Tooltip("Tiempo que el fantasma sigue paralizado (y sin poder huir) después de dejar de iluminarlo (s)")]
        public float lightStunTime = 1f;
        [Tooltip("La linterna sigue encendida este tiempo después de perder el gesto (por si el reconocimiento parpadea) (s)")]
        public float flashlightOffDelay = 0.3f;
        [Tooltip("Batería máxima (segundos de luz)")]
        public float flashlightBattery = 30f;
        public float flashlightIntensity = 3f;
        public Color flashlightColor = new Color(1f, 0.95f, 0.8f);

        [Header("Charcos (SurfaceLiquid)")]
        public float puddleRadius = 0.35f;
        [Tooltip("Tiempo que tarda en extenderse (s)")]
        public float puddleSpreadTime = 1.5f;
        public int maxPuddles = 30;
        [Tooltip("Coste extra al subir: ×(1 + factor·pendiente)")]
        public float liquidUpCost = 3f;
        [Tooltip("Coste al bajar (menos de 1 para que escurra)")]
        public float liquidDownCost = 0.7f;
        [Tooltip("Separación del charco respecto a la superficie (m)")]
        public float liquidSurfaceOffset = 0.01f;

        [Tooltip("Si no queda ningún fantasma vivo, el siguiente sale enseguida (sin esperar el intervalo de la ronda)")]
        public bool spawnNextWhenEmpty = true;
        [Tooltip("Espera antes de que salga el siguiente cuando no queda ninguno vivo (s)")]
        public float emptySpawnDelay = 0.8f;

        [Tooltip("Tiempo máximo entre la aparición de un fantasma y el siguiente (s), aunque la ronda pida más")]
        public float maxSpawnInterval = 3f;
        [Tooltip("Probabilidad de que un fantasma salga de dentro de un mueble (si no, sale de una pared cualquiera o de la tele)")]
        [Range(0f, 1f)] public float furnitureEntryChance = 0.4f;
        [Tooltip("Preferencia por esconderse detrás o debajo de los muebles en vez de en las paredes (m de ventaja)")]
        public float furnitureSpotBonus = 3f;

        [Header("Pantallas de inicio y final, y premio escondido")]
        [Tooltip("Pantalla con el título al empezar: se empieza con una palmada")]
        public bool showTitleScreen = true;
        [Tooltip("Segundos antes de aceptar la palmada en las pantallas de inicio y final (para no saltarlas sin querer)")]
        public float screenInputDelay = 1.5f;
        [Tooltip("Al eliminar al último fantasma de la última ronda hay que encontrar un premio escondido para ganar")]
        public bool finalPrize = true;
        [Tooltip("Tamaño del premio respecto a una estrella")]
        public float prizeScale = 2.2f;
        public Color prizeColor = new Color(0.55f, 1f, 0.6f, 1f);
        [Tooltip("Cada cuántos segundos suena el premio (sonido espacial: ayuda a encontrarlo)")]
        public float prizeChimeInterval = 2.5f;
        [Tooltip("Segundos buscando el premio antes de que el marcador diga hacia dónde está")]
        public float prizeHintTime = 20f;
        public int prizePoints = 500;
        [Tooltip("Fantasmas de más en la primera ronda (del primer tipo de la ronda, después de aplicar la dificultad)")]
        public int firstRoundExtraGhosts = 1;

        [Header("Jefe final")]
        [Tooltip("En la ronda del jefe solo sale el jefe (los demás fantasmas de esa ronda no aparecen)")]
        public bool lastRoundBossOnly = true;
        [Tooltip("El jefe va por fases: primero linterna, luego travieso (pelota grande) y al final invisible (cubo de " +
                 "pintura y linterna). Al derrotar cada fase crece. Desactivado: cambia de tipo cada pocos segundos y se divide.")]
        public bool bossByPhases = true;
        [Tooltip("Cuánto crece el jefe al pasar a la siguiente fase")]
        public float bossGrowthPerPhase = 1.3f;
        [Tooltip("Vida de cada fase = vida del tipo × este valor")]
        public float bossPhaseHealthMultiplier = 3f;
        [Tooltip("Diámetro de la pelota grande (m)")]
        public float bigBallSize = 0.25f;
        public Color bigBallColor = new Color(1f, 0.45f, 0.1f, 1f);
        [Tooltip("Tamaño del cubo de pintura (m)")]
        public float bucketSize = 0.28f;
        public Color bucketColor = new Color(0.29f, 0.70f, 0.94f, 1f); // el azul de la pintura del modelo del cubo
        [Tooltip("Fantasmas pequeños que suelta el jefe al pasar de fase")]
        public int bossMinionsPerPhase = 2;
        [Tooltip("Además, suelta uno al perder la mitad de la vida de cada fase")]
        public bool bossMinionAtHalfHealth = true;
        [Tooltip("Tamaño de los fantasmas pequeños respecto a uno normal")]
        public float bossMinionScale = 0.55f;
        [Tooltip("Vida de los fantasmas pequeños respecto a uno normal")]
        public float bossMinionHealth = 0.5f;
        [Tooltip("Cubo de pintura: tamaño de la gota (× la normal)")]
        public float bucketBlobScale = 3f;
        [Tooltip("Cubo de pintura: radio de la mancha en la habitación (m)")]
        public float bucketPaintRadius = 0.6f;
        [Tooltip("Cubo de pintura: radio (m) y tiempo (s) de revelado")]
        public float bucketRevealRadius = 1.5f;
        public float bucketRevealTime = 12f;

        [Header("Jugadora")]
        public int maxHearts = 3;
        public float invulnerabilityTime = 2f;
        public float redFlashTime = 0.6f;

        [Header("Rondas")]
        public float roundIntroTime = 2f;
        public float roundWonTime = 2.5f;

        [Header("Menú de muñeca")]
        [Tooltip("Producto escalar mínimo entre la normal de la palma y la dirección a la cabeza")]
        public float wristMenuOpenDot = 0.7f;
        public float wristMenuHoldTime = 0.3f;
        [Tooltip("Velocidad máxima de la mano para abrirlo (m/s)")]
        public float wristMenuMaxHandSpeed = 0.35f;

        [Header("Pelota")]
        public int ballsAtStart = 5;
        public int maxBalls = 10;
        [Tooltip("Multiplicador de la velocidad de la mano al lanzar")]
        public float ballThrowMultiplier = 1.5f;
        public float ballMinSpeed = 2.5f;
        public float ballMaxSpeed = 9f;
        [Tooltip("Rebote del Physic Material (0-1)")]
        public float ballBounciness = 0.8f;
        [Tooltip("Segundos hasta que la pelota desaparece")]
        public float ballLifetime = 8f;
        [Tooltip("Cada cuántos segundos se recarga una pelota (hasta tener Balls At Start; con estrellas se puede pasar)")]
        public float ballRechargeTime = 4f;
        [Tooltip("Mantener las pelotas dentro de la habitación: si atraviesan la mesh (huecos del escaneo) rebotan en el borde")]
        public bool ballKeepInRoom = true;

        [Header("Pintura (revela al fantasma invisible)")]
        [Tooltip("Pintura con las dos manos: velocidad mínima (m/s) de las dos palmas empujando hacia delante a la vez")]
        public float paintTwoHandSpeed = 1.2f;
        [Tooltip("Pintura con las dos manos: tiempo mínimo entre dos lanzamientos (s)")]
        public float paintTwoHandCooldown = 0.8f;
        [Tooltip("Pintura con dos manos: las palmas tienen que mirar hacia delante (producto escalar mínimo con la mirada)")]
        public float paintPalmForwardDot = 0.3f;
        [Tooltip("Pintura con dos manos: las manos tienen que acabar al menos a esta distancia por delante de la cabeza (m)")]
        public float paintMinReach = 0.25f;
        [Tooltip("Después de lanzar pintura con las dos manos, la linterna se apaga y no se vuelve a encender hasta " +
                 "bajar la mano derecha y repetir el gesto (y como mínimo este tiempo, s). Así la pintura no revela y mata a la vez.")]
        public float paintFlashlightBlockTime = 0.6f;
        public float paintThrowMultiplier = 1.4f;
        public float paintMinSpeed = 5f;
        public float paintMaxSpeed = 9f;
        [Tooltip("Gravedad de la pintura (× la real). Menos = cae menos")]
        [Range(0f, 1f)] public float paintGravityScale = 0.35f;
        [Tooltip("Apuntar la pintura un poco hacia arriba para compensar la caída y que llegue a la mira")]
        public bool paintCompensateDrop = true;
        [Tooltip("Tiempo mínimo entre dos lanzamientos (s)")]
        public float paintCooldown = 0.4f;
        [Tooltip("Radio de la mancha (m)")]
        public float paintRadius = 0.18f;
        [Tooltip("Tiempo que el fantasma invisible queda visible y vulnerable a la linterna (s)")]
        public float paintRevealTime = 6f;
        [Tooltip("Distancia del impacto a la que la pintura revela a un fantasma (m)")]
        public float paintRevealRadius = 0.5f;
        [Tooltip("Tamaño de la mancha que se queda pegada al fantasma (m)")]
        public float paintOnGhostRadius = 0.09f;
        [Tooltip("Cuánto más claro se ve el fantasma invisible cuando está revelado (0 = su color, 1 = blanco)")]
        [Range(0f, 1f)] public float revealedBrightness = 0.5f;
        [Tooltip("Brillo del borde del fantasma invisible revelado")]
        public float revealedGlow = 1.4f;

        [Header("Puntería (ayudas)")]
        [Tooltip("Cuánto se corrige la dirección del lanzamiento hacia donde mira la cabeza (0-1)")]
        [Range(0f, 1f)] public float throwGazeBlend = 0.35f;
        [Tooltip("Ángulo máximo para que la pelota o la pintura se desvíen hacia un fantasma (grados)")]
        public float aimAssistAngle = 20f;
        [Tooltip("Fuerza de esa ayuda (0 = nada, 1 = directo al fantasma)")]
        [Range(0f, 1f)] public float aimAssistStrength = 0.7f;
        [Tooltip("Cuánto se corrige la dirección de la linterna hacia la línea cabeza-mano (0-1)")]
        [Range(0f, 1f)] public float flashlightGazeBlend = 0.4f;
        [Tooltip("Ventana para medir la velocidad del lanzamiento: se usa la máxima de este tiempo (s)")]
        public float throwVelocityWindow = 0.15f;
        [Tooltip("Velocidad mínima de la mano para que cuente como lanzamiento (m/s)")]
        public float throwMinSpeed = 0.9f;
        [Tooltip("Lanzar con el pellizco del sistema de la mano IZQUIERDA (pulgar+índice = pelota, pulgar+corazón = pintura). " +
                 "Si se desactiva, se usan los gestos de puño y de «OK» de cualquier mano")]
        public bool throwWithSystemPinch = false;
        [Tooltip("Cómo se lanza: Motion = movimiento de lanzar hacia la mira (recomendado); Grab = agarrar y abrir; SystemPinch = pellizco")]
        public ThrowMode throwMode = ThrowMode.Pickup;
        [Tooltip("Modo Motion: velocidad mínima del movimiento de lanzar (m/s)")]
        public float motionThrowSpeed = 1.6f;
        [Tooltip("Modo Motion: cuánto tiene que ir hacia delante el movimiento (1 = justo hacia donde miras)")]
        [Range(0f, 1f)] public float motionForwardDot = 0.55f;
        [Tooltip("Modo Motion: tiempo mínimo entre dos lanzamientos (s)")]
        public float motionThrowCooldown = 0.6f;
        [Tooltip("Mostrar la mira en el centro de la vista")]
        public bool showCrosshair = true;
        [Tooltip("Modo Pickup: pelotas a la vez encima de los muebles")]
        public int pickupBallsAtOnce = 6;
        [Tooltip("Modo Pickup: segundos hasta que aparece otra pelota tras lanzar una")]
        public float pickupRespawnTime = 1.5f;
        [Tooltip("Modo Pickup: distancia de la mano para coger la pelota (m)")]
        public float pickupDistance = 0.1f;
        [Tooltip("Modo Pickup: máximo de pelotas lanzadas que se quedan en el suelo para volver a cogerlas")]
        public int pickupMaxDropped = 8;
        [Tooltip("Modo Pickup: segundos sin ver la mano que tiene la pelota antes de dejarla donde estaba")]
        public float pickupLostHandTime = 2f;
        [Tooltip("Fuerza del pellizco del sistema para agarrar (0-1)")]
        public float systemPinchGrab = 0.75f;
        [Tooltip("Fuerza del pellizco por debajo de la cual se suelta (0-1)")]
        public float systemPinchRelease = 0.35f;
        [Tooltip("Qué se lanza al agarrar y lanzar (se cambia en el menú de muñeca)")]
        public ThrowAmmo throwAmmo = ThrowAmmo.Ball;
        [Tooltip("Tiempo con la mano cerrada para que aparezca la pelota en la mano (s)")]
        public float grabHoldTime = 0.1f;
        [Tooltip("Si la mano iba a esta velocidad y frena, sale disparada aunque no se detecte que se abre (m/s)")]
        public float swingReleaseSpeed = 1.8f;
        [Tooltip("Tiempo del recorrido de la mano que se usa para la dirección del lanzamiento (s)")]
        public float throwDirectionWindow = 0.15f;
        [Tooltip("Puño cerrado si la distancia media de las puntas de los dedos a la palma es menor que esto (m)")]
        public float fistCloseDistance = 0.08f;
        [Tooltip("Mano abierta (suelta la pelota) si esa distancia es mayor que esto (m)")]
        public float fistOpenDistance = 0.10f;

        [Header("Puntos")]
        public int killScore = 100;
        [Tooltip("Puntos extra por cada rebote antes de dar al fantasma (carambola)")]
        public int bounceBonus = 50;

        [Header("Estrellas")]
        [Tooltip("Estrellas a la vez en la habitación")]
        public int starsAtOnce = 2;
        [Tooltip("Segundos entre una estrella recogida y la siguiente")]
        public float starRespawnTime = 8f;
        [Tooltip("Distancia de la mano para recogerla (m)")]
        public float starPickupDistance = 0.12f;
        [Tooltip("Distancia de la cabeza para recogerla si no hay manos (editor) (m)")]
        public float starPickupDistanceNoHands = 0.7f;
        [Tooltip("Segundos de batería que recarga")]
        public float starBatteryRecharge = 15f;
        [Tooltip("Pelotas que da")]
        public int starBalls = 2;
        [Tooltip("Cada cuántas estrellas se gana un corazón")]
        public int starsPerHeart = 1;
        [Tooltip("Estrellas azules (recargan la linterna) a la vez")]
        public int batteryStarsAtOnce = 1;
        [Tooltip("Segundos hasta que sale otra estrella azul")]
        public float batteryStarRespawnTime = 12f;
        [Tooltip("Segundos de batería que recarga una estrella azul")]
        public float batteryStarRecharge = 30f;
        [Tooltip("Con la batería por encima de esto (0-1) no salen estrellas azules")]
        [Range(0f, 1f)] public float batteryStarNotNeededAbove = 0.8f;
        [Tooltip("Con la batería por debajo de esto (0-1) salen más estrellas azules, enseguida y cerca")]
        [Range(0f, 1f)] public float batteryStarUrgentBelow = 0.35f;
        [Tooltip("Estrellas azules a la vez cuando queda poca batería")]
        public int batteryStarsWhenLow = 2;
        [Tooltip("Segundos hasta otra estrella azul cuando queda poca batería")]
        public float batteryStarRespawnTimeLow = 3f;

        [Header("Sonar")]
        public float sonarCooldown = 3f;
        [Tooltip("Tiempo que se ven las siluetas a través de los muebles (s)")]
        public float sonarSilhouetteTime = 2.5f;
        [Tooltip("Velocidad de la onda sobre la mesh (m/s)")]
        public float sonarWaveSpeed = 4f;
        public float sonarRange = 6f;

        [Header("Sonido")]
        [Range(0f, 1f)] public float ghostAmbientVolume = 0.35f;
        [Range(0f, 1f)] public float effectsVolume = 0.8f;

        [Header("Tutorial")]
        public bool showTutorial = true;
        [Tooltip("Si no se hace el gesto en este tiempo, se pasa al siguiente paso (s)")]
        public float tutorialStepTimeout = 12f;

        // ---- Valores derivados de la dificultad ----
        float ByDifficulty(Vector3 v) => difficulty == Difficulty.Easy ? v.x : difficulty == Difficulty.Hard ? v.z : v.y;
        public float GhostSpeedMultiplier => ByDifficulty(ghostSpeedByDifficulty);
        public float HideTimeMultiplier => ByDifficulty(hideTimeByDifficulty);
        public float RoundTimeMultiplier => ByDifficulty(roundTimeByDifficulty);
        public float SpawnIntervalMultiplier => ByDifficulty(spawnIntervalByDifficulty);
        public float FlashlightDamage => flashlightDamagePerSecond * ByDifficulty(flashlightDamageByDifficulty);
        public float BatteryDrainMultiplier => ByDifficulty(batteryDrainByDifficulty);
        public bool IsEasy => difficulty == Difficulty.Easy;
        public int MaxHearts => maxHearts + (IsEasy ? Mathf.Max(0, easyExtraHearts) : 0);
        public bool EnrageEnabled => !(IsEasy && easyNoEnrage);
        public float AimAssistAngle => IsEasy ? Mathf.Max(aimAssistAngle, easyAimAssistAngle) : aimAssistAngle;
        public float AimAssistStrength => IsEasy ? Mathf.Max(aimAssistStrength, easyAimAssistStrength) : aimAssistStrength;
        // Fantasmas de un tipo en la ronda según la dificultad (nunca baja a 0 si la ronda tenía alguno)
        public int GhostCount(int baseCount)
        {
            if (baseCount <= 0) return 0;
            return Mathf.Max(1, Mathf.FloorToInt(baseCount * ByDifficulty(ghostCountByDifficulty) + 0.001f));
        }
        public int MaxAlive(int baseMaxAlive) => IsEasy ? Mathf.Min(baseMaxAlive, Mathf.Max(1, easyMaxAlive)) : baseMaxAlive;

        // Versión de los valores guardados en la escena. Si se cambian los valores por defecto en el código,
        // se sube CurrentVersion y se añade el cambio en Migrate(): así las escenas ya creadas se actualizan solas.
        const int CurrentVersion = 17;
        // Empieza en 0: las escenas guardadas antes de existir este campo lo cargan como 0 y se migran.
        [SerializeField, HideInInspector] int settingsVersion = 0;

        // Al añadir el componente (o hacer Reset) ya tiene los valores actuales
        void Reset() => settingsVersion = CurrentVersion;

        void Migrate()
        {
            if (settingsVersion >= CurrentVersion) return;
            if (settingsVersion < 2)
            {
                // Linterna más eficaz y fantasmas que tardan más en escaparse
                flashlightAngle = 40f;
                flashlightDamagePerSecond = 2f;
                lightStunTime = 0.6f;
                seenToFlee = 0.8f;
                peekDuration = 2.5f;
                fleeSpeedFactor = 1.8f;
            }
            if (settingsVersion < 3)
            {
                // Más fácil todavía: muere en menos de medio segundo de luz y tarda mucho más en asustarse
                flashlightAngle = 50f;
                flashlightDamagePerSecond = 4f;
                lightStunTime = 1f;
                flashlightOffDelay = 0.3f;
                seenToFlee = 2f;
                peekDuration = 4f;
                fleeSpeedFactor = 1.2f;
                hiddenTime = new Vector2(1.5f, 3.5f);
            }
            if (settingsVersion < 4)
            {
                // Sonar más frecuente y siluetas más largas, para que dé tiempo a apuntar
                sonarCooldown = 3f;
                sonarSilhouetteTime = 2.5f;
            }
            if (settingsVersion < 5)
            {
                // Charcos 1 cm por encima de la superficie: a 3 mm se perdían por la precisión de profundidad
                liquidSurfaceOffset = 0.01f;
                maxPuddles = 30;
            }
            if (settingsVersion < 6)
            {
                // Gesto de la pelota: mano medio cerrada (como sujetando una pelota); el puño apretado tapa
                // los dedos a las cámaras y el seguimiento falla
                fistCloseDistance = 0.085f;
                fistOpenDistance = 0.105f;
            }
            if (settingsVersion < 7)
            {
                // Agarrar y lanzar (no pellizco); pelota o pintura según el menú de muñeca
                throwWithSystemPinch = false;
                throwAmmo = ThrowAmmo.Ball;
                fistCloseDistance = 0.08f;
                fistOpenDistance = 0.10f;
            }
            if (settingsVersion < 8)
            {
                // Lanzar con el movimiento hacia la mira (sin cerrar la mano)
                throwMode = ThrowMode.Motion;
            }
            if (settingsVersion < 9)
            {
                // Coger la pelota de una mesa y lanzarla
                throwMode = ThrowMode.Pickup;
            }
            if (settingsVersion < 10)
            {
                // Más pelotas en los muebles; la pintura se lanza con las dos manos (ya no se elige en el menú)
                pickupBallsAtOnce = 6;
                pickupRespawnTime = 1.5f;
                throwAmmo = ThrowAmmo.Ball;
                ballKeepInRoom = true;
            }
            if (settingsVersion < 11)
            {
                // Cada estrella dorada devuelve un corazón (antes hacían falta 5)
                starsPerHeart = 1;
            }
            if (settingsVersion < 13)
            {
                // La pintura sale más rápida (antes caía mucho antes de llegar al fantasma)
                paintMinSpeed = 5f;
                paintMaxSpeed = 9f;
            }
            if (settingsVersion < 12)
            {
                // Fácil más fácil: fantasmas más lentos, que tardan más en salir, y rondas más largas
                ghostSpeedByDifficulty.x = 0.65f;
                hideTimeByDifficulty.x = 1.6f;
                roundTimeByDifficulty.x = 1.6f;
                // Se empieza en fácil (se puede cambiar en el menú de la muñeca)
                difficulty = Difficulty.Easy;
            }
            if (settingsVersion < 14)
            {
                // Partida más corta (de unos 8 a unos 6 minutos): menos esperas entre fantasmas y entre rondas
                hiddenTime = new Vector2(1f, 2.5f);
                roundIntroTime = 2f;
                roundWonTime = 2.5f;
                tutorialStepTimeout = 12f;
                hideTimeByDifficulty = new Vector3(1f, 0.8f, 0.6f);
                spawnIntervalByDifficulty = new Vector3(0.6f, 0.6f, 0.5f);
            }
            if (settingsVersion < 15)
            {
                // Con el modo fácil más fácil, la linterna se gasta antes (30 s y a ritmo normal también en fácil)
                flashlightBattery = 30f;
                batteryDrainByDifficulty = new Vector3(1f, 1f, 1.2f);
            }
            if (settingsVersion < 17)
                bucketColor = new Color(0.29f, 0.70f, 0.94f, 1f); // la pintura del cubo, del azul que tiene dentro (antes rosa)
            settingsVersion = CurrentVersion;
            Debug.Log("[Espectros] GameSettings actualizado a la versión " + CurrentVersion);
        }

        void Awake()
        {
            if (instance != null && instance != this) { Destroy(this); return; }
            instance = this;
            Migrate();
            Debug.Log($"[Espectros] Ajustes v{settingsVersion}: linterna {flashlightAngle}° daño {flashlightDamagePerSecond}/s " +
                      $"parálisis {lightStunTime}s, huye tras {seenToFlee}s mirándolo, asomado {peekDuration}s, huida x{fleeSpeedFactor}");
        }

        public void SetDifficulty(Difficulty d) { difficulty = d; NotifyChanged(); }
        public void CycleDifficulty() => SetDifficulty((Difficulty)(((int)difficulty + 1) % 3));
        public void SetDebugMode(bool on) { debugMode = on; NotifyChanged(); }
        public void ToggleDebugMode() => SetDebugMode(!debugMode);
        // La pelota y la pintura van hacia la mira del centro de la vista
        public bool UsesCrosshair => throwMode == ThrowMode.Motion || throwMode == ThrowMode.Pickup;
        public void ToggleAmmo()
        {
            throwAmmo = throwAmmo == ThrowAmmo.Ball ? ThrowAmmo.Paint : ThrowAmmo.Ball;
            NotifyChanged();
        }

        public void NotifyChanged()
        {
            Debug.Log($"[Espectros] Ajustes: dificultad {difficulty}, depuración {(debugMode ? "ON" : "OFF")}");
            Changed?.Invoke();
        }

        void OnValidate()
        {
            Migrate();
            if (Application.isPlaying) Changed?.Invoke();
        }
    }
}
