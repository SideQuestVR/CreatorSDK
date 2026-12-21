using Unity.Burst;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine.Jobs;

namespace BS.Jobs
{
    // Reading is one job per buffer, so a buffer that is not wanted needs no stand-in array.

    [BurstCompile]
    internal struct ReadPositionsJob : IJobParallelForTransform
    {
        public NativeArray<float4> output;
        public bool local;

        public void Execute(int index, TransformAccess transform)
        {
            if (index >= output.Length || !transform.isValid) return;
            var p = local ? transform.localPosition : transform.position;
            output[index] = new float4(p.x, p.y, p.z, 0f);
        }
    }

    [BurstCompile]
    internal struct ReadRotationsJob : IJobParallelForTransform
    {
        public NativeArray<float4> output;
        public bool local;

        public void Execute(int index, TransformAccess transform)
        {
            if (index >= output.Length || !transform.isValid) return;
            var q = local ? transform.localRotation : transform.rotation;
            output[index] = new float4(q.x, q.y, q.z, q.w);
        }
    }

    [BurstCompile]
    internal struct ReadScalesJob : IJobParallelForTransform
    {
        public NativeArray<float4> output;

        public void Execute(int index, TransformAccess transform)
        {
            if (index >= output.Length || !transform.isValid) return;
            var s = transform.localScale;
            output[index] = new float4(s.x, s.y, s.z, 0f);
        }
    }

    /// <summary>
    /// Writes buffers to transforms. An element that is not a finite number is skipped, and so is a transform that
    /// has been destroyed. A rotation is normalised first, and skipped when it has no length.
    /// </summary>
    [BurstCompile]
    internal struct WriteTransformsJob : IJobParallelForTransform
    {
        [ReadOnly] public NativeArray<float4> positions;
        [ReadOnly] public NativeArray<float4> rotations;
        [ReadOnly] public NativeArray<float4> scales;
        public bool hasPositions;
        public bool hasRotations;
        public bool hasScales;
        public bool local;

        public void Execute(int index, TransformAccess transform)
        {
            if (!transform.isValid) return;

            if (hasPositions && index < positions.Length)
            {
                float3 p = positions[index].xyz;
                if (math.all(math.isfinite(p)))
                {
                    if (local) transform.localPosition = p;
                    else transform.position = p;
                }
            }

            if (hasRotations && index < rotations.Length)
            {
                float4 q = rotations[index];
                float size = math.lengthsq(q);
                if (math.all(math.isfinite(q)) && math.isfinite(size) && size > 1E-12f)
                {
                    var rotation = new quaternion(q / math.sqrt(size));
                    if (local) transform.localRotation = rotation;
                    else transform.rotation = rotation;
                }
            }

            if (hasScales && index < scales.Length)
            {
                float3 s = scales[index].xyz;
                if (math.all(math.isfinite(s))) transform.localScale = s;
            }
        }
    }
}
