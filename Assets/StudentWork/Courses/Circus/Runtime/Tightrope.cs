using DigiPhant;
using UnityEngine;

namespace ABA.Circus
{
    /// <summary>
    /// The tightrope: balance, wind and falling. Works in this object's local space (the course),
    /// with the rope running along +Z at x = 0.
    ///
    /// While the elephant is over the rope, steering no longer turns it: leaning shifts its weight
    /// sideways instead, so the performer leans against the wind. Off-centre it slowly tips further
    /// (it's a rope), it rolls and the rope sways. Past <see cref="fallDistance"/> it falls, the
    /// screen fades and it starts again on the start platform.
    ///
    /// Gusts are announced first: the streamers on the windward side lift and an arrow appears,
    /// then the gust pushes the elephant toward the other side.
    ///
    /// Runs after DigiPhant (which moves the elephant) and CircusPath, before CircusCamera.
    /// It does not change any DigiPhant setting or mapping.
    /// </summary>
    [ExecuteAlways]
    [DefaultExecutionOrder(1050)]
    public class Tightrope : MonoBehaviour
    {
        public enum Wind { Calm, Warning, Gust }

        public Transform travelRoot;
        public DigiPhantLocomotion locomotion;
        public CircusCamera director;

        [Header("Rope (course space)")]
        public float ropeStart = 5;
        public float ropeEnd = 45;
        [Tooltip("Height of the top of the rope: where the elephant's feet are.")]
        public float ropeTop;
        [Min(.02f)] public float ropeRadius = .14f;
        [Tooltip("Dip with no load.")]
        public float restSag = .08f;
        [Tooltip("Extra dip under the elephant at the middle of the rope.")]
        public float loadSag = .35f;
        public MeshFilter ropeMesh;

        [Header("Balance")]
        [Tooltip("How far off the centre line (units) before the elephant falls.")]
        [Min(.2f)] public float fallDistance = 1.6f;
        [Tooltip("Below this distance off-centre the elephant is steady.")]
        [Min(0)] public float wobbleStart = .5f;
        [Tooltip("Sideways speed (units/s) at full lean.")]
        [Min(0)] public float balanceSpeed = 2.6f;
        [Tooltip("How strongly a lean counts: above 1, a partial lean already gives the full sideways speed.")]
        [Min(.1f)] public float leanGain = 1.8f;
        [Tooltip("How quickly being off-centre tips the elephant further (per second).")]
        [Min(0)] public float instability = .12f;
        [Tooltip("Roll (degrees) when just about to fall.")]
        [Range(0, 45)] public float maxRoll = 18;
        [Tooltip("How much of the elephant's roll tilts the camera.")]
        [Range(0, 1)] public float cameraTilt = 0;

        [Header("Wind")]
        public bool windEnabled = true;
        [Tooltip("Peak sideways push of a gust (units/s).")]
        [Min(0)] public float gustStrength = .45f;
        [Min(0)] public float warningSeconds = 1.6f;
        [Min(.1f)] public float gustSeconds = 1.6f;
        [Min(0)] public float minPause = 4, maxPause = 6;
        [Tooltip("Calm time after stepping onto the rope before the first gust.")]
        [Min(0)] public float firstGustAfter = 4;
        [Tooltip("Chance that the next gust comes from the other side.")]
        [Range(0, 1)] public float flipChance = .5f;
        [Tooltip("Extra gust strength per unit/s the elephant walks along the rope (0.08: walking ~1.15x, running ~1.35x).")]
        [Min(0)] public float gustPerSpeed = .08f;
        [Tooltip("How much walking speed shortens the calm between gusts, per unit/s.")]
        [Min(0)] public float pauseShrinkPerSpeed = .05f;
        [Tooltip("No new gust starts this close to the far platform.")]
        [Min(0)] public float noGustNearEnd = 4;

        [Header("Fall")]
        [Min(.5f)] public float fallSeconds = 2.2f;
        [Min(.05f)] public float fadeSeconds = .6f;
        public string fallMessage = "The wind won! Back to the start.";

        [Header("Streamers (wind warning)")]
        public MeshFilter streamerMesh;
        public float streamerSide = 5.5f;
        public float streamerHeight = 7;
        [Min(.5f)] public float streamerSpacing = 3;
        [Min(.2f)] public float streamerLength = 2.6f;
        [Min(.05f)] public float streamerWidth = .75f;
        public MeshFilter streakMesh;
        [Range(0, 64)] public int streakCount = 28;

        // State, readable by the camera and for debugging.
        public bool OnRope { get; private set; }
        public bool Falling { get; private set; }
        public float Drift { get; private set; }
        public float Roll { get; private set; }
        public Wind WindState { get; private set; }
        /// <summary>+1: the wind blows toward +x (from the left, seen from behind). -1: toward -x.</summary>
        public int WindDirection { get; private set; } = 1;
        public Vector3 FallCameraPosition { get; private set; }
        /// <summary>Smoothed walking speed along the rope (units/s, never negative): the faster, the stronger the wind.</summary>
        public float RopeSpeed { get; private set; }

        Vector3 startPosition;
        Quaternion startRotation;
        bool started;
        float setYaw, baseYaw, windTimer, nextGust, fallTimer, fadeIn, push;
        float streamerWindward, streamerLeeward, streakAmount;
        Vector2 ropeLoad, ropeLoadVelocity;
        float ropeLoadZ, lastZ, gustPower = 1;
        Mesh rope, streamers, streaks;
        StreakState[] streakStates;
        Texture2D white;

        struct StreakState { public float x, y, z, length, speed; }

        void OnEnable()
        {
            ropeLoadZ = (ropeStart + ropeEnd) * .5f;
            BuildRope();
            BuildStreamers(0);
            BuildStreaks(0);
        }

        /// <summary>Rebuild the rope, streamers and wind streaks at rest (used by the scene builder).</summary>
        public void RebuildMeshes()
        {
            BuildRope();
            BuildStreamers(0);
            BuildStreaks(0);
        }

        void OnValidate()
        {
            if (!isActiveAndEnabled) return;
            BuildRope();
            BuildStreamers(0);
        }

        void Start()
        {
            if (!Application.isPlaying || !travelRoot) return;
            startPosition = travelRoot.position;
            startRotation = travelRoot.rotation;
            started = true;
        }

        void LateUpdate()
        {
            if (!Application.isPlaying || !started) return;
            float dt = Time.deltaTime;
            if (dt <= 0) return;

            if (Falling) UpdateFall(dt);
            else UpdateBalance(dt);
            if (fadeIn > 0) fadeIn -= dt;

            UpdateRopeLoad(dt);
            BuildRope();
            UpdateWindVisuals(dt);
        }

        // ------------------------------------------------------------------ balance

        void UpdateBalance(float dt)
        {
            Vector3 local = transform.InverseTransformPoint(travelRoot.position);
            float yaw = Mathf.DeltaAngle(transform.eulerAngles.y, travelRoot.eulerAngles.y);
            bool over = local.z > ropeStart + .3f && local.z < ropeEnd - .3f;

            if (over && !OnRope)
            {
                OnRope = true;
                Drift = local.x;
                setYaw = baseYaw = yaw;
                WindState = Wind.Calm;
                nextGust = Time.time + firstGustAfter;
                lastZ = local.z;
                RopeSpeed = 0;
            }
            else if (!over && OnRope)
            {
                OnRope = false;
                WindState = Wind.Calm;
                push = 0;
            }

            if (!OnRope)
            {
                // Off the rope: steer normally; settle any leftover roll.
                Roll = Mathf.MoveTowards(Roll, 0, 60 * dt);
                if (Mathf.Abs(Roll) > .01f)
                    travelRoot.rotation = transform.rotation * Quaternion.Euler(0, yaw, Roll);
                return;
            }

            // Steering since last frame tells us how hard the performer is leaning.
            float turnRate = locomotion ? Mathf.Max(1, locomotion.turnDegreesPerSecond) : 60;
            float lean = Mathf.Clamp(Mathf.DeltaAngle(setYaw, yaw) / (turnRate * Mathf.Min(dt, .1f)) * leanGain, -1, 1);

            float speed = Mathf.Max(0, (local.z - lastZ) / dt);
            lastZ = local.z;
            RopeSpeed = Mathf.Lerp(RopeSpeed, speed, 1 - Mathf.Exp(-4 * dt));

            UpdateWind(dt, local.z);
            Drift += (lean * balanceSpeed + push + Drift * instability) * dt;

            float off = Mathf.Abs(Drift);
            float shaky = Mathf.InverseLerp(wobbleStart, fallDistance, off);
            float wobble = Mathf.Sin(Time.time * 7.3f) * 5 * shaky * shaky + Mathf.Sin(Time.time * 2.1f) * 1.5f * shaky;
            Roll = -Drift / fallDistance * maxRoll + wobble;
            baseYaw = Mathf.MoveTowards(baseYaw, 0, 90 * dt);
            float visualYaw = baseYaw + Mathf.Sin(Time.time * 3.1f) * 2 * shaky;

            if (off > fallDistance)
            {
                StartFall(local);
                return;
            }

            float dip = Dip(local.z);
            Vector3 placed = new Vector3(Drift, -dip, local.z);
            travelRoot.SetPositionAndRotation(transform.TransformPoint(placed), transform.rotation * Quaternion.Euler(0, visualYaw, Roll));
            setYaw = visualYaw;
        }

        float Dip(float z)
        {
            float t = Mathf.InverseLerp(ropeStart, ropeEnd, z);
            return loadSag * Mathf.Sin(Mathf.PI * t);
        }

        void UpdateWind(float dt, float z)
        {
            if (!windEnabled) { WindState = Wind.Calm; push = 0; return; }
            windTimer += dt;
            switch (WindState)
            {
                case Wind.Calm:
                    push = 0;
                    if (Time.time >= nextGust && z < ropeEnd - noGustNearEnd)
                    {
                        WindState = Wind.Warning;
                        if (Random.value < flipChance) WindDirection = -WindDirection;
                        windTimer = 0;
                    }
                    break;
                case Wind.Warning:
                    push = 0;
                    if (windTimer >= warningSeconds)
                    {
                        WindState = Wind.Gust;
                        windTimer = 0;
                        gustPower = 1;
                    }
                    break;
                case Wind.Gust:
                    // The faster the elephant goes, the harder this gust pushes. It can only build
                    // during a gust, so slowing down mid-gust doesn't instantly make it gentle.
                    gustPower = Mathf.Max(gustPower, 1 + gustPerSpeed * RopeSpeed);
                    push = WindDirection * gustStrength * gustPower * GustEnvelope;
                    if (windTimer >= gustSeconds)
                    {
                        WindState = Wind.Calm;
                        push = 0;
                        float pause = Random.Range(minPause, Mathf.Max(minPause, maxPause));
                        nextGust = Time.time + pause / (1 + pauseShrinkPerSpeed * RopeSpeed);
                    }
                    break;
            }
        }

        float GustEnvelope => WindState == Wind.Gust ? Mathf.Sin(Mathf.PI * Mathf.Clamp01(windTimer / gustSeconds)) : 0;

        // ------------------------------------------------------------------ fall

        void StartFall(Vector3 local)
        {
            Falling = true;
            fallTimer = 0;
            fallFrom = local;
            fallSide = Drift >= 0 ? 1 : -1;
            WindState = Wind.Calm;
            push = 0;
            var cam = director && director.targetCamera ? director.targetCamera : Camera.main;
            FallCameraPosition = cam ? cam.transform.position : transform.position;
            // Let the rope spring back from where the elephant left it.
            ropeLoadVelocity = new Vector2(fallSide * 2, 3);
        }

        Vector3 fallFrom;
        int fallSide;

        void UpdateFall(float dt)
        {
            fallTimer += dt;
            float t = fallTimer;
            Vector3 p = fallFrom + new Vector3(fallSide * (1.2f * t + .6f * t * t), -.5f * 13f * t * t, .4f * t);
            Roll = Mathf.Lerp(Roll, -fallSide * 85, 1 - Mathf.Exp(-3 * dt));
            travelRoot.SetPositionAndRotation(transform.TransformPoint(p), transform.rotation * Quaternion.Euler(t * 8 * fallSide, setYaw, Roll));
            if (fallTimer >= fallSeconds) ResetToStart();
        }

        /// <summary>Forget the rope: stop any balance, wind or fall, without moving the elephant
        /// (for jumping it somewhere else on the course).</summary>
        public void Cancel()
        {
            Falling = false;
            OnRope = false;
            Drift = Roll = setYaw = baseYaw = push = 0;
            WindState = Wind.Calm;
            fadeIn = 0;
        }

        void ResetToStart()
        {
            Cancel();
            travelRoot.SetPositionAndRotation(startPosition, startRotation);
            if (locomotion) locomotion.StopMotion();
            if (director) director.Snap();
            fadeIn = fadeSeconds;
        }

        /// <summary>0 = clear, 1 = black.</summary>
        public float Fade
        {
            get
            {
                if (Falling) return Mathf.Clamp01((fallTimer - (fallSeconds - fadeSeconds)) / fadeSeconds);
                return Mathf.Clamp01(fadeIn / fadeSeconds);
            }
        }

        /// <summary>Extra camera roll in degrees (horizon tilt while wobbling).</summary>
        public float CameraRoll => Falling ? 0 : Roll * cameraTilt;

        // ------------------------------------------------------------------ rope

        void UpdateRopeLoad(float dt)
        {
            if (OnRope && !Falling)
            {
                Vector3 local = transform.InverseTransformPoint(travelRoot.position);
                var target = new Vector2(Drift, -Dip(local.z));
                ropeLoadVelocity = (target - ropeLoad) / dt;
                ropeLoad = target;
                ropeLoadZ = local.z;
            }
            else
            {
                // Damped spring back to rest: the rope keeps swinging for a moment after a fall.
                const float stiffness = 40, damping = 2.2f;
                ropeLoadVelocity += (-ropeLoad * stiffness - ropeLoadVelocity * damping) * dt;
                ropeLoad += ropeLoadVelocity * dt;
            }
        }

        void BuildRope()
        {
            if (!ropeMesh) return;
            if (!rope) { rope = new Mesh { name = "Tightrope (generated)", hideFlags = HideFlags.DontSave }; rope.MarkDynamic(); }
            const int segments = 96, sides = 10;
            var v = new Vector3[(segments + 1) * (sides + 1)];
            var n = new Vector3[v.Length];
            var uv = new Vector2[v.Length];
            var tris = new int[segments * sides * 6];
            float length = ropeEnd - ropeStart;
            float loadZ = Mathf.Clamp(ropeLoadZ, ropeStart + .01f, ropeEnd - .01f);
            Vector3 Point(float z)
            {
                float u = Mathf.InverseLerp(ropeStart, ropeEnd, z);
                float shape = z < loadZ ? (z - ropeStart) / (loadZ - ropeStart) : (ropeEnd - z) / (ropeEnd - loadZ);
                float sag = restSag * 4 * u * (1 - u);
                return new Vector3(ropeLoad.x * shape, ropeTop - ropeRadius - sag + ropeLoad.y * shape, z);
            }
            int i = 0, t = 0;
            for (int s = 0; s <= segments; s++)
            {
                float z = ropeStart + length * s / segments;
                Vector3 p = Point(z);
                Vector3 tangent = (Point(Mathf.Min(ropeEnd, z + .1f)) - Point(Mathf.Max(ropeStart, z - .1f))).normalized;
                Vector3 side = Vector3.Cross(Vector3.up, tangent).normalized;
                Vector3 up = Vector3.Cross(tangent, side);
                for (int k = 0; k <= sides; k++)
                {
                    float a = Mathf.PI * 2 * k / sides;
                    Vector3 dir = side * Mathf.Cos(a) + up * Mathf.Sin(a);
                    v[i] = p + dir * ropeRadius;
                    n[i] = dir;
                    // Twisted strands: U runs along the rope with a spiral.
                    uv[i] = new Vector2((float)k / sides, z / (ropeRadius * 6) + (float)k / sides);
                    i++;
                }
            }
            for (int s = 0; s < segments; s++)
                for (int k = 0; k < sides; k++)
                {
                    int a = s * (sides + 1) + k, b = a + sides + 1;
                    tris[t++] = a; tris[t++] = a + 1; tris[t++] = b;
                    tris[t++] = b; tris[t++] = a + 1; tris[t++] = b + 1;
                }
            rope.Clear();
            rope.vertices = v;
            rope.normals = n;
            rope.uv = uv;
            rope.triangles = tris;
            rope.RecalculateBounds();
            ropeMesh.sharedMesh = rope;
        }

        // ------------------------------------------------------------------ wind visuals

        void UpdateWindVisuals(float dt)
        {
            float blend = 1 - Mathf.Exp(-5 * dt);
            float windward = WindState == Wind.Warning ? .75f : WindState == Wind.Gust ? GustEnvelope : 0;
            float leeward = WindState == Wind.Warning ? .1f : WindState == Wind.Gust ? GustEnvelope : 0;
            streamerWindward = Mathf.Lerp(streamerWindward, windward, blend);
            streamerLeeward = Mathf.Lerp(streamerLeeward, leeward, blend);
            streakAmount = WindState == Wind.Gust ? GustEnvelope : Mathf.MoveTowards(streakAmount, 0, dt * 2);
            BuildStreamers(Time.time);
            BuildStreaks(dt);
        }

        void BuildStreamers(float time)
        {
            if (!streamerMesh) return;
            if (!streamers) { streamers = new Mesh { name = "Streamers (generated)", hideFlags = HideFlags.DontSave }; streamers.MarkDynamic(); }
            const int rows = 8;
            int perSide = Mathf.Max(1, Mathf.FloorToInt((ropeEnd - ropeStart - 2) / streamerSpacing) + 1);
            int count = perSide * 2;
            var v = new Vector3[count * (rows + 1) * 2];
            var uv = new Vector2[v.Length];
            var n = new Vector3[v.Length];
            var tris = new int[count * rows * 6];
            int vi = 0, ti = 0;
            for (int s = 0; s < 2; s++)
            {
                int side = s == 0 ? -1 : 1;
                // The windward side is the side the wind comes from.
                bool windward = side == -WindDirection;
                float amount = windward ? streamerWindward : streamerLeeward;
                for (int j = 0; j < perSide; j++)
                {
                    float seed = j * 1.7f + s * 5.3f;
                    Vector3 p = new Vector3(side * streamerSide, streamerHeight, ropeStart + 1 + j * streamerSpacing);
                    float segment = streamerLength / rows;
                    int first = vi;
                    for (int k = 0; k <= rows; k++)
                    {
                        float along = (float)k / rows;
                        float sway = Mathf.Sin(time * 1.3f + seed) * 4 * (1 - amount);
                        float bend = WindDirection * amount * (45 + 30 * along);
                        float theta = (sway + bend) * Mathf.Deg2Rad;
                        Vector3 across = new Vector3(Mathf.Cos(theta), Mathf.Sin(theta), 0);
                        float flutter = (.04f + .3f * amount) * along * Mathf.Sin(time * (3 + 11 * amount) + k * 1.1f + seed);
                        float width = streamerWidth * (1 - along * .92f);
                        Vector3 c = p + new Vector3(0, 0, flutter);
                        v[vi] = c - across * width * .5f;
                        v[vi + 1] = c + across * width * .5f;
                        uv[vi] = new Vector2(0, along);
                        uv[vi + 1] = new Vector2(1, along);
                        n[vi] = n[vi + 1] = Vector3.back;
                        vi += 2;
                        p += new Vector3(Mathf.Sin(theta), -Mathf.Cos(theta), 0) * segment;
                    }
                    for (int k = 0; k < rows; k++)
                    {
                        int a = first + k * 2;
                        tris[ti++] = a; tris[ti++] = a + 2; tris[ti++] = a + 1;
                        tris[ti++] = a + 1; tris[ti++] = a + 2; tris[ti++] = a + 3;
                    }
                }
            }
            streamers.Clear();
            streamers.vertices = v;
            streamers.normals = n;
            streamers.uv = uv;
            streamers.triangles = tris;
            streamers.RecalculateBounds();
            streamerMesh.sharedMesh = streamers;
        }

        void BuildStreaks(float dt)
        {
            if (!streakMesh) return;
            if (!streaks) { streaks = new Mesh { name = "Wind streaks (generated)", hideFlags = HideFlags.DontSave }; streaks.MarkDynamic(); }
            if (streakStates == null || streakStates.Length != streakCount)
            {
                streakStates = new StreakState[streakCount];
                for (int i = 0; i < streakCount; i++) streakStates[i] = NewStreak(true);
            }
            var v = new Vector3[streakCount * 4];
            var n = new Vector3[v.Length];
            var uv = new Vector2[v.Length];
            var tris = new int[streakCount * 6];
            int visible = Mathf.RoundToInt(streakCount * Mathf.Clamp01(streakAmount * 1.4f));
            for (int i = 0; i < streakCount; i++)
            {
                ref var s = ref streakStates[i];
                s.x += WindDirection * s.speed * dt;
                if (Mathf.Abs(s.x) > 16) s = NewStreak(false);
                float h = i < visible ? .035f : 0;
                float x0 = s.x - WindDirection * s.length, x1 = s.x;
                int a = i * 4;
                v[a] = new Vector3(x0, s.y - h, s.z);
                v[a + 1] = new Vector3(x1, s.y - h, s.z);
                v[a + 2] = new Vector3(x1, s.y + h, s.z);
                v[a + 3] = new Vector3(x0, s.y + h, s.z);
                n[a] = n[a + 1] = n[a + 2] = n[a + 3] = Vector3.back;
                int t = i * 6;
                tris[t] = a; tris[t + 1] = a + 2; tris[t + 2] = a + 1;
                tris[t + 3] = a; tris[t + 4] = a + 3; tris[t + 5] = a + 2;
            }
            streaks.Clear();
            streaks.vertices = v;
            streaks.normals = n;
            streaks.uv = uv;
            streaks.triangles = tris;
            streaks.bounds = new Bounds(new Vector3(0, ropeTop + 3, (ropeStart + ropeEnd) * .5f), new Vector3(40, 20, 80));
            streakMesh.sharedMesh = streaks;
        }

        StreakState NewStreak(bool anywhere)
        {
            float z = travelRoot ? transform.InverseTransformPoint(travelRoot.position).z : (ropeStart + ropeEnd) * .5f;
            return new StreakState
            {
                x = anywhere ? Random.Range(-16f, 16f) : -WindDirection * Random.Range(12f, 16f),
                y = ropeTop + Random.Range(-1.5f, 7.5f),
                z = z + Random.Range(-3f, 20f),
                length = Random.Range(1.2f, 3.2f),
                speed = Random.Range(14f, 22f),
            };
        }

        // ------------------------------------------------------------------ previews and HUD

        /// <summary>Editor previews: pose the elephant, rope and wind without playing.</summary>
        public void PreviewPose(float z, float drift, Wind wind, int direction, float progress)
        {
            if (!travelRoot) return;
            Drift = drift;
            WindState = wind;
            WindDirection = direction;
            windTimer = wind == Wind.Gust ? gustSeconds * progress : warningSeconds * progress;
            OnRope = z > ropeStart && z < ropeEnd;
            float shaky = Mathf.InverseLerp(wobbleStart, fallDistance, Mathf.Abs(drift));
            Roll = OnRope ? -drift / fallDistance * maxRoll : 0;
            float dip = OnRope ? Dip(z) : 0;
            travelRoot.SetPositionAndRotation(transform.TransformPoint(new Vector3(OnRope ? drift : 0, -dip, z)), transform.rotation * Quaternion.Euler(0, 0, Roll));
            ropeLoad = OnRope ? new Vector2(drift, -dip) : Vector2.zero;
            ropeLoadZ = z;
            streamerWindward = wind == Wind.Warning ? .75f : wind == Wind.Gust ? GustEnvelope : 0;
            streamerLeeward = wind == Wind.Warning ? .1f : wind == Wind.Gust ? GustEnvelope : 0;
            streakAmount = GustEnvelope;
            streakStates = null;
            BuildRope();
            BuildStreamers(shaky * 3 + z);
            BuildStreaks(0);
        }

        void OnGUI()
        {
            if (!Application.isPlaying) return;
            if (!white) { white = new Texture2D(1, 1); white.SetPixel(0, 0, Color.white); white.Apply(); }

            if (OnRope && !Falling && WindState != Wind.Calm)
            {
                float pulse = WindState == Wind.Warning ? .6f + .4f * Mathf.Sin(Time.time * 12) : 1;
                var style = new GUIStyle(GUI.skin.label)
                {
                    fontSize = Mathf.RoundToInt(Screen.height * .05f),
                    alignment = TextAnchor.MiddleCenter,
                    fontStyle = FontStyle.Bold,
                };
                string arrow = WindDirection > 0 ? "WIND  →  →  →" : "←  ←  ←  WIND";
                GUI.color = new Color(1, .93f, .75f, pulse);
                GUI.Label(new Rect(0, Screen.height * .06f, Screen.width, Screen.height * .1f), arrow, style);
            }

            float fade = Fade;
            if (fade > 0)
            {
                GUI.color = new Color(0, 0, 0, fade);
                GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), white);
                if (Falling && fade > .3f)
                {
                    var style = new GUIStyle(GUI.skin.label)
                    {
                        fontSize = Mathf.RoundToInt(Screen.height * .045f),
                        alignment = TextAnchor.MiddleCenter,
                    };
                    GUI.color = new Color(1, .9f, .8f, fade);
                    GUI.Label(new Rect(0, 0, Screen.width, Screen.height), fallMessage, style);
                }
            }
            GUI.color = Color.white;
        }
    }
}
