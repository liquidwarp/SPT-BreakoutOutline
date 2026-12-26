using UnityEngine;

namespace BreakoutOutlines.Drawer
{
    public partial class LootOutlineController
    {
        private void RecordThreePass()
        {
            float widthPx = Plugin.OutlineWidth.Value;
            float widthNdc = _recordedScreenHeight > 0 ? widthPx * 2f / _recordedScreenHeight : widthPx * 0.003f;

            _itemDrawMat.SetFloat(PROP_DepthOcclude, _cachedOccl);
            _contDrawMat.SetFloat(PROP_DepthOcclude, _cachedOccl);
            _bodyDrawMat.SetFloat(PROP_DepthOcclude, _cachedOccl);
            _bodyDrawMat.SetFloat(PROP_DepthBias, _cachedBodyBias);

            foreach (int index in _visibleIdxScratch)
            {
                var d = _drawObjects[index];
                var stencilMat = d.IsContainer ? _contStencilMat : _itemStencilMat;
                var drawMat = d.IsBody ? _bodyDrawMat : (d.IsContainer ? _contDrawMat : _itemDrawMat);
                var clearMat = d.IsContainer ? _contClearMat : _itemClearMat;
                var color = HighlightColor(d, _cachedItemColor, _cachedContColor);
                color.a *= d.Fade;

                PrecomputeMatrices(d.Entries);
                Vector3 centre = d.Bounds.center;

                _mpb.Clear();
                _mpb.SetColor(PROP_OutlineColor, color);
                _mpb.SetFloat(PROP_OutlineWidth, widthNdc);
                _mpb.SetVector(PROP_ObjectCenter, new Vector4(centre.x, centre.y, centre.z, 1f));

                DrawStaticMeshes(d.Entries, stencilMat);
                DrawStaticMeshes(d.Entries, drawMat, _mpb);
                DrawStaticMeshes(d.Entries, clearMat);

                // Skinned (dead bodies)
                if (HasSkinnedMeshRenderers(d.Entries))
                {
                    _cmd.SetGlobalVector(PROP_ObjectCenter, new Vector4(centre.x, centre.y, centre.z, d.Bounds.extents.magnitude));
                    _cmd.SetGlobalColor(PROP_OutlineColor, color);
                    _cmd.SetGlobalFloat(PROP_OutlineWidth, widthNdc);

                    DrawSkinnedMeshes(d.Entries, stencilMat);
                    DrawSkinnedMeshes(d.Entries, drawMat);
                    DrawSkinnedMeshes(d.Entries, clearMat);
                }
            }
        }
    }
}
