using UnityEngine;

namespace Noddsay.Gameplay
{
    /// <summary>
    /// A rower figure seated on the raft. Its Animator holds the pack's sitting clip; on top of that
    /// pose the figure rows procedurally (reach forward, pull back with both arms and the torso) for
    /// each stroke on its side, and ducks (folds its upper body forward over its knees, hips staying
    /// on the deck) while its side of the boat is ducking, so it visibly passes under the low logs
    /// the head trigger lets through.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RaftRider : MonoBehaviour
    {
        [SerializeField] private KeyboardRowingBoat boat;
        [SerializeField] private KeyboardRowingBoat.OarSide side;
        [SerializeField, Tooltip("Animator state played on the figure; empty keeps the controller's default state.")]
        private string pose = "Sitting";
        [SerializeField, Range(0f, 1f), Tooltip("Normalized time the pose starts at (1 = its final frame).")]
        private float poseStart = 0f;
        [SerializeField, Range(0f, 110f), Tooltip("How far the upper body folds forward while ducking, in degrees, split between spine and chest.")]
        private float duckLean = 80f;
        [SerializeField, Min(0.1f)] private float duckSpeed = 8f;
        [SerializeField, Range(0f, 60f), Tooltip("How far the upper body tips sideways while dodging a thrown snowball, in degrees, split between spine and chest.")]
        private float sideLean = 40f;
        private float sway;
        [Header("Rowing stroke (procedural, on top of the sitting pose)")]
        [SerializeField, Range(0f, 90f), Tooltip("How far the upper arms swing: forward at the catch, back on the pull.")]
        private float strokeArmSwing = 40f;
        [SerializeField, Range(0f, 90f), Tooltip("Extra forearm bend on the pull.")]
        private float strokeForearmBend = 30f;
        [SerializeField, Range(0f, 45f), Tooltip("Torso lean: forward at the catch, back on the pull.")]
        private float strokeLean = 12f;
        [SerializeField, Range(0f, 60f), Tooltip("How far the hands push down (upper arms swing back) to lift the blade clear on the recovery.")]
        private float strokeLiftArms = 18f;
        [Header("Seated legs")]
        [SerializeField] private bool straightLegSeat;
        [SerializeField, Range(-10f, 35f)] private float straightLegDownAngle;
        [SerializeField] private Vector2 legFloorCorrection;
        [SerializeField, Range(.6f, 1.2f)] private float headScale = 1f;

        private float crouch;
        private Animator animator;
        private Transform spine, chest, head, leftUpperArm, rightUpperArm, leftLowerArm, rightLowerArm, leftHand, rightHand;
        public bool IsFinishCheering => boat != null && boat.HasFinished;
        private bool introGreeting;
        public bool IsIntroGreeting => introGreeting;
        public Vector3 FaceFocus => head ? head.position + transform.up * .22f : transform.position + transform.up * 1.5f;
        public void SetIntroGreeting(bool value) => introGreeting = value;
        private RowerPaddleGrip paddleGrip;
        private readonly Transform[] upperLegs = new Transform[2], lowerLegs = new Transform[2];
        private readonly Transform[] feet = new Transform[2], toes = new Transform[2];
        // Height, in the carpet's own space, where a seated figure's lowest point rests: the imported flying carpet's deck top
        // around the seats is .45-.46, so the figure presses 2 cm into it instead of showing through its .14 m thick slab.
        private const float CarpetSeatHeight = .43f;
        [SerializeField, Tooltip("Height in the boat's space where a seated figure's lowest point rests on a flat deck (course-motor boats). .43 suits the flying carpet; the Christmas sled sets its own deck top.")]
        private float deckSeatHeight = CarpetSeatHeight;
        // The carpet's deck around the seats, in its own space: about 2.6 m wide and 3.2 m long.
        private const float CarpetHalfWidth = 1.3f, CarpetHalfLength = 1.6f;
        private Transform deckModel;
        private int deckRestFrames;
        private float legLift;
        // Scratch buffers for measuring a figure's skin, shared by all riders (seating runs on the main thread).
        private static Mesh bakedSkin;
        private static int seatedFrame = -1;
        private static readonly System.Collections.Generic.List<Vector3> skinVertices = new System.Collections.Generic.List<Vector3>();

        public KeyboardRowingBoat.OarSide Side => side;
        /// <summary>Head bone of the seated figure (null until a humanoid is bound); effects over the rower anchor here.</summary>
        public Transform HeadBone => head;
        public bool HasPaddleGrip => paddleGrip != null && paddleGrip.IsValid;
        public float LeftHandGripError => HasPaddleGrip ? paddleGrip.LeftError : float.PositiveInfinity;
        public float RightHandGripError => HasPaddleGrip ? paddleGrip.RightError : float.PositiveInfinity;
        public Vector3 LeftHandGripTarget => HasPaddleGrip ? paddleGrip.LeftTarget : Vector3.zero;
        public Vector3 RightHandGripTarget => HasPaddleGrip ? paddleGrip.RightTarget : Vector3.zero;

        private void Awake()
        {
            if (boat == null) boat = GetComponentInParent<KeyboardRowingBoat>();
        }

        private void Start() => BindAnimator();

        public void RefreshCharacter() => BindAnimator();

        private void BindAnimator()
        {
            if (boat == null) boat = GetComponentInParent<KeyboardRowingBoat>();
            paddleGrip = null;
            spine = chest = head = leftUpperArm = rightUpperArm = leftLowerArm = rightLowerArm = leftHand = rightHand = null;
            System.Array.Clear(upperLegs, 0, upperLegs.Length);
            System.Array.Clear(lowerLegs, 0, lowerLegs.Length);
            System.Array.Clear(feet, 0, feet.Length);
            System.Array.Clear(toes, 0, toes.Length);
            animator = GetComponentInChildren<Animator>();
            if (animator == null) return;
            var characterPose = animator.GetComponent<RowerCharacterPose>();
            if (characterPose != null)
            {
                straightLegSeat = characterPose.StraightLegs;
                headScale = characterPose.HeadScale;
                straightLegDownAngle = 0f;
                legFloorCorrection = characterPose.LegDownAngles;
            }
            animator.applyRootMotion = false;
            // The stroke is added after the Animator each frame; an unculled Animator keeps that additive from piling up off screen.
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            if (animator.isHuman)
            {
                spine = animator.GetBoneTransform(HumanBodyBones.Spine);
                chest = animator.GetBoneTransform(HumanBodyBones.Chest);
                head = animator.GetBoneTransform(HumanBodyBones.Head);
                leftUpperArm = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
                rightUpperArm = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
                leftLowerArm = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
                rightLowerArm = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
                leftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
                rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
                upperLegs[0] = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
                upperLegs[1] = animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
                lowerLegs[0] = animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
                lowerLegs[1] = animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
                feet[0] = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
                feet[1] = animator.GetBoneTransform(HumanBodyBones.RightFoot);
                toes[0] = animator.GetBoneTransform(HumanBodyBones.LeftToes);
                toes[1] = animator.GetBoneTransform(HumanBodyBones.RightToes);
            }
            if (pose.Length > 0 && animator.runtimeAnimatorController != null && animator.HasState(0, Animator.StringToHash(pose)))
            {
                animator.Play(pose, 0, poseStart);
                animator.Update(0f);
            }
            // Measured once the Animator has drawn the held sitting pose (a new figure has not been evaluated yet).
            if (Application.isPlaying && boat != null && boat.CourseMotor != null) deckRestFrames = 2;
            if (animator.transform != deckModel) legLift = 0f;
            if (animator.isHuman && boat != null)
                paddleGrip = new RowerPaddleGrip(animator, transform, boat.GetOar(side), side == KeyboardRowingBoat.OarSide.Left);
            ApplyHeadScale();
        }

        /// <summary>
        /// The rower prefabs are offset for the river raft, whose hull hides the legs. The desert carpet is a thin flat slab, so at
        /// those offsets the figures sink through it and show underneath. Seat each new figure once on the carpet's deck, in the
        /// pose it holds for the race: the body under its hips rests at <see cref="CarpetSeatHeight"/>, and legs the raft pose
        /// bends down into the slab are raised at the hips (<see cref="legLift"/>) until nothing sinks more than 1 cm below that,
        /// or as far as raising them still helps; then the figure is lifted so that nothing sinks below that height.
        /// </summary>
        private void RestOnFlatDeck()
        {
            if (animator == null) return;
            Transform model = animator.transform;
            if (model == deckModel || !animator.isHuman) return;
            legLift = 0f;
            Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            // Heights are in the carpet's space; the two seats sit at different heights on it.
            Vector3 seat = hips != null ? boat.transform.InverseTransformPoint(hips.position) : Vector3.zero;
            float lowest = float.PositiveInfinity;
            float bottom = hips != null ? LowestOnDeck(seat, out lowest) : float.PositiveInfinity;
            if (float.IsInfinity(bottom))
            {
                Debug.LogWarning($"{name}: could not seat {model.name} on the carpet deck (no hips bone or no skin under them).", this);
                return;
            }
            deckModel = model;
            model.position += boat.transform.TransformVector(Vector3.up * (deckSeatHeight - bottom));
            lowest += deckSeatHeight - bottom;
            while (lowest < deckSeatHeight - .01f && legLift > -60f)
            {
                RaiseLegs(-10f);
                LowestOnDeck(seat, out float raised);
                // Stop when raising does not help: then it is not the legs that sink in.
                if (raised <= lowest) { RaiseLegs(10f); break; }
                legLift -= 10f;
                lowest = raised;
            }
            // Raising the thighs can tip the seat itself lower; rest the lowest point on the deck again.
            if (lowest < CarpetSeatHeight) model.position += boat.transform.TransformVector(Vector3.up * (CarpetSeatHeight - lowest));
        }

        /// <summary>
        /// Lowest point, in the carpet's space, of the figure's skin within 25 cm of <paramref name="seat"/>; <paramref name="overDeck"/>
        /// gets the lowest point anywhere over the deck.
        /// </summary>
        private float LowestOnDeck(Vector3 seat, out float overDeck)
        {
            float atSeat = overDeck = float.PositiveInfinity;
            if (bakedSkin == null) bakedSkin = new Mesh();
            foreach (var skin in animator.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!skin.enabled) continue;
                skin.BakeMesh(bakedSkin, true);
                bakedSkin.GetVertices(skinVertices);
                Matrix4x4 toDeck = boat.transform.worldToLocalMatrix * skin.transform.localToWorldMatrix;
                foreach (Vector3 vertex in skinVertices)
                {
                    Vector3 p = toDeck.MultiplyPoint3x4(vertex);
                    if (Mathf.Abs(p.x) > CarpetHalfWidth || Mathf.Abs(p.z) > CarpetHalfLength) continue;
                    overDeck = Mathf.Min(overDeck, p.y);
                    if (Mathf.Abs(p.x - seat.x) <= .25f && Mathf.Abs(p.z - seat.z) <= .25f) atSeat = Mathf.Min(atSeat, p.y);
                }
            }
            return atSeat;
        }

        /// <summary>Pitches both thighs about the rider's lateral axis; negative degrees raise the knees and feet.</summary>
        private void RaiseLegs(float degrees)
        {
            Rotate(upperLegs[0], degrees, transform.right);
            Rotate(upperLegs[1], degrees, transform.right);
        }

        /// <summary>After sampling the sitting clip, align the editor preview with the runtime hand constraints.</summary>
        public void PreviewPaddleGrip()
        {
            BindAnimator();
            ApplyStraightLegSeat();
            paddleGrip?.Solve();
        }

        public void ConfigureStraightLegSeat(bool enabled, float downAngle = 0f)
        {
            straightLegSeat = enabled;
            straightLegDownAngle = Mathf.Clamp(downAngle, -10f, 35f);
            legFloorCorrection = Vector2.zero;
            UpdateCharacterProfile();
            PreviewPaddleGrip();
        }

        public void ConfigureLegFloorCorrection(Vector2 angles)
        {
            legFloorCorrection = new Vector2(Mathf.Clamp(angles.x,-10f,25f), Mathf.Clamp(angles.y,-10f,25f));
            UpdateCharacterProfile();
            PreviewPaddleGrip();
        }

        public void ConfigureHeadScale(float scale)
        {
            headScale = Mathf.Clamp(scale, .6f, 1.2f);
            UpdateCharacterProfile();
            PreviewPaddleGrip();
        }

        private void UpdateCharacterProfile()
        {
            var active = GetComponentInChildren<Animator>();
            var profile = active ? active.GetComponent<RowerCharacterPose>() : null;
            if (profile) profile.Configure(straightLegSeat, headScale, legFloorCorrection + Vector2.one * straightLegDownAngle);
        }

        private void ApplyHeadScale()
        {
            if (head != null) head.localScale = Vector3.one * headScale;
        }

        private void ApplyStraightLegSeat()
        {
            if (!straightLegSeat || boat == null || animator == null || !animator.isHuman) return;
            Vector3 forward = boat.transform.forward, up = boat.transform.up;
            for (int i = 0; i < 2; i++)
            {
                if (upperLegs[i] == null || lowerLegs[i] == null || feet[i] == null) continue;
                float drop = Mathf.Tan((straightLegDownAngle + legFloorCorrection[i]) * Mathf.Deg2Rad);
                Vector3 direction = (forward - up * drop + boat.transform.right * (i == 0 ? -.07f : .07f)).normalized;
                AimBone(upperLegs[i], lowerLegs[i], direction);
                AimBone(lowerLegs[i], feet[i], direction);
                if (toes[i] != null) AimBone(feet[i], toes[i], (forward + up * .18f).normalized);
            }
        }

        private static void AimBone(Transform joint, Transform nextJoint, Vector3 direction)
        {
            Vector3 bone = nextJoint.position - joint.position;
            if (bone.sqrMagnitude > .000001f)
                joint.rotation = Quaternion.FromToRotation(bone, direction) * joint.rotation;
        }

        private void Update()
        {
            bool ducking = boat != null && boat.IsRowerDucking(side);
            crouch = Mathf.MoveTowards(crouch, ducking ? 1f : 0f, duckSpeed * Time.deltaTime);
            sway = Mathf.MoveTowards(sway, boat != null ? boat.RowerLean(side) : 0f, duckSpeed * Time.deltaTime);
        }

        /// <summary>
        /// Runs after the Animator wrote the sitting pose. The body follows the oar through the boat's
        /// stroke: reaching forward (arms out, torso forward) as the blade goes to the catch, pulling
        /// back through the drive, then pressing the hands down to lift the blade on the recovery.
        /// Ducking folds the spine and chest forward on top of that, so the legs stay put on the deck
        /// instead of the whole figure sinking into it. Rotations are about the rider's lateral axis
        /// at each joint, so they work with any humanoid.
        /// </summary>
        private void LateUpdate()
        {
            if (boat == null) return;
            // Character selection can disable the old model and activate another under the same seat.
            if (animator == null || !animator.gameObject.activeInHierarchy) BindAnimator();
            PoseFigure();
            // On the carpet, seated once the figure shows its full race pose (the clip plus the corrections in PoseFigure).
            // Seating measures the figure's skin (a few ms), so the four seats filled on one frame are seated on four frames.
            if (deckRestFrames > 0 && --deckRestFrames == 0)
            {
                if (seatedFrame == Time.frameCount) deckRestFrames = 1;
                else { seatedFrame = Time.frameCount; RestOnFlatDeck(); }
            }
        }

        private void PoseFigure()
        {
            if (introGreeting)
            {
                ApplyHeadScale(); ApplyStraightLegSeat(); RaiseLegs(legLift);
                float wave = Mathf.Sin(Time.unscaledTime * 8f + (side == KeyboardRowingBoat.OarSide.Left ? 0 : .5f));
                Rotate(head, wave * 3f, transform.forward);
                WaveArm(leftUpperArm, leftLowerArm, leftHand, -1, wave);
                WaveArm(rightUpperArm, rightLowerArm, rightHand, 1, wave);
                return;
            }
            if (IsFinishCheering)
            {
                ApplyHeadScale();ApplyStraightLegSeat();RaiseLegs(legLift);
                float joy=.5f-.5f*Mathf.Cos(Time.time*5f);
                Rotate(spine,-6f+joy*2f,transform.right);Rotate(head,-5f,transform.right);
                CheerArm(leftUpperArm,leftLowerArm,leftHand,-1,joy);
                CheerArm(rightUpperArm,rightLowerArm,rightHand,1,joy);
                return; // Let go of the paddles and celebrate after the authoritative finish.
            }
            bool left = side == KeyboardRowingBoat.OarSide.Left;
            // -1 at the catch (reach), +1 at the end of the pull, 0 at rest; a backstroke mirrors it like the oar.
            float swing = left ? boat.LeftStrokeSwing : boat.RightStrokeSwing;
            float lift = left ? boat.LeftStrokeLift : boat.RightStrokeLift;
            float duck = Mathf.SmoothStep(0f, 1f, crouch);
            float pull = Mathf.Max(0f, swing);
            Vector3 axis = transform.right;
            Rotate(spine, strokeLean * 0.5f * swing + duckLean * 0.5f * duck, axis);
            Rotate(chest, strokeLean * 0.5f * swing + duckLean * 0.5f * duck, axis);
            if (sway != 0f)
            {
                // Dodging aside: tip the upper body over to that side about the rider's forward axis (+ angle tips it left).
                float tilt = -sideLean * 0.5f * Mathf.SmoothStep(0f, 1f, Mathf.Abs(sway)) * Mathf.Sign(sway);
                Rotate(spine, tilt, transform.forward);
                Rotate(chest, tilt, transform.forward);
            }
            ApplyHeadScale();
            ApplyStraightLegSeat();
            RaiseLegs(legLift);
            if (!HasPaddleGrip)
            {
                Rotate(leftUpperArm, strokeArmSwing * swing + strokeLiftArms * lift, axis);
                Rotate(rightUpperArm, strokeArmSwing * swing + strokeLiftArms * lift, axis);
                Rotate(leftLowerArm, strokeForearmBend * pull, axis);
                Rotate(rightLowerArm, strokeForearmBend * pull, axis);
            }
            // Solve last: the Animator and procedural torso/stroke must not pull wrists off the shaft afterwards.
            paddleGrip?.Solve();
        }

        private static void Rotate(Transform bone, float degrees, Vector3 axis)
        {
            if (bone != null && degrees != 0f) bone.rotation = Quaternion.AngleAxis(degrees, axis) * bone.rotation;
        }
        private void CheerArm(Transform upper,Transform lower,Transform hand,float sideSign,float joy)
        {
            if(upper==null||lower==null||hand==null)return;
            var lowered=-transform.up*.55f+transform.right*(sideSign*.8f)+transform.forward*.2f;
            var raised=transform.up+transform.right*(sideSign*.45f)+transform.forward*.15f;
            AimBone(upper,lower,Vector3.Lerp(lowered,raised,Mathf.SmoothStep(0,1,joy)).normalized);
            AimBone(lower,hand,Vector3.Lerp(transform.forward*.45f+transform.up*.15f,transform.up+transform.right*(sideSign*.1f),joy).normalized);
        }
        private void WaveArm(Transform upper, Transform lower, Transform hand, float sign, float wave)
        {
            if (!upper || !lower || !hand) return;
            AimBone(upper, lower, (transform.right * sign * .75f + transform.up * .55f + transform.forward * .12f).normalized);
            AimBone(lower, hand, (transform.up + transform.right * (wave * .48f) + transform.forward * .12f).normalized);
            Rotate(hand, wave * 18f, transform.forward);
        }
    }
}
