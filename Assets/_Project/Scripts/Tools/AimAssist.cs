using UnityEngine;

namespace Espectros
{
    // Ayudas de puntería para los lanzamientos con la mano (el seguimiento de manos tiembla y,
    // con movimientos rápidos, la dirección de la palma no es fiable):
    //  1. Mezcla la dirección de la mano con la de la mirada.
    //  2. Si hay un fantasma cerca de esa dirección, la desvía un poco hacia él.
    public static class AimAssist
    {
        public static Vector3 ThrowDirection(Vector3 origin, Vector3 handVelocity, System.Func<GhostController, bool> isTarget)
        {
            var s = GameSettings.Instance;
            Vector3 dir = handVelocity.sqrMagnitude > 1e-4f ? handVelocity.normalized : PlayerHead.Forward;
            dir = Vector3.Slerp(dir, PlayerHead.Forward, s.throwGazeBlend).normalized;
            return TowardsGhost(origin, dir, isTarget);
        }

        // Dirección desde 'origin' (la mano) hacia el punto que se ve en el centro de la vista (la mira):
        // así la pelota siempre va adonde miras, salga de la mano que salga
        public static Vector3 GazeDirection(Vector3 origin, System.Func<GhostController, bool> isTarget)
        {
            var head = PlayerHead.Transform;
            if (head == null) return Vector3.forward;
            Vector3 target = head.position + head.forward * 6f;
            if (Physics.Raycast(head.position, head.forward, out var hit, 10f, Layers.OccluderMask, QueryTriggerInteraction.Ignore))
                target = hit.point;
            Vector3 dir = (target - origin).normalized;
            if (Vector3.Dot(dir, head.forward) < 0.3f) dir = head.forward; // objetivo demasiado cerca o detrás de la mano
            return TowardsGhost(origin, dir, isTarget);
        }

        public static Vector3 TowardsGhost(Vector3 origin, Vector3 dir, System.Func<GhostController, bool> isTarget)
        {
            var s = GameSettings.Instance;
            GhostController best = null;
            float bestAngle = s.aimAssistAngle;
            foreach (var g in GhostController.All)
            {
                if (g == null || !g.IsAlive || (isTarget != null && !isTarget(g))) continue;
                Vector3 to = g.Center - origin;
                if (to.magnitude > 8f) continue;
                float a = Vector3.Angle(dir, to);
                if (a < bestAngle) { bestAngle = a; best = g; }
            }
            if (best == null) return dir;
            Vector3 toBest = (best.Center - origin).normalized;
            return Vector3.Slerp(dir, toBest, s.aimAssistStrength).normalized;
        }
    }
}
