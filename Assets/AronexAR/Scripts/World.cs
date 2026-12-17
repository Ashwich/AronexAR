using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace Aronex
{
    /// <summary>
    /// The real room as solid geometry. AR plane detection finds walls (vertical planes) and tables / beds
    /// (raised horizontal planes); each gets an invisible collider on the Walls layer. Everything that moves or
    /// shoots asks this class first:
    ///  - player bullets stop at walls (they raycast the default layers, which include Walls);
    ///  - drone shots hit walls instead of the player behind them;
    ///  - zombies and drones slide along walls instead of walking through them, and lose sight of you
    ///    when a wall is between you, so hiding in another room works;
    ///  - enemies, ammo crates and coins never spawn behind a wall.
    /// In desktop test mode two virtual walls stand in the room so the same rules can be tested on a PC.
    /// </summary>
    public class World : MonoBehaviour
    {
        public const int WallLayer = 27;
        public const int WallMask = 1 << WallLayer;

        public static World I { get; private set; }
        public static int WallCount => I == null ? 0 : I.cols.Count;

        readonly Dictionary<TrackableId, BoxCollider> cols = new Dictionary<TrackableId, BoxCollider>();
        ARPlaneManager planes;
        float refreshT;
        bool desktopWalls;

        public static void Ensure()
        {
            if (I == null) new GameObject("World Geometry").AddComponent<World>();
        }

        void Awake()
        {
            I = this;
            planes = FindAnyObjectByType<ARPlaneManager>();
            // Walls as well as floors: this is what makes the room solid.
            if (planes != null) planes.requestedDetectionMode = PlaneDetectionMode.Horizontal | PlaneDetectionMode.Vertical;
        }

        void Update()
        {
            if (ARRig.I == null || !ARRig.I.Ready) return;
            if (ARRig.I.Desktop) { if (!desktopWalls && ARRig.I.HasFloor) BuildDesktopWalls(); return; }
            refreshT -= Time.deltaTime;
            if (refreshT > 0f || planes == null) return;
            refreshT = 0.5f;
            Refresh();
        }

        /// <summary>Keeps one box collider per useful plane, sized and placed to match it.</summary>
        void Refresh()
        {
            float floor = GameManager.I != null ? GameManager.I.FloorY : 0f;
            float camY = ARRig.I.Cam.transform.position.y;
            var seen = new HashSet<TrackableId>();
            foreach (var p in planes.trackables)
            {
                if (p.subsumedBy != null || p.trackingState == TrackingState.None) continue;
                bool wall = p.alignment == PlaneAlignment.Vertical;
                // A raised surface (table, bed, sofa) is an obstacle from the floor up to its top.
                bool raised = p.alignment == PlaneAlignment.HorizontalUp && p.center.y > floor + 0.3f && p.center.y < camY - 0.05f;
                if (!wall && !raised) continue;
                if (p.size.x * p.size.y < 0.15f) continue;   // too small to trust
                seen.Add(p.trackableId);
                if (!cols.TryGetValue(p.trackableId, out var bc) || bc == null)
                {
                    var go = new GameObject("Wall " + p.trackableId);
                    go.layer = WallLayer;
                    bc = go.AddComponent<BoxCollider>();
                    cols[p.trackableId] = bc;
                }
                var t = bc.transform;
                if (wall)
                {
                    // Plane space: x and z span the plane, y is its normal.
                    t.SetPositionAndRotation(p.transform.TransformPoint(new Vector3(p.centerInPlaneSpace.x, 0f, p.centerInPlaneSpace.y)), p.transform.rotation);
                    bc.size = new Vector3(p.size.x + 0.15f, 0.08f, p.size.y + 0.15f);
                    bc.center = Vector3.zero;
                }
                else
                {
                    float h = p.center.y - floor;
                    t.SetPositionAndRotation(new Vector3(p.center.x, floor + h * 0.5f, p.center.z), Quaternion.Euler(0f, p.transform.eulerAngles.y, 0f));
                    bc.size = new Vector3(p.size.x, h, p.size.y);
                    bc.center = Vector3.zero;
                }
            }
            // Drop colliders for planes that merged or vanished.
            var gone = new List<TrackableId>();
            foreach (var kv in cols) if (!seen.Contains(kv.Key)) gone.Add(kv.Key);
            foreach (var id in gone) { if (cols[id] != null) Destroy(cols[id].gameObject); cols.Remove(id); }
        }

        void BuildDesktopWalls()
        {
            desktopWalls = true;
            float y = GameManager.I.FloorY;
            var mat = Mats.Lit(new Color(0.55f, 0.6f, 0.68f));
            int i = 0;
            foreach (var (pos, size) in new[] {
                (new Vector3(3.2f, 1.2f, 4.5f), new Vector3(4f, 2.4f, 0.15f)),
                (new Vector3(-4f, 1.2f, 1f), new Vector3(0.15f, 2.4f, 5f)) })
            {
                var w = GameObject.CreatePrimitive(PrimitiveType.Cube);
                w.name = "Desktop Wall";
                w.layer = WallLayer;
                w.transform.position = pos + Vector3.up * y;
                w.transform.localScale = size;
                w.GetComponent<Renderer>().sharedMaterial = mat;
                cols[new TrackableId((ulong)(900 + i), 1)] = w.GetComponent<BoxCollider>();
                i++;
            }
        }

        // ---------------- queries ----------------

        /// <summary>True when a wall or table is between a and b.</summary>
        public static bool Blocked(Vector3 a, Vector3 b) =>
            Physics.Linecast(a, b, WallMask, QueryTriggerInteraction.Ignore);

        public static bool Blocked(Vector3 a, Vector3 b, out RaycastHit hit) =>
            Physics.Linecast(a, b, out hit, WallMask, QueryTriggerInteraction.Ignore);

        /// <summary>Moves a body by delta but never through a wall: it slides along it instead.</summary>
        public static Vector3 Slide(Vector3 pos, Vector3 delta, float radius, float height)
        {
            if (delta.sqrMagnitude < 1e-8f || WallCount == 0) return pos + delta;
            Vector3 origin = pos + Vector3.up * height;
            float len = delta.magnitude;
            if (!Physics.SphereCast(origin, radius, delta / len, out var hit, len + 0.02f, WallMask, QueryTriggerInteraction.Ignore))
                return pos + delta;
            Vector3 n = hit.normal; n.y = 0f;
            if (n.sqrMagnitude < 1e-4f) return pos;
            n.Normalize();
            Vector3 along = delta - n * Vector3.Dot(delta, n);   // slide along the wall
            float allowed = Mathf.Max(0f, hit.distance - 0.02f);
            Vector3 p = pos + delta / len * allowed;
            if (along.sqrMagnitude > 1e-8f &&
                !Physics.SphereCast(p + Vector3.up * height, radius, along.normalized, out _, along.magnitude + 0.02f, WallMask, QueryTriggerInteraction.Ignore))
                p += along;
            return p;
        }

        /// <summary>Pushes a point out of any wall it ended up inside (a wall can appear under an enemy).</summary>
        public static Vector3 Depenetrate(Vector3 pos, float radius, float height)
        {
            if (WallCount == 0) return pos;
            Vector3 c = pos + Vector3.up * height;
            foreach (var col in Physics.OverlapSphere(c, radius, WallMask, QueryTriggerInteraction.Ignore))
            {
                Vector3 closest = col.ClosestPoint(c);
                Vector3 d = c - closest; d.y = 0f;
                if (d.sqrMagnitude < 1e-6f) continue;
                pos += d.normalized * (radius - d.magnitude);
            }
            return pos;
        }

        /// <summary>
        /// A floor point roughly in direction dir from the player, between minDist and maxDist, that the player
        /// can see (no wall in between) and that is not inside furniture. Falls back to the nearest free spot.
        /// </summary>
        public static Vector3 OpenPoint(Vector3 eye, Vector3 dir, float minDist, float maxDist, float floorY, float arc, int tries = 14)
        {
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.01f) dir = Vector3.forward;
            dir.Normalize();
            Vector3 best = eye + dir * minDist;
            float bestRoom = -1f;
            for (int i = 0; i < tries; i++)
            {
                Vector3 d = i == 0 ? dir : Quaternion.Euler(0f, Random.Range(-arc, arc), 0f) * dir;
                float want = Random.Range(minDist, maxDist);
                Vector3 from = new Vector3(eye.x, floorY + 1f, eye.z);
                float room = maxDist + 1f;
                if (WallCount > 0 && Physics.SphereCast(from, 0.3f, d, out var hit, maxDist + 1f, WallMask, QueryTriggerInteraction.Ignore))
                    room = hit.distance - 0.5f;
                float dist = Mathf.Min(want, room);
                Vector3 p = from + d * Mathf.Max(0.5f, dist);
                p.y = floorY;
                bool inside = WallCount > 0 && Physics.CheckSphere(p + Vector3.up * 0.5f, 0.3f, WallMask, QueryTriggerInteraction.Ignore);
                if (!inside && dist >= minDist * 0.8f) return p;
                if (!inside && dist > bestRoom) { bestRoom = dist; best = p; }
            }
            best.y = floorY;
            return best;
        }
    }
}
