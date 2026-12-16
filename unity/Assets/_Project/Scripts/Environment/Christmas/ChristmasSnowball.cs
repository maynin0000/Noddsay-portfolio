using UnityEngine;

namespace Noddsay.Christmas
{
    /// <summary>
    /// A giant snowball rolling down the first straight against the direction of travel. Each run it takes the next lane
    /// of <see cref="lanes"/>, so crews see it coming and steer aside. A sled it reaches spins round and its crew is
    /// and dazed (<see cref="ChristmasBoatMotor.Knock"/>); the snowball then bursts and starts its next run after a pause.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ChristmasSnowball : MonoBehaviour
    {
        [Tooltip("Course distance where each run starts (the far end) and ends (closer to the start line), in metres.")]
        public float fromDistance = 150f, toDistance = 35f;
        [Tooltip("Lane offsets from the centre line, taken in turn, in metres.")]
        public float[] lanes = { -5f, 2f, 6f, -2f };
        [Min(.5f)] public float speed = 6.5f;
        [Min(.5f)] public float radius = 1.6f;
        [Tooltip("Seconds before the first run, so several snowballs are spread along the straight.")]
        public float startDelay;
        [Min(0f)] public float pauseBetweenRuns = 2.5f;
        [Tooltip("The rolling model, spun about the lane's right axis. Its pivot must be its centre.")]
        public Transform ball;

        private ChristmasBoatMotor[] motors = new ChristmasBoatMotor[0];
        private float distance, wait, lane;
        private int run;

        public bool Rolling => wait <= 0f;
        public int Hits { get; private set; }
        /// <summary>Course distance of the ball now (it rolls towards smaller distances).</summary>
        public float Distance => distance;
        /// <summary>Lane offset of this run, metres right of the centre line.</summary>
        public float Lane => lane;
        /// <summary>Counts runs, so a dodge asked for one run is not carried into the next.</summary>
        public int Run => run;
        /// <summary>Flat distance from the ball's centre at which it reaches a sled.</summary>
        public float Reach => radius + 1.5f;

        private void Start()
        {
            motors = FindObjectsByType<ChristmasBoatMotor>(FindObjectsInactive.Exclude);
            wait = startDelay;
            BeginRun();
        }

        private void BeginRun()
        {
            distance = fromDistance;
            lane = lanes.Length > 0 ? lanes[run % lanes.Length] : 0f;
            run++;
            Place();
            if (ball) ball.gameObject.SetActive(wait <= 0f);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (wait > 0f)
            {
                wait -= dt;
                if (wait <= 0f && ball) ball.gameObject.SetActive(true);
                return;
            }
            distance -= speed * dt;
            Place();
            if (ball) ball.Rotate(ChristmasCourse.Right(distance), -speed * dt / radius * Mathf.Rad2Deg, Space.World);
            foreach (var motor in motors)
            {
                if (!motor || !motor.isActiveAndEnabled) continue;
                Vector3 gap = motor.transform.position - transform.position; gap.y = 0f;
                if (gap.magnitude > Reach) continue;
                motor.Knock(-ChristmasCourse.Forward(distance));
                Hits++;
                Burst();
                return;
            }
            if (distance <= toDistance) Burst();
        }

        private void Burst()
        {
            wait = pauseBetweenRuns;
            if (ball) ball.gameObject.SetActive(false);
            BeginRun();
        }

        private void Place()
        {
            transform.position = ChristmasCourse.At(distance) + ChristmasCourse.Right(distance) * lane + Vector3.up * radius;
        }
    }
}
