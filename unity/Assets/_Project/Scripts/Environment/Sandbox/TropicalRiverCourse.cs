using UnityEngine;

namespace Noddsay.EnvironmentSandbox
{
    /// <summary>
    /// A 474 m S-folded river with a height profile: log slalom, right-hand island loop, uphill
    /// rapids, elevated sky river, a 23 m plunge waterfall, left-hand cave bend and finish cove.
    /// Every public t is normalised horizontal travelled distance, not world Z. The horizontal
    /// centreline is sampled flat; <see cref="SurfaceHeight"/> adds the water level on top.
    /// </summary>
    public static class TropicalRiverCourse
    {
        // Compatibility world extent only: never use this as a progress denominator.
        public const float CourseLengthZ = 161f;
        public const float ReferenceDurationSeconds = 90f;

        /// <summary>Downhill current in the rapids, applied against the direction of travel (m/s²).</summary>
        public const float UpstreamCurrent = 0.75f;
        /// <summary>Water racing towards the plunge lip, applied with the direction of travel (m/s²).</summary>
        public const float LipCurrent = 2.5f;
        public const float LogClearanceHeight = 1.15f;
        public const float SkyRiverHeight = 11f, CaveHeight = -11f;
        /// <summary>A small kicker right before the lip throws the canoe clear of the falls.</summary>
        public const float KickerHeight = 1.2f;
        public static readonly Vector3 IslandCenter = new Vector3(36f, 0f, 125f);
        public const float IslandLoopRadius = 36f, CaveBendRadius = 24f;
        public static readonly Vector3 CaveBendCenter = new Vector3(96f, CaveHeight, 30f);
        private const int SamplesCount = 2048, CoarseStride = 32;
        private const float K1 = 0.5522847f * IslandLoopRadius, K2 = 0.5522847f * CaveBendRadius;
        private static readonly Vector2[][] Curves =
        {
            // Leg A northbound: launch cove and the log slalom S-bends.
            new[] { new Vector2(0, 0), new Vector2(0, 30), new Vector2(-22, 34), new Vector2(-22, 62) },
            new[] { new Vector2(-22, 62), new Vector2(-22, 98), new Vector2(0, 95), new Vector2(0, 125) },
            // Right-hand U-turn round the island shrine (180 degrees right).
            new[] { new Vector2(0, 125), new Vector2(0, 125 + K1), new Vector2(36 - K1, 161), new Vector2(36, 161) },
            new[] { new Vector2(36, 161), new Vector2(36 + K1, 161), new Vector2(72, 125 + K1), new Vector2(72, 125) },
            // Leg B southbound: uphill rapids, sky river and the plunge.
            new[] { new Vector2(72, 125), new Vector2(72, 93), new Vector2(72, 62), new Vector2(72, 30) },
            // Left-hand U-turn inside the dark cave (180 degrees left).
            new[] { new Vector2(72, 30), new Vector2(72, 30 - K2), new Vector2(96 - K2, 6), new Vector2(96, 6) },
            new[] { new Vector2(96, 6), new Vector2(96 + K2, 6), new Vector2(120, 30 - K2), new Vector2(120, 30) },
            // Leg C northbound: cave exit and the finish cove.
            new[] { new Vector2(120, 30), new Vector2(120, 48), new Vector2(120, 67), new Vector2(120, 85) }
        };
        private static readonly Vector3[] Samples = BuildSamples();
        private static readonly float[] ArcLengths = BuildArcLengths();
        public static float ApproximateLength => ArcLengths[SamplesCount];

        // Section boundaries in metres of travelled distance, fixed to the geometry above and
        // converted to normalised t here. Static initialisation order matters: the samples come first.
        public static readonly float SlalomStart = Metres(34f), SlalomEnd = Metres(135.2f);
        public static readonly float IslandLoopStart = Metres(135.2f), IslandLoopEnd = Metres(248.3f);
        public static readonly float RapidsStart = Metres(249.3f), RapidsEnd = Metres(291.8f);
        // The falls end 14 m before the cave bend begins, so a canoe launched at full speed lands on
        // straight water and can line up for the left turn; the mouth is a further 9 m into the bend.
        public static readonly float OpenReachStart = Metres(291.8f), OpenReachEnd = Metres(321.8f);
        public static readonly float PlungeStart = Metres(322.3f), PlungeEnd = Metres(329.1f);
        public static readonly float LipRunStart = Metres(306f), KickerStart = Metres(315.3f), KickerTop = Metres(320.8f);
        public static readonly float CaveStart = Metres(352f), CaveEnd = Metres(426.2f), ExitClimbEnd = Metres(470f);
        /// <summary>Calm water before the stone gate: where an emergency escape inside the uphill rapids puts the boat.</summary>
        public static readonly float RecoveryParameter = Metres(242.5f);
        /// <summary>
        /// Ordered respawn checkpoints, known only by their number (index + 1; 0 means the start). A fall
        /// or an out-of-bounds reset returns the boat to the respawn point of the last gate it earned; the
        /// last entry is the finish line. Gates sit on calm water just before each hazard, never inside the
        /// one-way rapids or the lip run. The server map lists the same gates in order, so a checkpoint
        /// number maps to its checkpointId by order.
        /// </summary>
        public static readonly Checkpoint[] Checkpoints =
        {
            new Checkpoint(130f, 134f),                                                 // 1: slalom cleared, before the island loop
            new Checkpoint(290f, 299f),                                                 // 2: top of the rapids, sky river entry
            new Checkpoint(340f, 344f),                                                 // 3: cave pool after the plunge
            new Checkpoint(ArcLengths[SamplesCount] - 4f, ArcLengths[SamplesCount] - 4f) // 4: finish line
        };
        public readonly struct Checkpoint
        {
            /// <summary>Travelled distance of the gate plane and of the calm-water respawn point just beyond it, in metres.</summary>
            public readonly float Distance, RespawnDistance;
            public Checkpoint(float distance, float respawnDistance) { Distance = distance; RespawnDistance = respawnDistance; }
            public float Parameter => Distance / ArcLengths[SamplesCount];
        }
        /// <summary>Index of the last checkpoint whose gate lies at or before a travelled distance; -1 before the first.</summary>
        public static int CheckpointIndexAt(float distance)
        {
            int index = -1;
            for (int i = 0; i < Checkpoints.Length; i++) if (Checkpoints[i].Distance <= distance + 0.1f) index = i;
            return index;
        }

        /// <summary>Resolves an escape onto safe water without advancing beyond earned progress.</summary>
        public static float EscapeDistance(float requestedDistance, float earnedDistance)
        {
            float t = ParameterAtDistance(requestedDistance);
            if (t > RapidsStart && t < OpenReachStart)
                return Mathf.Min(earnedDistance, DistanceAtParameter(RecoveryParameter));
            if (t >= LipRunStart && t <= PlungeEnd)
            {
                int checkpoint = CheckpointIndexAt(DistanceAtParameter(LipRunStart));
                if (checkpoint >= 0) return Mathf.Min(earnedDistance, Checkpoints[checkpoint].RespawnDistance);
            }
            if (t > PlungeEnd && t < CaveStart)
                return Mathf.Min(earnedDistance, Mathf.Max(DistanceAtParameter(PlungeEnd) + 2f, requestedDistance));
            return Mathf.Min(earnedDistance, requestedDistance);
        }
        /// <summary>Low logs across the river. Rowers must duck below <see cref="LogClearanceHeight"/>.</summary>
        /// <remarks>The 80.6 m log before the crocodile and the 440 m log after the cave exit were removed (S15P31A206-277).</remarks>
        public static readonly float[] LowLogParameters = { Metres(43f), Metres(116.3f) };
        /// <summary>Empty markers where jump and boost assets will be placed later.</summary>
        public static readonly (float t, string name)[] GameplayMarkers =
        {
            (Metres(293.2f), "Boost pad | sky river entry"),
            (Metres(317.5f), "Jump ramp | before the plunge lip"),
            (Metres(455f), "Boost pad | finish straight")
        };
        public static readonly (float start, string name)[] Sections =
        {
            (0f, "LAUNCH COVE"), (SlalomStart, "LOG SLALOM"), (IslandLoopStart, "ISLAND LOOP"),
            (RapidsStart, "UPHILL RAPIDS"), (OpenReachStart, "SKY RIVER"), (PlungeStart, "THE PLUNGE"),
            (CaveStart, "DARK CAVE"), (CaveEnd, "FINISH COVE")
        };
        private static float Metres(float distance) => distance / ApproximateLength;

        /// <summary>Water surface level in metres: 0 until the rapids, +11 on the sky river (+1.2 kicker at the lip), -11 in the cave, back to 0 for the finish.</summary>
        public static float SurfaceHeight(float t)
        {
            t = Mathf.Clamp01(t);
            float climb = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(RapidsStart, RapidsEnd, t));
            float kick = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(KickerStart, KickerTop, t));
            float drop = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(PlungeStart, PlungeEnd, t));
            float exit = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(CaveEnd, ExitClimbEnd, t));
            return SkyRiverHeight * climb + KickerHeight * kick + (CaveHeight - SkyRiverHeight - KickerHeight) * drop - CaveHeight * exit;
        }
        public static float SurfaceHeightAtDistance(float distance) => SurfaceHeight(ParameterAtDistance(distance));
        /// <summary>Rise per metre travelled; positive when the water climbs ahead of the boat.</summary>
        public static float Slope(float t)
        {
            const float step = 1.5f;
            float distance = Mathf.Clamp01(t) * ApproximateLength;
            return (SurfaceHeightAtDistance(distance + step) - SurfaceHeightAtDistance(distance - step)) / (2f * step);
        }
        /// <summary>Current along the direction of travel: negative up the rapids, positive in the run to the plunge lip.</summary>
        public static float CurrentAcceleration(float t)
        {
            return -UpstreamCurrent * Zone(t, RapidsStart + 0.01f, RapidsEnd, 0.012f)
                + LipCurrent * Zone(t, LipRunStart, PlungeStart + Metres(2f), Metres(2.5f));
        }

        /// <summary>Samples by clamped normalised centreline distance, including the water level.</summary>
        public static Vector3 Center(float t)
        {
            t = Mathf.Clamp01(t);
            Locate(t * ApproximateLength, out int i, out float f);
            return Vector3.Lerp(Samples[i], Samples[i + 1], f) + Vector3.up * SurfaceHeight(t);
        }
        /// <summary>Horizontal downstream direction. Leg B runs towards negative Z, the finish leg back towards positive Z.</summary>
        public static Vector3 Tangent(float t)
        {
            Locate(Mathf.Clamp01(t) * ApproximateLength, out int i, out float f);
            CurvePosition((i + f) / SamplesCount, out int curve, out float u);
            Vector2[] p = Curves[curve];
            Vector2 d = 3*(1-u)*(1-u)*(p[1]-p[0]) + 6*(1-u)*u*(p[2]-p[1]) + 3*u*u*(p[3]-p[2]);
            return new Vector3(d.x, 0, d.y).normalized;
        }
        public static Vector3 Right(float t) => Vector3.Cross(Vector3.up, Tangent(t));
        public static float OpenReachWeight(float t) => Zone(t, OpenReachStart, OpenReachEnd, 0.02f);
        public static float CaveWeight(float t) => Zone(t, CaveStart, CaveEnd, 0.012f);
        /// <summary>Normal width 21-24 m, island turn 26 m, rapids 17 m, sky river 12 m, cave 18 m.</summary>
        public static float HalfWidth(float t)
        {
            t = Mathf.Clamp01(t);
            float width = 10.5f + 1.5f * Mathf.Pow(Mathf.Sin(t * Mathf.PI), 2);
            width = Mathf.Lerp(width, 13f, Zone(t, IslandLoopStart, IslandLoopEnd, 0.03f));
            width = Mathf.Lerp(width, 8.5f, Zone(t, RapidsStart, RapidsEnd, 0.02f));
            width = Mathf.Lerp(width, 6f, OpenReachWeight(t));
            width = Mathf.Lerp(width, 9f, CaveWeight(t));
            return width;
        }
        public static string SectionName(float t)
        {
            string name = Sections[0].name;
            foreach (var section in Sections) if (t >= section.start) name = section.name;
            return name;
        }
        public static float ParameterAtDistance(float distance) => Mathf.Clamp01(distance / ApproximateLength);
        public static float DistanceAtParameter(float t) => Mathf.Clamp01(t) * ApproximateLength;
        /// <summary>Extends smoothly along the endpoint tangents beyond the main course.</summary>
        public static Vector3 CenterAtDistance(float distance)
        {
            if (distance < 0) return Center(0) + Tangent(0) * distance;
            if (distance > ApproximateLength) return Center(1) + Tangent(1) * (distance - ApproximateLength);
            return Center(ParameterAtDistance(distance));
        }

        /// <summary>Sums heading changes along the centreline. Left paddles turn the canoe right.</summary>
        public static void TurnTotals(out float leftDegrees, out float rightDegrees)
        {
            leftDegrees = rightDegrees = 0f;
            float previous = HeadingDegrees(Samples[1] - Samples[0]);
            for (int i = 1; i < SamplesCount; i++)
            {
                float heading = HeadingDegrees(Samples[i + 1] - Samples[i]);
                float delta = Mathf.DeltaAngle(previous, heading);
                if (delta > 0) rightDegrees += delta; else leftDegrees -= delta;
                previous = heading;
            }
        }
        private static float HeadingDegrees(Vector3 d) => Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;

        /// <summary>Horizontal closest point; Point, SqrDistance and SignedOffset deliberately ignore height.</summary>
        public readonly struct RouteProjection
        {
            public readonly float Parameter, Distance, SignedOffset, SqrDistance;
            public readonly Vector3 Point, Tangent;
            internal RouteProjection(Vector3 position, Vector3 point, float distance)
            {
                Point = point; Distance = distance; Parameter = distance / ApproximateLength;
                Tangent = TropicalRiverCourse.Tangent(Parameter);
                Vector3 delta = position - point; delta.y = 0;
                SignedOffset = Vector3.Dot(delta, Vector3.Cross(Vector3.up, Tangent));
                SqrDistance = delta.sqrMagnitude;
            }
            /// <summary>Water level under the projected point.</summary>
            public float SurfaceHeight => TropicalRiverCourse.SurfaceHeight(Parameter);
        }
        public static float ClosestNormalizedTime(Vector3 worldPosition) => Project(worldPosition).Parameter;
        /// <summary>Projects onto the folded river using a coarse search followed by fine local segments.</summary>
        public static RouteProjection Project(Vector3 position)
        {
            float best = float.PositiveInfinity; int coarse = 0;
            for (int i = 0; i < SamplesCount; i += CoarseStride)
            {
                float f = SegmentFraction(position, Samples[i], Samples[i + CoarseStride]);
                float square = SquareXZ(position - Vector3.Lerp(Samples[i], Samples[i + CoarseStride], f));
                if (square < best) { best = square; coarse = i; }
            }
            int first = Mathf.Max(0, coarse - CoarseStride), last = Mathf.Min(SamplesCount, coarse + CoarseStride * 2);
            return ProjectSegments(position, first, last, ArcLengths[first], ArcLengths[last]);
        }
        /// <summary>Projects only inside a travelled-distance window for ordered race tracking.</summary>
        public static RouteProjection ProjectRange(Vector3 position, float minimumDistance, float maximumDistance)
        {
            float minimum = Mathf.Clamp(Mathf.Min(minimumDistance, maximumDistance), 0, ApproximateLength);
            float maximum = Mathf.Clamp(Mathf.Max(minimumDistance, maximumDistance), minimum, ApproximateLength);
            Locate(minimum, out int first, out _); Locate(maximum, out int last, out _);
            return ProjectSegments(position, first, Mathf.Min(last + 1, SamplesCount), minimum, maximum);
        }
        public static bool ContainsWater(Vector3 position, float endpointExtension = 20f)
        {
            RouteProjection p = Project(position);
            float along = Vector3.Dot(position - p.Point, p.Tangent);
            if (p.Distance < .01f && along < 0) return along >= -endpointExtension && Mathf.Abs(p.SignedOffset) <= HalfWidth(0);
            if (p.Distance > ApproximateLength - .01f && along > 0) return along <= endpointExtension && Mathf.Abs(p.SignedOffset) <= HalfWidth(1);
            return p.SqrDistance <= Mathf.Pow(HalfWidth(p.Parameter), 2);
        }
        private static float Zone(float t, float start, float end, float blend)
        {
            return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start - blend, start + blend, t))
                * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(end - blend, end + blend, t)));
        }
        private static RouteProjection ProjectSegments(Vector3 position, int first, int last, float minimum, float maximum)
        {
            float best = float.PositiveInfinity, distance = minimum;
            Vector3 closest = Samples[Mathf.Clamp(first, 0, SamplesCount)];
            for (int i = first; i < last; i++)
            {
                float length = ArcLengths[i + 1] - ArcLengths[i];
                float lower = Mathf.Clamp01((minimum - ArcLengths[i]) / length), upper = Mathf.Clamp01((maximum - ArcLengths[i]) / length);
                float f = Mathf.Clamp(SegmentFraction(position, Samples[i], Samples[i + 1]), lower, upper);
                Vector3 point = Vector3.Lerp(Samples[i], Samples[i + 1], f);
                float square = SquareXZ(position - point);
                if (square < best) { best = square; closest = point; distance = ArcLengths[i] + f * length; }
            }
            return new RouteProjection(position, closest, distance);
        }
        private static float SegmentFraction(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a, ap = p - a; ap.y = 0;
            return Mathf.Clamp01(Vector3.Dot(ap, ab) / Mathf.Max(ab.sqrMagnitude, .00001f));
        }
        private static float SquareXZ(Vector3 d) => d.x*d.x + d.z*d.z;
        private static void Locate(float distance, out int index, out float fraction)
        {
            int low = 0, high = SamplesCount;
            while (high - low > 1) { int middle = (low + high) / 2; if (ArcLengths[middle] < distance) low = middle; else high = middle; }
            index = low; fraction = Mathf.InverseLerp(ArcLengths[low], ArcLengths[high], distance);
        }
        private static void CurvePosition(float raw, out int index, out float fraction)
        {
            float scaled = Mathf.Clamp01(raw) * Curves.Length;
            index = Mathf.Min((int)scaled, Curves.Length - 1); fraction = scaled - index;
        }
        private static Vector3[] BuildSamples()
        {
            var points = new Vector3[SamplesCount + 1];
            for (int i = 0; i <= SamplesCount; i++)
            {
                CurvePosition(i / (float)SamplesCount, out int curve, out float t);
                Vector2[] p = Curves[curve]; float q = 1-t;
                Vector2 v = q*q*q*p[0] + 3*q*q*t*p[1] + 3*q*t*t*p[2] + t*t*t*p[3];
                points[i] = new Vector3(v.x, 0, v.y);
            }
            return points;
        }
        private static float[] BuildArcLengths()
        {
            var lengths = new float[SamplesCount + 1];
            for (int i = 1; i <= SamplesCount; i++) lengths[i] = lengths[i-1] + Vector3.Distance(Samples[i-1], Samples[i]);
            return lengths;
        }
    }
}
