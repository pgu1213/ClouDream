using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace ClouDream.LayeredClouds
{
    // Runtime half of a CloudGeographyProfile. When the column profile of the scene
    // has a geography, Play spawns its landmark islands (nothing is written to the
    // scene), starts at the launch place and offers keys for the authored places:
    //   L  return to launch      N / B  next / previous place      G  guided flight
    // The guided flight stops at any flight input. Clearing the geography field of
    // the column profile restores the default sky.
    [DisallowMultipleComponent, AddComponentMenu(""), DefaultExecutionOrder(-100)]
    public sealed class CloudVoyage : MonoBehaviour
    {
        public static CloudVoyage Active { get; private set; }
        public LayeredCloudWorld World { get; private set; }
        public CloudGeographyProfile Geography { get; private set; }
        public int CurrentPlace { get; private set; }
        public bool Touring { get; private set; }
        public int PlaceCount => Geography != null && Geography.places != null ? Geography.places.Length : 0;

        private readonly List<CloudVoyageIsland> islands = new();
        private Camera driven;
        private float savedFar = -1;
        private Behaviour controller;
        private bool controllerPaused;
        private float tourClock;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            var world = FindAnyObjectByType<LayeredCloudWorld>();
            if (world == null || world.UseLegacyRenderer || world.column == null) return;
            var geo = world.column.geography;
            if (geo == null || !geo.spawnInPlay) return;
            // Plain runtime objects: visible in the Hierarchy and gone when Play stops.
            var voyage = Spawn(world, geo, HideFlags.None);
            var cam = Camera.main;
            if (cam == null) return;
            voyage.Attach(cam);
            if (geo.startAtLaunch) voyage.GoTo(geo.launchPlace);
        }

        /// <summary>Builds the landmark islands of a geography. Edit mode callers own the result and call Release.</summary>
        public static CloudVoyage Spawn(LayeredCloudWorld world, CloudGeographyProfile geo, HideFlags flags)
        {
            if (world == null || geo == null) throw new ArgumentNullException(world == null ? nameof(world) : nameof(geo));
            var root = new GameObject("Cloud voyage") { hideFlags = flags };
            root.SetActive(false);
            var voyage = root.AddComponent<CloudVoyage>();
            voyage.World = world;
            voyage.Geography = geo;
            root.transform.position = -world.OriginOffsetMetres;
            var marks = geo.landmarks ?? Array.Empty<CloudGeographyProfile.Landmark>();
            int n = Mathf.Min(marks.Length, CloudGeographyProfile.MaxLandmarks);
            for (int i = 0; i < n; i++)
            {
                var mark = marks[i];
                Vector3 facing = Quaternion.Euler(0, mark.facingDegrees, 0) * Vector3.forward;
                if (mark.face >= 0 && mark.face < n && mark.face != i)
                {
                    var toward = Vector3.ProjectOnPlane(marks[mark.face].positionKm - mark.positionKm, Vector3.up);
                    if (toward.sqrMagnitude > 1e-6f) facing = toward.normalized;
                }
                var go = new GameObject(string.IsNullOrEmpty(mark.name) ? "Landmark " + i : mark.name) { hideFlags = flags };
                go.SetActive(false);
                go.transform.SetParent(root.transform, false);
                go.transform.localPosition = mark.positionKm * 1000;
                var island = go.AddComponent<CloudVoyageIsland>();
                island.kind = mark.kind;
                island.seed = mark.seed;
                island.facing = facing;
                island.radiusMetres = Mathf.Max(50, mark.radiusMetres);
                island.depthMetres = Mathf.Max(50, mark.depthMetres);
                island.houses = mark.houses;
                island.trees = mark.trees;
                island.treeScale = Mathf.Clamp(mark.treeScale, .5f, 12);
                island.hazePerKm = mark.hazePerKm;
                go.SetActive(true);
                voyage.islands.Add(island);
            }
            root.SetActive(true);
            return voyage;
        }

        /// <summary>Drives this camera for places and the guided flight, and extends its far clip.</summary>
        public void Attach(Camera cam)
        {
            Restore();
            driven = cam;
            if (driven == null) return;
            savedFar = driven.farClipPlane;
            driven.farClipPlane = Mathf.Max(savedFar, Geography.farClipKm * 1000);
            // The free-flight controller lives in another module; find it by name.
            controller = driven.GetComponent("EditorStyleCameraController") as Behaviour;
        }

        /// <summary>Edit mode cleanup: restores the camera and destroys the islands.</summary>
        public void Release()
        {
            Restore();
            if (Application.isPlaying) Destroy(gameObject);
            else DestroyImmediate(gameObject);
        }

        private void Restore()
        {
            StopTour();
            if (driven != null && savedFar > 0) driven.farClipPlane = savedFar;
            savedFar = -1;
            driven = null;
            controller = null;
        }

        private void OnEnable()
        {
            if (Application.isPlaying) Active = this;
        }

        private void OnDestroy()
        {
            Restore();
            if (Active == this) Active = null;
        }

        private CloudVoyageIsland Island(int index) => index >= 0 && index < islands.Count ? islands[index] : null;

        /// <summary>Camera pose of an authored place, in current scene space.</summary>
        public bool TryPose(int index, out Vector3 position, out Quaternion rotation, out float fov) =>
            Frame(index, out position, out rotation, out fov, out _);

        // A place pose and the distance to what it frames.
        private bool Frame(int index, out Vector3 position, out Quaternion rotation, out float fov, out float reach)
        {
            position = default;
            rotation = Quaternion.identity;
            fov = 0;
            reach = 0;
            if (index < 0 || index >= PlaceCount) return false;
            var p = Geography.places[index];
            Vector3 origin = World != null ? World.OriginOffsetMetres : Vector3.zero;
            var from = Island(p.from);
            var to = Island(p.to);
            Vector3 eye = from != null ? from.Lookout(p.lookoutMetres) : p.eyeKm * 1000 - origin;
            Vector3 target = to != null ? to.transform.position : p.targetKm * 1000 - origin;
            Vector3 toward = Vector3.ProjectOnPlane(target - eye, Vector3.up);
            toward = toward.sqrMagnitude > 1e-4f ? toward.normalized : Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, toward);
            position = Vector3.Lerp(eye, target, p.along) + right * p.offsetMetres.x + Vector3.up * p.offsetMetres.y
                       - Quaternion.Euler(0, p.orbitDegrees, 0) * toward * p.offsetMetres.z;
            Vector3 aim = target + Vector3.up * p.targetLiftMetres - position;
            if (aim.sqrMagnitude < 1e-4f) aim = toward;
            reach = Mathf.Max(1000, aim.magnitude);
            rotation = Quaternion.LookRotation(aim) * Quaternion.Euler(p.biasDegrees.x, p.biasDegrees.y, 0);
            // Free flight keeps no roll. Captures and Play share this exact pose.
            rotation = Quaternion.LookRotation(rotation * Vector3.forward, Vector3.up);
            fov = p.fieldOfView > 1 ? p.fieldOfView : 58;
            return true;
        }

        public void GoTo(int index)
        {
            if (driven == null || !TryPose(index, out var position, out var rotation, out float fov)) return;
            StopTour();
            CurrentPlace = index;
            // Re-enabling the controller re-reads the pose and resets its pivot.
            bool toggle = controller != null && controller.enabled;
            if (toggle) controller.enabled = false;
            driven.transform.SetPositionAndRotation(position, rotation);
            driven.fieldOfView = fov;
            if (toggle) controller.enabled = true;
            HDCamera.GetOrCreate(driven).Reset();
            Debug.Log($"Cloud voyage: {Geography.places[index].name} ({index + 1}/{PlaceCount})");
        }

        private int Step(int delta) => PlaceCount == 0 ? 0 : ((CurrentPlace + delta) % PlaceCount + PlaceCount) % PlaceCount;

        // ---- guided flight ------------------------------------------------------
        // Places are held, then left from rest; waypoints are passed at speed along
        // the chord of their neighbours, so the speed never jumps. The view turns in
        // yaw and pitch from the focus of one stop to the next, never rolls, and keeps
        // a soft pitch limit. A sharp turn away from a place happens before moving
        // off, so the flight never backs away while staring behind.
        private struct Leg
        {
            public Vector3 p0, p1, m0, m1, f0, f1;
            public Quaternion hold, turned, end;
            public Vector2 from;
            public float to0, sweep, fov0, fov1, s0, s1, dwell, turn, travel, start;
            public int place0, place1;
        }

        private struct Node
        {
            public Vector3 p, focus;
            public Quaternion rotation;
            public float fov, dwell, speed;
            public int place;
            public bool rest;
        }

        private Leg[] legs;
        private float tourLength;
        private int legsVersion = int.MinValue;
        private Vector3 legsOrigin;

        /// <summary>Total length of the guided flight in seconds, or zero without stops.</summary>
        public float TourSeconds
        {
            get
            {
                EnsureLegs();
                return tourLength;
            }
        }

        // Built once and reused until the profile or the origin changes.
        private void EnsureLegs()
        {
            Vector3 origin = World != null ? World.OriginOffsetMetres : Vector3.zero;
            if (legs != null && legsVersion == Geography.version && legsOrigin == origin) return;
            legsVersion = Geography.version;
            legsOrigin = origin;
            BuildLegs(origin);
        }

        private void BuildLegs(Vector3 origin)
        {
            var nodes = new List<Node>();
            foreach (var stop in Geography.tourStops ?? Array.Empty<CloudGeographyProfile.TourStop>())
            {
                float speed = Mathf.Max(.1f, stop.kmPerSecond > 0 ? stop.kmPerSecond : Geography.tourKmPerSecond) * 1000;
                if (stop.place >= 0)
                {
                    if (!Frame(stop.place, out var p, out var r, out float fov, out float reach)) continue;
                    nodes.Add(new Node
                    {
                        p = p, rotation = r, focus = p + r * Vector3.forward * reach, fov = fov, speed = speed, place = stop.place, rest = true,
                        dwell = stop.dwellSeconds > 0 ? stop.dwellSeconds : Geography.tourDwellSeconds
                    });
                }
                else
                {
                    Vector3 p = stop.eyeKm * 1000 - origin, focus = stop.lookKm * 1000 - origin;
                    if ((focus - p).sqrMagnitude < 1) focus = p + Vector3.forward * 1000;
                    float fov = stop.fieldOfView > 1 ? stop.fieldOfView : nodes.Count > 0 ? nodes[^1].fov : 58;
                    nodes.Add(new Node { p = p, focus = focus, rotation = Aim(Angles(focus - p)), fov = fov, speed = speed, place = -1 });
                }
            }
            if (nodes.Count > 0)
            {
                // The flight starts and ends at rest.
                var first = nodes[0];
                first.rest = true;
                nodes[0] = first;
                var last = nodes[^1];
                last.rest = true;
                nodes[^1] = last;
            }
            int count = Mathf.Max(0, nodes.Count - 1);
            legs = new Leg[count];
            float clock = 0;
            for (int i = 0; i < count; i++)
            {
                Node a = nodes[i], b = nodes[i + 1];
                float distance = Vector3.Distance(a.p, b.p);
                int rests = (a.rest ? 1 : 0) + (b.rest ? 1 : 0);
                var leg = new Leg
                {
                    p0 = a.p, p1 = b.p, f0 = a.focus, f1 = b.focus, hold = a.rotation, turned = a.rotation, end = b.rotation,
                    fov0 = a.fov, fov1 = b.fov, s0 = a.rest ? 0 : 1, s1 = b.rest ? 0 : 1,
                    dwell = a.rest ? a.dwell : 0, start = clock, place0 = a.place, place1 = b.place
                };
                leg.travel = Mathf.Max(1.5f, distance / (.5f * (a.speed + b.speed)) * (1 + .15f * rests));
                leg.m0 = a.rest ? Vector3.zero : Tangent(nodes, i) * Mathf.Min(a.speed * leg.travel, 1.6f * distance);
                leg.m1 = b.rest ? Vector3.zero : Tangent(nodes, i + 1) * Mathf.Min(b.speed * leg.travel, 1.6f * distance);
                if (a.rest)
                {
                    // Face the way out before leaving when it lies well off the view.
                    Vector3 view = Vector3.ProjectOnPlane(a.rotation * Vector3.forward, Vector3.up);
                    Vector3 way = Vector3.ProjectOnPlane(b.p - a.p, Vector3.up);
                    float angle = Vector3.Angle(view, way);
                    if (angle > 70 && way.sqrMagnitude > 1)
                    {
                        Vector2 next = Angles(b.focus - a.p), outward = Angles(way);
                        leg.turned = Aim(new Vector2(Mathf.LerpAngle(outward.x, next.x, .5f), Mathf.Clamp(next.y, -10, 10)));
                        leg.turn = Mathf.Max(1, Quaternion.Angle(a.rotation, leg.turned) / 45);
                        leg.f0 = a.p + leg.turned * Vector3.forward * 10000;
                    }
                }
                // The view leaves along the start direction and sweeps continuously toward the
                // next focus, so passing beside a focus never flips the turn.
                leg.from = Angles(leg.f0 - leg.p0);
                leg.to0 = Angles(leg.f1 - leg.p0).x;
                leg.sweep = Mathf.DeltaAngle(leg.from.x, leg.to0);
                clock += leg.dwell + leg.turn + leg.travel;
                legs[i] = leg;
            }
            tourLength = count > 0 ? clock + nodes[^1].dwell : 0;
        }

        private static Vector3 Tangent(List<Node> nodes, int i)
        {
            Vector3 chord = nodes[Mathf.Min(i + 1, nodes.Count - 1)].p - nodes[Mathf.Max(i - 1, 0)].p;
            return chord.sqrMagnitude > 1 ? chord.normalized : Vector3.zero;
        }

        /// <summary>Pose of the guided flight at a time in seconds. False outside the flight.</summary>
        public bool TourPose(float seconds, out Vector3 position, out Quaternion rotation, out float fov) =>
            TourPose(seconds, out position, out rotation, out fov, out _);

        private bool TourPose(float seconds, out Vector3 position, out Quaternion rotation, out float fov, out int place)
        {
            EnsureLegs();
            position = default;
            rotation = Quaternion.identity;
            fov = 58;
            place = -1;
            if (legs.Length == 0 || seconds < 0 || seconds > tourLength) return false;
            int i = 0;
            while (i < legs.Length - 1 && seconds >= legs[i + 1].start) i++;
            var leg = legs[i];
            float local = seconds - leg.start;
            if (local < leg.dwell + leg.turn)
            {
                position = leg.p0;
                rotation = local < leg.dwell ? leg.hold : Turn(leg.hold, leg.turned, Ease((local - leg.dwell) / leg.turn));
                fov = leg.fov0;
                place = leg.place0;
                return true;
            }
            float u = (local - leg.dwell - leg.turn) / leg.travel;
            if (u >= 1)
            {
                // The final place, held to the end.
                position = leg.p1;
                rotation = leg.end;
                fov = leg.fov1;
                place = leg.place1;
                return true;
            }
            position = Hermite(leg.p0, leg.m0, leg.p1, leg.m1, u);
            float w = Weight(u, leg.s0, leg.s1);
            Vector2 to = Angles(leg.f1 - position);
            float sweep = leg.sweep + Mathf.DeltaAngle(leg.to0, to.x);
            rotation = Aim(new Vector2(leg.from.x + w * sweep, SoftPitch(Mathf.Lerp(leg.from.y, to.y, w))));
            fov = Mathf.Lerp(leg.fov0, leg.fov1, w);
            place = u < .5f ? leg.place0 : leg.place1;
            return true;
        }

        /// <summary>Arrival time of every stop of the guided flight, with its place or -1 for a waypoint.</summary>
        public List<(float seconds, int place)> TourArrivals()
        {
            EnsureLegs();
            var list = new List<(float, int)>();
            if (legs.Length > 0) list.Add((0, legs[0].place0));
            foreach (var leg in legs) list.Add((leg.start + leg.dwell + leg.turn + leg.travel, leg.place1));
            return list;
        }

        /// <summary>Place nearest in time to a moment of the guided flight, or -1 between waypoints.</summary>
        public int TourPlace(float seconds) => TourPose(seconds, out _, out _, out _, out int place) ? place : -1;

        private static float Ease(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3 - 2 * x);
        }

        // Hermite blend with end slopes: zero eases in or out, one keeps moving.
        private static float Weight(float u, float s0, float s1)
        {
            float u2 = u * u, u3 = u2 * u;
            return -2 * u3 + 3 * u2 + s0 * (u3 - 2 * u2 + u) + s1 * (u3 - u2);
        }

        private static Vector3 Hermite(Vector3 p0, Vector3 m0, Vector3 p1, Vector3 m1, float u)
        {
            float u2 = u * u, u3 = u2 * u;
            return (2 * u3 - 3 * u2 + 1) * p0 + (u3 - 2 * u2 + u) * m0 + (-2 * u3 + 3 * u2) * p1 + (u3 - u2) * m1;
        }

        // Yaw and pitch of a direction, degrees.
        private static Vector2 Angles(Vector3 direction)
        {
            if (direction.sqrMagnitude < 1e-6f) return Vector2.zero;
            direction.Normalize();
            return new Vector2(Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg, Mathf.Asin(Mathf.Clamp(direction.y, -1, 1)) * Mathf.Rad2Deg);
        }

        private static Quaternion Aim(Vector2 angles) => Quaternion.Euler(-angles.y, angles.x, 0);

        private static Quaternion Turn(Quaternion a, Quaternion b, float t)
        {
            Vector2 x = Angles(a * Vector3.forward), y = Angles(b * Vector3.forward);
            return Aim(new Vector2(Mathf.LerpAngle(x.x, y.x, t), Mathf.Lerp(x.y, y.y, t)));
        }

        // Pitch passes unchanged up to 20 degrees and never exceeds 30.
        private static float SoftPitch(float pitch)
        {
            float a = Mathf.Abs(pitch);
            if (a <= 20) return pitch;
            float e = Mathf.Exp(-2 * (a - 20) / 10);
            return Mathf.Sign(pitch) * (20 + 10 * (1 - e) / (1 + e));
        }

        public void StartTour()
        {
            if (driven == null) return;
            EnsureLegs();
            if (legs.Length == 0) return;
            Touring = true;
            tourClock = 0;
            if (controller != null && controller.enabled)
            {
                controller.enabled = false;
                controllerPaused = true;
            }
            HDCamera.GetOrCreate(driven).Reset();
            Debug.Log($"Cloud voyage: guided flight, {TourSeconds:0} s. Any flight input takes over.");
        }

        public void StopTour()
        {
            if (!Touring) return;
            Touring = false;
            if (controllerPaused && controller != null) controller.enabled = true;
            controllerPaused = false;
        }

        private void Update()
        {
            if (World == null || Geography == null) return;
            // Turning the geography off in the column profile, or the legacy sky, ends the voyage.
            if (World.column == null || World.column.geography != Geography || World.UseLegacyRenderer)
            {
                Release();
                return;
            }
            if (transform.position != -World.OriginOffsetMetres)
            {
                // A rebased origin moves the islands; the guided flight follows on its next pose.
                transform.position = -World.OriginOffsetMetres;
            }
            if (driven == null) return;
#if ENABLE_INPUT_SYSTEM
            var keys = Keyboard.current;
            var mouse = Mouse.current;
            if (Application.isFocused && keys != null)
            {
                if (keys.lKey.wasPressedThisFrame) GoTo(Mathf.Clamp(Geography.launchPlace, 0, Mathf.Max(0, PlaceCount - 1)));
                else if (keys.nKey.wasPressedThisFrame) GoTo(Step(1));
                else if (keys.bKey.wasPressedThisFrame) GoTo(Step(-1));
                else if (keys.gKey.wasPressedThisFrame)
                {
                    if (Touring) StopTour();
                    else StartTour();
                }
                else if (Touring && TakesOver(keys, mouse)) StopTour();
            }
#endif
            if (!Touring) return;
            tourClock += Time.deltaTime;
            if (!TourPose(tourClock, out var position, out var rotation, out float fov, out int place))
            {
                // Hand back free flight at the last place, where N and B continue.
                StopTour();
                Debug.Log("Cloud voyage: guided flight finished, free flight.");
                return;
            }
            if (place >= 0) CurrentPlace = place;
            driven.transform.SetPositionAndRotation(position, rotation);
            driven.fieldOfView = fov;
        }

#if ENABLE_INPUT_SYSTEM
        private static bool TakesOver(Keyboard keys, Mouse mouse)
        {
            if (mouse != null && (mouse.rightButton.isPressed || mouse.middleButton.isPressed || mouse.scroll.ReadValue().y != 0))
                return true;
            if (keys.leftAltKey.isPressed || keys.rightAltKey.isPressed || keys.escapeKey.isPressed ||
                keys.wKey.isPressed || keys.aKey.isPressed || keys.sKey.isPressed || keys.dKey.isPressed ||
                keys.qKey.isPressed || keys.eKey.isPressed || keys.pKey.wasPressedThisFrame || keys.vKey.wasPressedThisFrame)
                return true;
            for (int i = 0; i < 9; i++)
                if (keys[(Key)((int)Key.Digit1 + i)].wasPressedThisFrame) return true;
            return false;
        }
#endif

        private void OnDrawGizmosSelected()
        {
            if (Geography == null) return;
            Vector3 origin = World != null ? World.OriginOffsetMetres : Vector3.zero;
            var saved = Gizmos.color;
            foreach (var zone in Geography.zones ?? Array.Empty<CloudGeographyProfile.Zone>())
            {
                Gizmos.color = Color.HSVToRGB((int)zone.kind / 5f, .6f, 1);
                Gizmos.matrix = Matrix4x4.TRS(zone.centreKm * 1000 - origin, Quaternion.Euler(0, zone.yawDegrees, 0), zone.radiiKm * 1000);
                Gizmos.DrawWireSphere(Vector3.zero, 1);
            }
            Gizmos.matrix = Matrix4x4.identity;
            Gizmos.color = new Color(.3f, .9f, 1f);
            foreach (var route in Geography.routes ?? Array.Empty<CloudGeographyProfile.Route>())
                for (int i = 1; i < (route.pointsKm?.Length ?? 0); i++)
                {
                    Vector2 a = route.pointsKm[i - 1], b = route.pointsKm[i];
                    float y = route.floorCeilingKm.x * 1000 + 2500;
                    Gizmos.DrawLine(new Vector3(a.x * 1000, y, a.y * 1000) - origin, new Vector3(b.x * 1000, y, b.y * 1000) - origin);
                }
            // The guided flight, sampled every half second.
            Gizmos.color = new Color(1, .85f, .3f);
            float length = TourSeconds;
            for (float t = 0; t + .5f <= length; t += .5f)
                if (TourPose(t, out var a, out _, out _) && TourPose(t + .5f, out var b, out _, out _))
                    Gizmos.DrawLine(a, b);
            Gizmos.color = saved;
        }
    }
}
