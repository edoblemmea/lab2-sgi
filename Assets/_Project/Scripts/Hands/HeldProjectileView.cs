using UnityEngine;

namespace Espectros
{
    // Muestra en la mano lo que se tiene agarrado (pelota o gota de pintura) mientras se mantiene el gesto
    // de agarrar: así se ve en todo momento si el casco ha detectado la mano cerrada.
    public class HeldProjectileView : MonoBehaviour
    {
        [SerializeField] HandGestureRouter router;
        [SerializeField] HandTracker tracker;
        [SerializeField] Material ballMaterial;
        [SerializeField] Material paintMaterial;
        [SerializeField] float ballSize = 0.08f;
        [SerializeField] float paintSize = 0.05f;
        [Tooltip("Separación de la palma hacia donde mira (m)")]
        [SerializeField] float offset = 0.045f;

        readonly Transform[] visuals = new Transform[2];
        readonly Renderer[] renderers = new Renderer[2];
        MaterialPropertyBlock mpb;
        static readonly int ColorId = Shader.PropertyToID("_Color");

        void Start()
        {
            if (router == null) router = FindAnyObjectByType<HandGestureRouter>();
            if (tracker == null) tracker = FindAnyObjectByType<HandTracker>();
            mpb = new MaterialPropertyBlock();
            for (int h = 0; h < 2; h++)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(go.GetComponent<Collider>());
                go.name = h == 0 ? "HeldLeft" : "HeldRight";
                go.transform.SetParent(transform, false);
                visuals[h] = go.transform;
                renderers[h] = go.GetComponent<Renderer>();
                renderers[h].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                go.SetActive(false);
            }
        }

        void LateUpdate()
        {
            if (router == null || tracker == null) return;
            for (int h = 0; h < 2; h++)
            {
                var side = (HandSide)h;
                bool show = tracker.IsTracked(side) && router.IsHolding(side);
                visuals[h].gameObject.SetActive(show);
                if (!show) continue;

                bool ball = router.HeldKind(side) == ThrowKind.Fist;
                renderers[h].sharedMaterial = ball ? ballMaterial : paintMaterial;
                if (!ball && PaintThrower.Instance != null)
                {
                    mpb.SetColor(ColorId, PaintThrower.Instance.NextColor);
                    renderers[h].SetPropertyBlock(mpb);
                }
                else renderers[h].SetPropertyBlock(null);

                var palm = tracker.PalmPose(side);
                visuals[h].position = palm.position + tracker.PalmNormal(side) * offset;
                visuals[h].localScale = Vector3.one * (ball ? ballSize : paintSize);
            }
        }
    }
}
