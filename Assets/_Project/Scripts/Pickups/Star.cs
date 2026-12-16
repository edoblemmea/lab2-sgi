using UnityEngine;

namespace Espectros
{
    public enum StarKind { Gold, Battery, Prize }

    // Estrella escondida en un punto oculto de la habitación (detrás o debajo de un mueble).
    // Dorada (cuenta para el corazón extra) o azul (recarga la linterna).
    // Se recoge acercando la mano (o la cabeza, si no hay manos: editor). Gira y flota.
    public class Star : MonoBehaviour
    {
        [SerializeField] Transform visual;

        public HidingSpot Spot { get; private set; }
        public StarKind Kind { get; private set; }

        static readonly Color GoldColor = new Color(1f, 0.85f, 0.2f);
        static readonly Color BatteryColor = new Color(0.25f, 0.8f, 1f);
        static readonly int ColorId = Shader.PropertyToID("_Color");
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        MaterialPropertyBlock mpb;
        StarSpawner spawner;
        Vector3 basePos, baseScale;
        bool scaleSaved;
        float phase;

        public void Place(StarSpawner owner, HidingSpot spot, StarKind kind = StarKind.Gold)
        {
            spawner = owner;
            Spot = spot;
            Kind = kind;
            // Dorada o azul (batería), con el mismo material
            if (mpb == null) mpb = new MaterialPropertyBlock();
            Color c = kind == StarKind.Battery ? BatteryColor : kind == StarKind.Prize ? GameSettings.Instance.prizeColor : GoldColor;
            mpb.SetColor(ColorId, c);
            mpb.SetColor(BaseColorId, c);
            foreach (var r in GetComponentsInChildren<Renderer>(true)) r.SetPropertyBlock(mpb);
            // El premio es más grande (se guarda la escala del prefab la primera vez)
            if (!scaleSaved) { baseScale = transform.localScale; scaleSaved = true; }
            transform.localScale = baseScale * (kind == StarKind.Prize ? GameSettings.Instance.prizeScale : 1f);
            basePos = spot.position;
            transform.position = basePos;
            phase = Random.value * 10f;
            gameObject.SetActive(true);
        }

        void Update()
        {
            float t = Time.time + phase;
            transform.position = basePos + Vector3.up * (Mathf.Sin(t * 2f) * 0.02f);
            if (visual != null) visual.localRotation = Quaternion.Euler(0f, t * 90f, 0f);

            if (IsTouched()) spawner.Collect(this);
        }

        bool IsTouched()
        {
            var s = GameSettings.Instance;
            float dist = s.starPickupDistance * (Kind == StarKind.Prize ? 2f : 1f);
            var tracker = HandTracker.Instance;
            bool anyHand = false;
            if (tracker != null)
            {
                foreach (var side in new[] { HandSide.Left, HandSide.Right })
                {
                    if (!tracker.IsTracked(side)) continue;
                    anyHand = true;
                    if ((tracker.PalmPose(side).position - transform.position).sqrMagnitude < dist * dist)
                        return true;
                    if (tracker.TryGetJointPose(side, UnityEngine.XR.Hands.XRHandJointID.IndexTip, out var tip)
                        && (tip.position - transform.position).sqrMagnitude < dist * dist)
                        return true;
                }
            }
            // Sin manos (editor o mandos): basta con acercar la cabeza
            if (!anyHand)
                return (PlayerHead.Position - transform.position).sqrMagnitude < s.starPickupDistanceNoHands * s.starPickupDistanceNoHands;
            return false;
        }
    }
}
