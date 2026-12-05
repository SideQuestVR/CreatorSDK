using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BS
{
    public partial class BSTeleporter
    {
        // Reach through: what part of an avatar has been pushed through a walk-through portal's doorway also shows
        // coming out of its destination, so a hand put into one portal reaches out of the other, in the portal's view
        // and to anyone there. What is behind the entrance is hidden by the portal surface (it writes depth).
        const float ReachDepth = 1.5f;
        static readonly List<Renderer> s_reachRenderers = new List<Renderer>();
        static readonly Dictionary<(SkinnedMeshRenderer, BSTeleporter), Mesh> s_reachMeshes =
            new Dictionary<(SkinnedMeshRenderer, BSTeleporter), Mesh>();
        static readonly List<(SkinnedMeshRenderer, BSTeleporter)> s_reachStale = new List<(SkinnedMeshRenderer, BSTeleporter)>();
        static readonly List<Vector3> s_reachVertices = new List<Vector3>();
        static readonly List<bool> s_reachThrough = new List<bool>();
        static readonly List<int> s_reachSource = new List<int>();
        static readonly List<int> s_reachKept = new List<int>();
        static readonly List<Material> s_reachMaterials = new List<Material>();
        static MaterialPropertyBlock s_reachBlock;
        static int s_reachFrame = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void InstallReach()
        {
            RenderPipelineManager.beginContextRendering -= DrawReach;
            RenderPipelineManager.beginContextRendering += DrawReach;
            s_reachFrame = -1;
            foreach (var mesh in s_reachMeshes.Values) if (mesh) Destroy(mesh);
            s_reachMeshes.Clear();
        }

        // Before any camera renders, the portal captures included; once a frame.
        static void DrawReach(ScriptableRenderContext context, List<Camera> cameras)
        {
            if (!Application.isPlaying || s_reachFrame == Time.frameCount) return;
            s_reachFrame = Time.frameCount;
            ForgetStaleReach();
            if (MirrorAvatars.Collect == null) return;
            s_reachRenderers.Clear();
            foreach (var portal in enabledPortals)
            {
                if (!portal || !portal.walkThrough || !portal.HasDestination) continue;
                var aperture = portal.walkAperture != null && portal.walkAperture.enabled && portal.walkAperture.isTrigger
                    ? portal.walkAperture : portal.FindAperture();
                if (aperture == null) continue;
                if (s_reachRenderers.Count == 0)
                {
                    MirrorAvatars.Collect(s_reachRenderers);
                    if (s_reachRenderers.Count == 0) return;
                }
                foreach (var r in s_reachRenderers)
                    if (r is SkinnedMeshRenderer skinned && skinned && skinned.sharedMesh) portal.DrawReach(skinned, aperture);
            }
        }

        void DrawReach(SkinnedMeshRenderer source, Collider aperture)
        {
            var normal = transform.forward;
            var origin = transform.position;
            // Someone pushing in from the front: their middle is in front of the plane, a part of them past it.
            var bounds = source.bounds;
            if (Vector3.Dot(normal, bounds.center - origin) >= 0f || !bounds.Intersects(aperture.bounds)) return;
            var extents = bounds.extents;
            var deepest = Vector3.Dot(normal, bounds.center - origin) + Mathf.Abs(normal.x) * extents.x
                + Mathf.Abs(normal.y) * extents.y + Mathf.Abs(normal.z) * extents.z;
            if (deepest <= 0f) return;

            var key = (source, this);
            if (!s_reachMeshes.TryGetValue(key, out var mesh) || !mesh)
            {
                mesh = new Mesh { name = "Reach " + source.name, hideFlags = HideFlags.HideAndDontSave };
                mesh.MarkDynamic();
                s_reachMeshes[key] = mesh;
            }
            source.BakeMesh(mesh, true);
            var toWorld = Matrix4x4.TRS(source.transform.position, source.transform.rotation, Vector3.one);
            mesh.GetVertices(s_reachVertices);
            s_reachThrough.Clear();
            var box = aperture as BoxCollider;
            var toDoorway = box != null ? box.transform.worldToLocalMatrix : Matrix4x4.identity;
            var any = false;
            foreach (var vertex in s_reachVertices)
            {
                var world = toWorld.MultiplyPoint3x4(vertex);
                var depth = Vector3.Dot(normal, world - origin);
                var through = depth > 0f && depth < ReachDepth && InDoorway(aperture, box, toDoorway, world - normal * depth);
                s_reachThrough.Add(through);
                any |= through;
            }
            if (!any) return;

            // Keep the triangles that have passed through; the rest would stand behind the destination.
            var kept = 0;
            for (var submesh = 0; submesh < mesh.subMeshCount; submesh++)
            {
                s_reachKept.Clear();
                if (mesh.GetTopology(submesh) == MeshTopology.Triangles)
                {
                    mesh.GetIndices(s_reachSource, submesh);
                    for (var i = 0; i + 2 < s_reachSource.Count; i += 3)
                    {
                        int a = s_reachSource[i], b = s_reachSource[i + 1], c = s_reachSource[i + 2];
                        if (!s_reachThrough[a] && !s_reachThrough[b] && !s_reachThrough[c]) continue;
                        s_reachKept.Add(a);
                        s_reachKept.Add(b);
                        s_reachKept.Add(c);
                    }
                }
                mesh.SetIndices(s_reachKept, MeshTopology.Triangles, submesh, false);
                kept += s_reachKept.Count;
            }
            if (kept == 0) return;

            var matrix = PortalMapping(new Pose(origin, transform.rotation), DestinationPose) * toWorld;
            source.GetSharedMaterials(s_reachMaterials);
            s_reachBlock ??= new MaterialPropertyBlock();
            for (var submesh = 0; submesh < mesh.subMeshCount && s_reachMaterials.Count > 0; submesh++)
            {
                var material = s_reachMaterials[Mathf.Min(submesh, s_reachMaterials.Count - 1)];
                if (!material) continue;
                // Tints live in property blocks: per material slot, else the renderer's.
                source.GetPropertyBlock(s_reachBlock, Mathf.Min(submesh, s_reachMaterials.Count - 1));
                if (s_reachBlock.isEmpty) source.GetPropertyBlock(s_reachBlock);
                var parameters = new RenderParams(material)
                {
                    layer = source.gameObject.layer,
                    renderingLayerMask = source.renderingLayerMask,
                    shadowCastingMode = ShadowCastingMode.Off,
                    receiveShadows = source.receiveShadows,
                    matProps = s_reachBlock.isEmpty ? null : s_reachBlock,
                };
                Graphics.RenderMesh(parameters, mesh, submesh, matrix);
            }
        }

        // The doorway is the trigger's face: a box's width and height, any other collider's bounds.
        static bool InDoorway(Collider aperture, BoxCollider box, Matrix4x4 toDoorway, Vector3 point)
        {
            if (box != null)
            {
                var local = toDoorway.MultiplyPoint3x4(point) - box.center;
                return Mathf.Abs(local.x) <= box.size.x * .5f && Mathf.Abs(local.y) <= box.size.y * .5f;
            }
            return aperture.bounds.Contains(point);
        }

        static void ForgetStaleReach()
        {
            s_reachStale.Clear();
            foreach (var entry in s_reachMeshes)
                if (!entry.Key.Item1 || !entry.Key.Item2)
                    s_reachStale.Add(entry.Key);
            foreach (var key in s_reachStale)
            {
                if (s_reachMeshes[key]) Destroy(s_reachMeshes[key]);
                s_reachMeshes.Remove(key);
            }
        }
    }
}
