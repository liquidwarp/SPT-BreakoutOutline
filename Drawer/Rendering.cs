using System;
using UnityEngine;

namespace BreakoutOutlines.Drawer
{
    public partial class LootOutlineController
    {
        // Shared by all passes recorded in the current command buffer.
        private Color _cachedItemColor;
        private Color _cachedContColor;
        private float _cachedBodyBias;
        private float _cachedOccl;

        private void RebuildCommandBuffer()
        {
            _cmd.Clear();
            _visibleIdxScratch.Clear();
            RecordRenderDimensions(_attachedCam);

            bool hasOutput = _drawObjects.Count > 0 && CollectVisibleObjects();
            bool useDepth = hasOutput && Plugin.LineOfSightCheck.Value;
            ApplyDepthMode(_attachedCam, useDepth);
            if (!hasOutput) return;

            _cachedBodyBias = Plugin.BodyDepthBias.Value;
            _cachedOccl = useDepth ? 1f : 0f;
            if (_useMaskEdge) RecordMaskEdge();
            else RecordThreePass();
        }

        private bool CollectVisibleObjects()
        {
            GeometryUtility.CalculateFrustumPlanes(_attachedCam, _frustumPlanes);
            _cachedItemColor = GetOutlineColor(false);
            _cachedContColor = GetOutlineColor(true);
            bool hasFill = _useMaskEdge && (Plugin.InteriorTint.Value > 0f || Plugin.InteriorShimmer.Value > 0f);
            bool hasOutput = false;

            for (int i = 0; i < _drawObjects.Count; i++)
            {
                var target = _drawObjects[i];
                if (!TryGetVisibleBounds(target.Entries, out var bounds)) continue;

                // Transparent masks still affect overlapping outlines, so keep their draw order.
                _visibleIdxScratch.Add(i);
                // The fallback shader needs the current center, even for moving objects.
                if (_useThreePass)
                {
                    target.Bounds = bounds;
                    _drawObjects[i] = target;
                }

                float alpha = target.IsContainer ? _cachedContColor.a : _cachedItemColor.a;
                if (target.Fade > 0f && (alpha > 0f || (hasFill && !target.IsBody)))
                    hasOutput = true;
            }

            return hasOutput;
        }

        private static bool HasSkinnedMeshRenderers(MeshEntry[] entries)
        {
            for (int i = 0; i < entries.Length; i++)
            {
                if (entries[i].Smr != null)
                    return true;
            }

            return false;
        }

        private void PrecomputeMatrices(MeshEntry[] entries)
        {
            if (_matrixBuffer.Length < entries.Length)
                _matrixBuffer = new Matrix4x4[Mathf.Max(entries.Length, _matrixBuffer.Length * 2)];

            for (int i = 0; i < entries.Length; i++)
            {
                ref readonly var entry = ref entries[i];
                if (entry.Smr != null) continue;
                _matrixBuffer[i] = entry.Tx != null ? entry.Tx.localToWorldMatrix * entry.LocalOffset : entry.FixedMatrix;
            }
        }

        private void DrawStaticMeshes(MeshEntry[] entries, Material material, MaterialPropertyBlock properties = null)
        {
            for (int i = 0; i < entries.Length; i++)
            {
                ref readonly var entry = ref entries[i];
                if (entry.Mesh == null || !IsLiveRenderer(entry.Rend, entry)) continue;

                int count = entry.Mesh.subMeshCount;
                for (int s = 0; s < count; s++)
                    _cmd.DrawMesh(entry.Mesh, _matrixBuffer[i], material, s, 0, properties);
            }
        }

        private void DrawSkinnedMeshes(MeshEntry[] entries, Material material)
        {
            foreach (ref readonly var entry in entries.AsSpan())
            {
                var renderer = entry.Smr;
                if (!IsLiveRenderer(renderer, entry)) continue;

                var mesh = renderer.sharedMesh;
                if (mesh == null) continue;
                int count = mesh.subMeshCount;
                for (int s = 0; s < count; s++)
                    _cmd.DrawRenderer(renderer, material, s, 0);
            }
        }

        private static bool IsLiveRenderer(Renderer renderer, in MeshEntry entry)
        {
            if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy) return false;
            if (entry.Source == null) return false;

            var transform = renderer.transform;
            if (transform != entry.Source && !transform.IsChildOf(entry.Source)) return false;
            return entry.SourceRoot == null || transform.root == entry.SourceRoot;
        }

        // Cached bounds can outlive the last active renderer and trigger an empty fullscreen pass.
        private bool TryGetVisibleBounds(MeshEntry[] entries, out Bounds bounds)
        {
            bounds = default;
            bool hasBounds = false;
            foreach (ref readonly var entry in entries.AsSpan())
            {
                Renderer renderer = entry.Smr != null ? entry.Smr : entry.Rend;
                if (!IsLiveRenderer(renderer, entry)) continue;
                var mesh = entry.Smr != null ? entry.Smr.sharedMesh : entry.Mesh;
                if (mesh == null || mesh.subMeshCount == 0) continue;

                var current = renderer.bounds;
                if (hasBounds) bounds.Encapsulate(current);
                else bounds = current;
                hasBounds = true;
            }

            return hasBounds && GeometryUtility.TestPlanesAABB(_frustumPlanes, bounds);
        }
    }
}
