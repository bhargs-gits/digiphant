using UnityEngine;

namespace ABA.Circus
{
    /// <summary>
    /// Makes the elephant read as a stop-motion puppet without changing how it moves.
    ///
    /// Stepped pose: the legs, trunk and ears only update <see cref="framesPerSecond"/> times a
    /// second (12 is classic stop motion, "on twos"), and hold still in between. The elephant
    /// still travels smoothly, so steering, the tightrope and the camera all work as before.
    ///
    /// Boil: every new pose nudges the clay's fingerprints a little, as if an animator touched
    /// the puppet between frames. Needs a material with a detail map (see StopMotionElephant).
    ///
    /// Runs after everything that animates or moves the elephant.
    /// </summary>
    [DefaultExecutionOrder(5000)]
    public class StopMotionPuppet : MonoBehaviour
    {
        [Tooltip("The elephant's skinned mesh. Its bones are the ones held between frames.")]
        public SkinnedMeshRenderer puppet;

        [Tooltip("Hold each pose between frames, like stop motion. Off: smooth animation.")]
        public bool stepPose = true;
        [Tooltip("New poses per second. 12 is classic stop motion; lower is choppier.")]
        [Range(4, 30)] public float framesPerSecond = 12;

        [Tooltip("Nudge the clay's fingerprints a little with every new pose.")]
        public bool boil = true;
        [Tooltip("How far the fingerprints move each frame (fraction of the detail texture).")]
        [Range(0, .1f)] public float boilAmount = .02f;

        static readonly int DetailST = Shader.PropertyToID("_DetailAlbedoMap_ST");

        Transform[] bones;
        Vector3[] positions, scales;
        Quaternion[] rotations;
        int frame = int.MinValue;
        MaterialPropertyBlock block;
        Vector4 detailTiling;
        bool canBoil, boiling;

        void OnEnable()
        {
            frame = int.MinValue;
            bones = null;
        }

        void OnDisable()
        {
            if (puppet && boiling) puppet.SetPropertyBlock(null);
            boiling = false;
        }

        void Setup()
        {
            var list = new System.Collections.Generic.List<Transform>();
            foreach (var bone in puppet.bones)
                if (bone && !list.Contains(bone)) list.Add(bone);
            if (puppet.rootBone && !list.Contains(puppet.rootBone)) list.Add(puppet.rootBone);
            bones = list.ToArray();
            positions = new Vector3[bones.Length];
            scales = new Vector3[bones.Length];
            rotations = new Quaternion[bones.Length];

            var material = puppet.sharedMaterial;
            canBoil = material && material.HasProperty(DetailST) && material.HasTexture("_DetailNormalMap")
                      && material.GetTexture("_DetailNormalMap");
            if (canBoil) detailTiling = material.GetVector(DetailST);
            block ??= new MaterialPropertyBlock();
        }

        void LateUpdate()
        {
            if (!puppet) return;
            if (bones == null) Setup();

            int now = Mathf.FloorToInt(Time.time * Mathf.Max(1, framesPerSecond));
            if (now != frame)
            {
                // A new frame: keep this pose until the next one.
                frame = now;
                for (int i = 0; i < bones.Length; i++)
                {
                    var bone = bones[i];
                    bone.GetLocalPositionAndRotation(out positions[i], out rotations[i]);
                    scales[i] = bone.localScale;
                }
                Boil(now);
            }
            else if (stepPose)
            {
                for (int i = 0; i < bones.Length; i++)
                {
                    bones[i].SetLocalPositionAndRotation(positions[i], rotations[i]);
                    bones[i].localScale = scales[i];
                }
            }
        }

        void Boil(int now)
        {
            if (!canBoil) return;
            if (!boil || boilAmount <= 0)
            {
                if (boiling) puppet.SetPropertyBlock(null);
                boiling = false;
                return;
            }
            // Repeatable per frame number, so a held frame never flickers.
            var random = new System.Random(now * 7919 + 17);
            float x = ((float)random.NextDouble() * 2 - 1) * boilAmount;
            float y = ((float)random.NextDouble() * 2 - 1) * boilAmount;
            puppet.GetPropertyBlock(block);
            block.SetVector(DetailST, new Vector4(detailTiling.x, detailTiling.y, detailTiling.z + x, detailTiling.w + y));
            puppet.SetPropertyBlock(block);
            boiling = true;
        }
    }
}
