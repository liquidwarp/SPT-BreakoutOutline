using UnityEngine;
using UnityEngine.Rendering;

namespace BreakoutOutlines.Drawer
{
    public partial class LootOutlineController
    {
        private void RecordMaskEdge()
        {
            // Allocate mask RT: RGB = colour, A = signed eye-depth
            int w = Mathf.Max(1, _recordedTargetWidth > 0 ? _recordedTargetWidth : _recordedCameraWidth);
            int h = Mathf.Max(1, _recordedTargetHeight > 0 ? _recordedTargetHeight : _recordedCameraHeight);
            _cmd.GetTemporaryRT(_maskRtId, w, h, 0, FilterMode.Point, RenderTextureFormat.ARGBHalf);
            _cmd.GetTemporaryRT(_fadeRtId, w, h, 0, FilterMode.Point, RenderTextureFormat.RGHalf);
            _cmd.SetRenderTarget(_maskRtId);
            _cmd.ClearRenderTarget(false, true, Color.clear);

            // Render all silhouettes to mask RT
            foreach (int index in _visibleIdxScratch)
            {
                var d = _drawObjects[index];
                Color color = HighlightColor(d, _cachedItemColor, _cachedContColor);
                float bias = d.IsBody ? _cachedBodyBias : ItemDepthBias;

                PrecomputeMatrices(d.Entries);
                _mpb.Clear();
                _mpb.SetColor(PROP_OutlineColor, color);
                _mpb.SetFloat(PROP_DepthOcclude, _cachedOccl);
                _mpb.SetFloat(PROP_DepthBias, bias);
                _mpb.SetFloat(PROP_MaskBodyFlag, d.IsBody ? 1f : 0f);
                _mpb.SetFloat(PROP_MaskFadeOnly, 0f);

                DrawStaticMeshes(d.Entries, _maskMat, _mpb);

                if (HasSkinnedMeshRenderers(d.Entries))
                {
                    _cmd.SetGlobalColor(PROP_OutlineColor, color);
                    _cmd.SetGlobalFloat(PROP_DepthOcclude, _cachedOccl);
                    _cmd.SetGlobalFloat(PROP_DepthBias, bias);
                    _cmd.SetGlobalFloat(PROP_MaskBodyFlag, d.IsBody ? 1f : 0f);
                    _cmd.SetGlobalFloat(PROP_MaskFadeOnly, 0f);

                    DrawSkinnedMeshes(d.Entries, _maskMat);
                }
            }

            // Render fade mask (per-object opacity)
            _cmd.SetRenderTarget(_fadeRtId);
            _cmd.ClearRenderTarget(false, true, Color.clear);
            _maskMat.SetFloat(PROP_InteriorTint, Plugin.InteriorTint.Value);
            _maskMat.SetFloat(PROP_InteriorShimmer, Plugin.InteriorShimmer.Value);
            RecordFadeMaskPass();

            // Single fullscreen edge detection pass
            float widthPx = Plugin.OutlineWidth.Value;
            _edgeMat.SetFloat(PROP_OutlineWidthPx, widthPx);
            _edgeMat.SetFloat(PROP_EdgeOcclude, _cachedOccl);
            _edgeMat.SetFloat(PROP_EdgeDepthBiasItem, EdgeItemDepthBias);
            _edgeMat.SetFloat(PROP_EdgeDepthBiasBody, _cachedBodyBias);
            _edgeMat.SetFloat(PROP_OutlineAlpha, 1f);
            _cmd.SetGlobalTexture(PROP_FadeTex, _fadeRtId);

            _cmd.Blit(_maskRtId, BuiltinRenderTextureType.CameraTarget, _edgeMat);
            _cmd.ReleaseTemporaryRT(_maskRtId);
            _cmd.ReleaseTemporaryRT(_fadeRtId);
        }

        private void RecordFadeMaskPass()
        {
            float interiorScale = _limitOpacityForNightVision ? 0.5f : 1f;

            foreach (int index in _visibleIdxScratch)
            {
                var d = _drawObjects[index];
                Color objectColor = d.IsContainer ? _cachedContColor : _cachedItemColor;
                var opacity = new Vector4(objectColor.a * d.Fade, interiorScale * d.Fade, 0f, 0f);
                float bias = d.IsBody ? _cachedBodyBias : ItemDepthBias;

                PrecomputeMatrices(d.Entries);
                _mpb.Clear();
                _mpb.SetVector(PROP_HighlightOpacity, opacity);
                _mpb.SetFloat(PROP_MaskFadeOnly, 1f);
                _mpb.SetFloat(PROP_DepthBias, bias);
                _mpb.SetFloat(PROP_DepthOcclude, _cachedOccl);
                DrawStaticMeshes(d.Entries, _maskMat, _mpb);

                if (!HasSkinnedMeshRenderers(d.Entries)) continue;

                _cmd.SetGlobalVector(PROP_HighlightOpacity, opacity);
                _cmd.SetGlobalFloat(PROP_MaskFadeOnly, 1f);
                _cmd.SetGlobalFloat(PROP_DepthBias, bias);
                _cmd.SetGlobalFloat(PROP_DepthOcclude, _cachedOccl);
                DrawSkinnedMeshes(d.Entries, _maskMat);
            }
        }
    }
}
