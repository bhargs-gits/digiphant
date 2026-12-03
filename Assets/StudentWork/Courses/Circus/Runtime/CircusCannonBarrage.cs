using UnityEngine;

namespace ABA.Circus
{
    [DefaultExecutionOrder(1200)]
    public sealed class CircusCannonBarrage : MonoBehaviour
    {
        public Transform target;
        public Transform[] aimPivots;
        public Transform[] muzzles;
        public ParticleSystem confetti;
        public float targetHeight = 2f;

        const float SaluteInterval = 1.2f;
        const float FlightTime = 1.15f;
        public const float GravityScale = .65f;
        static readonly Color[] PaperColors =
        {
            new Color(1f, .72f, .28f),
            new Color(.95f, .29f, .22f),
            new Color(.29f, .79f, .69f),
            new Color(1f, .9f, .66f),
        };

        int nextSide;
        float nextShot;

        void OnEnable() => nextShot = Time.time + .8f;

        void LateUpdate()
        {
            if (!target || !confetti || aimPivots == null || muzzles == null) return;

            Vector3 localTarget = transform.InverseTransformPoint(target.position);
            if (Mathf.Abs(localTarget.x) > 5f) return;

            // Left and right mounts are stored as adjacent pairs along the ring.
            int best = -1;
            float nearest = 13f;
            for (int i = 0; i < aimPivots.Length && i < muzzles.Length; i++)
            {
                var barrel = aimPivots[i];
                if (!barrel || !muzzles[i]) continue;
                Vector3 mount = transform.InverseTransformPoint(barrel.position);
                float distance = Mathf.Abs(localTarget.z - mount.z);
                if (distance >= 13f) continue;

                Vector3 velocity = LaunchVelocity(barrel.position, localTarget, mount);
                Quaternion aim = Quaternion.LookRotation(velocity, Vector3.up);
                barrel.rotation = Quaternion.Slerp(barrel.rotation, aim, 1 - Mathf.Exp(-8f * Time.deltaTime));
                if (i % 2 == nextSide && distance < nearest)
                {
                    nearest = distance;
                    best = i;
                }
            }

            if (best < 0 || Time.time < nextShot) return;
            Fire(muzzles[best]);
            nextSide = 1 - nextSide;
            nextShot = Time.time + SaluteInterval;
        }

        Vector3 LaunchVelocity(Vector3 origin, Vector3 localTarget, Vector3 mount)
        {
            // Send the paper above and to the side of the rope, within view of the elephant.
            Vector3 destination = transform.TransformPoint(new Vector3(
                Mathf.Sign(mount.x) * 2.7f,
                localTarget.y + targetHeight + .8f,
                Mathf.Clamp(localTarget.z + 2.8f, mount.z - 7f, mount.z + 7f)));
            return (destination - origin) / FlightTime - Physics.gravity * (.5f * GravityScale * FlightTime);
        }

        void Fire(Transform muzzle)
        {
            if (!confetti.isPlaying) confetti.Play();
            Vector3 position = muzzle.position;
            Vector3 direction = muzzle.forward;
            float speed = LaunchVelocity(position, transform.InverseTransformPoint(target.position),
                transform.InverseTransformPoint(muzzle.position)).magnitude;

            confetti.Emit(new ParticleSystem.EmitParams
            {
                position = position,
                velocity = direction * 1.5f,
                startColor = new Color(1f, .83f, .46f),
                startSize = .64f,
                startLifetime = .09f,
                rotation = 45f,
            }, 1);

            for (int i = 0; i < 42; i++)
            {
                confetti.Emit(new ParticleSystem.EmitParams
                {
                    position = position,
                    velocity = direction * (speed * Random.Range(.83f, 1.07f)) + Random.insideUnitSphere * 2.5f,
                    startColor = PaperColors[i % PaperColors.Length],
                    startSize = Random.Range(.085f, .21f),
                    startLifetime = Random.Range(1.55f, 2.3f),
                    rotation = Random.Range(0f, 360f),
                    angularVelocity = Random.Range(-330f, 330f),
                }, 1);
            }
        }

        void OnDisable()
        {
            if (confetti) confetti.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
    }
}
