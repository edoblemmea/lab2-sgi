using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace Espectros
{
    // Vista de depuración de los lanzamientos (solo con el modo depuración activado, desde el menú de muñeca):
    //  - Encima de cada mano: PUÑO / PELLIZCO / ABIERTA y la distancia media de los dedos a la palma.
    //  - El recorrido de la mano derecha en el último medio segundo (blanco).
    //  - En cada lanzamiento: la dirección de la mano (rojo) y la dirección final con las ayudas (verde).
    //  - El recorrido de la última pelota (amarillo) y los puntos donde ha chocado (esferas rojas).
    public class ThrowDebugView : MonoBehaviour
    {
        [Tooltip("Material de color plano (Custom/UnlitColor)")]
        [SerializeField] Material lineMaterial;
        [SerializeField] float arrowLength = 0.6f;
        [SerializeField] float arrowsVisibleTime = 4f;

        HandTracker tracker;
        HandGestureRouter router;
        GameSettings settings;

        TextMeshPro[] handLabels = new TextMeshPro[2];
        LineRenderer handTrail, rawArrow, finalArrow, ballPath;
        readonly List<Renderer> hitMarkers = new List<Renderer>();
        readonly Queue<(Vector3 pos, float t)> trail = new Queue<(Vector3, float)>();
        float arrowsUntil;
        MaterialPropertyBlock mpb;
        static readonly int ColorId = Shader.PropertyToID("_Color");

        void Start()
        {
            settings = GameSettings.Instance;
            tracker = FindAnyObjectByType<HandTracker>();
            router = FindAnyObjectByType<HandGestureRouter>();
            mpb = new MaterialPropertyBlock();

            handTrail = MakeLine("HandTrail", Color.white, 0.006f);
            rawArrow = MakeLine("RawDirection", new Color(1f, 0.25f, 0.25f), 0.01f);
            finalArrow = MakeLine("FinalDirection", new Color(0.3f, 1f, 0.4f), 0.01f);
            ballPath = MakeLine("BallPath", new Color(1f, 0.85f, 0.2f), 0.008f);
            for (int h = 0; h < 2; h++) handLabels[h] = MakeLabel(h == 0 ? "LeftHandLabel" : "RightHandLabel");

            if (BallThrower.Instance != null) BallThrower.Instance.ThrowDebug += OnThrow;
        }

        void OnDestroy()
        {
            if (BallThrower.Instance != null) BallThrower.Instance.ThrowDebug -= OnThrow;
        }

        void OnThrow(Vector3 origin, Vector3 rawDir, Vector3 finalDir, float speed)
        {
            SetLine(rawArrow, origin, origin + rawDir * arrowLength);
            SetLine(finalArrow, origin, origin + finalDir * arrowLength);
            arrowsUntil = Time.time + arrowsVisibleTime;
            Debug.Log($"[Espectros] Lanzamiento: {speed:0.0} m/s, desviación por las ayudas {Vector3.Angle(rawDir, finalDir):0}°");
        }

        void LateUpdate()
        {
            bool on = settings != null && settings.debugMode;
            handTrail.enabled = rawArrow.enabled = finalArrow.enabled = ballPath.enabled = on;
            foreach (var l in handLabels) if (l != null) l.gameObject.SetActive(on);
            if (!on)
            {
                foreach (var m in hitMarkers) m.enabled = false;
                return;
            }

            // Estado de cada mano
            for (int h = 0; h < 2; h++)
            {
                var side = (HandSide)h;
                var label = handLabels[h];
                bool tracked = tracker != null && tracker.IsTracked(side);
                label.gameObject.SetActive(tracked);
                if (!tracked || router == null) continue;
                string state = router.IsMotionArmed(side) ? "<color=#7dff8a>LANZANDO</color>"
                             : router.IsHoldingFist(side) ? "<color=#ffd84d>PELOTA</color>"
                             : router.IsHoldingPinch(side) ? "<color=#ff7ad9>PINTURA</color>"
                             : "<color=#9fe7ff>SUELTA</color>";
                string detail = settings.throwWithSystemPinch
                    ? $"índice {router.SystemPinchIndex(side):0.00}  corazón {router.SystemPinchMiddle(side):0.00}"
                    : $"{router.GripDistance(side) * 100f:0.0} cm";
                label.text = $"{state}\n{detail}\n{tracker.PalmVelocity(side).magnitude:0.0} m/s";
                label.transform.position = tracker.PalmPose(side).position + Vector3.up * 0.12f;
            }

            // Recorrido de la mano derecha (medio segundo)
            if (tracker != null && tracker.IsTracked(HandSide.Right))
                trail.Enqueue((tracker.PalmPose(HandSide.Right).position, Time.time));
            while (trail.Count > 0 && Time.time - trail.Peek().t > 0.5f) trail.Dequeue();
            handTrail.positionCount = trail.Count;
            int i = 0;
            foreach (var p in trail) handTrail.SetPosition(i++, p.pos);

            // Flechas del último lanzamiento
            rawArrow.enabled = finalArrow.enabled = Time.time < arrowsUntil;

            // Recorrido y choques de la última pelota
            ballPath.positionCount = Ball.LastPath.Count;
            for (int k = 0; k < Ball.LastPath.Count; k++) ballPath.SetPosition(k, Ball.LastPath[k]);
            while (hitMarkers.Count < Ball.LastHits.Count) hitMarkers.Add(MakeMarker());
            for (int k = 0; k < hitMarkers.Count; k++)
            {
                bool show = k < Ball.LastHits.Count;
                hitMarkers[k].enabled = show;
                if (show) hitMarkers[k].transform.position = Ball.LastHits[k];
            }
        }

        // ---------- Utilidades ----------

        LineRenderer MakeLine(string name, Color color, float width)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.widthMultiplier = width;
            lr.positionCount = 0;
            lr.numCapVertices = 2;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            if (lineMaterial != null) lr.sharedMaterial = lineMaterial;
            mpb.SetColor(ColorId, color);
            lr.SetPropertyBlock(mpb);
            return lr;
        }

        static void SetLine(LineRenderer lr, Vector3 a, Vector3 b)
        {
            lr.positionCount = 2;
            lr.SetPosition(0, a);
            lr.SetPosition(1, b);
        }

        TextMeshPro MakeLabel(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var t = go.AddComponent<TextMeshPro>();
            t.fontSize = 0.35f;
            t.alignment = TextAlignmentOptions.Center;
            t.rectTransform.sizeDelta = new Vector2(0.3f, 0.15f);
            t.color = Color.white;
            go.AddComponent<FaceCamera>();
            go.SetActive(false);
            return t;
        }

        Renderer MakeMarker()
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(go.GetComponent<Collider>());
            go.name = "BallHit";
            go.transform.SetParent(transform, false);
            go.transform.localScale = Vector3.one * 0.03f;
            var r = go.GetComponent<Renderer>();
            if (lineMaterial != null) r.sharedMaterial = lineMaterial;
            mpb.SetColor(ColorId, new Color(1f, 0.2f, 0.2f));
            r.SetPropertyBlock(mpb);
            return r;
        }
    }
}
