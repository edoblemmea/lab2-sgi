using UnityEngine;

namespace Espectros
{
    // Gota de pintura en vuelo. Se mueve con gravedad y comprueba con rayos (sin Rigidbody, más fiable a
    // velocidades altas). Al chocar con la mesh o un mueble deja una mancha con SurfaceLiquid y revela a los
    // fantasmas invisibles que toque o que estén cerca del impacto.
    public class PaintBlob : MonoBehaviour
    {
        [SerializeField] Renderer visual;

        PaintThrower owner;
        Vector3 velocity;
        Color color;
        float despawnAt;
        bool active, bucket;
        Vector3 baseScale = Vector3.zero;
        MaterialPropertyBlock mpb;
        static readonly int ColorId = Shader.PropertyToID("_Color");

        public void Launch(PaintThrower thrower, Vector3 position, Vector3 vel, Color c, bool isBucket = false)
        {
            owner = thrower;
            bucket = isBucket;
            if (baseScale == Vector3.zero) baseScale = transform.localScale;
            transform.localScale = baseScale * (isBucket ? GameSettings.Instance.bucketBlobScale : 1f);
            transform.position = position;
            velocity = vel;
            color = c;
            despawnAt = Time.time + 4f;
            active = true;
            gameObject.SetActive(true);
            if (visual != null)
            {
                if (mpb == null) mpb = new MaterialPropertyBlock();
                mpb.SetColor(ColorId, c);
                visual.SetPropertyBlock(mpb);
            }
        }

        void Update()
        {
            if (!active) return;
            if (Time.time > despawnAt) { Finish(); return; }

            float dt = Time.deltaTime;
            var s = GameSettings.Instance;
            velocity += Physics.gravity * (s.paintGravityScale * dt);
            Vector3 step = velocity * dt;
            float dist = step.magnitude;
            Vector3 pos = transform.position;

            // ¿Ha tocado a un fantasma? (sus colliders son triggers en la capa Ghost)
            if (dist > 0f && Physics.SphereCast(pos, bucket ? 0.2f : 0.05f, step / dist, out var gh, dist, Layers.GhostMask, QueryTriggerInteraction.Collide))
            {
                var g = gh.collider.GetComponentInParent<GhostController>();
                if (g != null && g.IsAlive)
                {
                    // La pintura se queda pegada en el fantasma (y no sigue volando)
                    g.AddPaint(color, gh.point, s.paintOnGhostRadius * (bucket ? 2.5f : 1f),
                               bucket ? s.bucketRevealTime : s.paintRevealTime, bucket);
                    Debug.Log($"[Espectros] Pintura: fantasma {g.Type.displayName} manchado y revelado");
                    if (AudioManager.Instance != null) AudioManager.Instance.PlayAt(SfxLibrary.GhostDie, gh.point, 0.4f, 1.8f);
                    Finish();
                    return;
                }
            }

            // ¿Ha tocado la habitación?
            if (dist > 0f && Physics.Raycast(pos, step / dist, out var hit, dist + 0.02f, Layers.OccluderMask, QueryTriggerInteraction.Ignore))
            {
                Splat(hit);
                return;
            }
            transform.position = pos + step;
        }

        void Splat(RaycastHit hit)
        {
            var s = GameSettings.Instance;
            var liquid = SurfaceLiquid.Instance;
            if (liquid != null)
            {
                // Si ha dado en la mesh, el triángulo viene en el hit; si ha dado en la caja de un mueble,
                // SurfaceLiquid busca la mesh con un rayo corto contra la normal
                if (hit.collider is MeshCollider && hit.collider.gameObject.layer == Layers.SceneMesh)
                    liquid.SpawnFromHit(hit, color, bucket ? s.bucketPaintRadius : s.paintRadius);
                else
                    liquid.Spawn(hit.point, hit.normal, color, bucket ? s.bucketPaintRadius : s.paintRadius);
            }

            // Revela a los fantasmas invisibles cerca del impacto
            // (al jefe invisible solo lo revela el cubo de pintura)
            float rr = bucket ? s.bucketRevealRadius : s.paintRevealRadius;
            foreach (var g in GhostController.All)
            {
                if (g == null || !g.IsAlive || (g.NeedsBucket && !bucket)) continue;
                if ((g.Center - hit.point).sqrMagnitude <= rr * rr)
                {
                    // Además de revelarlo, le deja una mancha en el lado del impacto (si no, se veía sin pintura)
                    Vector3 toHit = hit.point - g.Center;
                    Vector3 onGhost = g.Center + (toHit.sqrMagnitude > 0.0001f ? toHit.normalized : Vector3.up) * 0.15f * g.transform.localScale.x;
                    g.AddPaint(color, onGhost, s.paintOnGhostRadius * (bucket ? 2.5f : 1.5f),
                               bucket ? s.bucketRevealTime : s.paintRevealTime, bucket);
                }
            }

            if (AudioManager.Instance != null) AudioManager.Instance.PlayAt(SfxLibrary.GhostDie, hit.point, 0.4f, 1.6f);
            Finish();
        }

        void Finish()
        {
            active = false;
            gameObject.SetActive(false);
            if (owner != null) owner.Return(this);
        }
    }
}
