using System;
using EFT.CameraControl;
using UnityEngine;

namespace BreakoutOutlines.Drawer
{
    public partial class LootOutlineController
    {
        private Camera ResolveFpsCamera()
        {
            if (_mainCam != null) return _mainCam;

            try
            {
                var inst = CameraManager.Instance;

                if (inst != null)
                {
                    _mainCam = inst.Camera;
                }
            }
            catch
            {
                // Yes
            }

            return _mainCam;
        }

        private void EnsureCommandBufferAttached()
        {
            if (_cmd == null) return;
            var cam = _mainCam;
            if (cam == _attachedCam) return;
            DetachCommandBuffer();
            if (cam == null) return;

            cam.AddCommandBuffer(OutlineEvent, _cmd);
            _attachedCam = cam;
            _drawListDirty = true;
            if (Plugin.DebugLogging.Value) LogOcclusionDiag(cam);
        }

        private void DetachCommandBuffer()
        {
            if (_attachedCam != null)
            {
                try
                {
                    _attachedCam.RemoveCommandBuffer(OutlineEvent, _cmd);
                    ApplyDepthMode(_attachedCam, false);
                }
                catch (Exception ex)
                {
                    Plugin.LogSource?.LogWarning($"Failed to detach outline buffer: {ex.Message}");
                }
            }

            _attachedCam = null;
            _addedDepth = false;
        }

        private bool RenderDimensionsChanged()
        {
            var cam = _attachedCam;
            var target = cam.targetTexture;
            return cam.pixelWidth != _recordedCameraWidth || cam.pixelHeight != _recordedCameraHeight
                   || Screen.width != _recordedScreenWidth || Screen.height != _recordedScreenHeight
                   || (target != null ? target.GetInstanceID() : 0) != _recordedTargetTextureId
                   || (target != null ? target.width : 0) != _recordedTargetWidth
                   || (target != null ? target.height : 0) != _recordedTargetHeight;
        }

        private void RecordRenderDimensions(Camera cam)
        {
            _recordedCameraWidth = cam.pixelWidth;
            _recordedCameraHeight = cam.pixelHeight;
            _recordedScreenWidth = Screen.width;
            _recordedScreenHeight = Screen.height;
            var target = cam.targetTexture;
            _recordedTargetTextureId = target != null ? target.GetInstanceID() : 0;
            _recordedTargetWidth = target != null ? target.width : 0;
            _recordedTargetHeight = target != null ? target.height : 0;
        }

        private void ApplyDepthMode(Camera cam, bool needed)
        {
            if (needed)
            {
                var mode = cam.depthTextureMode;
                if ((mode & DepthTextureMode.Depth) != 0) return;
                cam.depthTextureMode = mode | DepthTextureMode.Depth;
                _addedDepth = true;
            }
            else if (_addedDepth)
            {
                cam.depthTextureMode &= ~DepthTextureMode.Depth;
                _addedDepth = false;
            }
        }

        private void LogOcclusionDiag(Camera cam)
        {
            try
            {
                var depthTex = Shader.GetGlobalTexture("_CameraDepthTexture");
                string depthDesc = depthTex != null ? $"{depthTex.name} {depthTex.width}x{depthTex.height}" : "NULL(at-Update; may still bind during render)";

                float itemOcc = _itemDrawMat != null ? _itemDrawMat.GetFloat("_DepthOcclude") : -1f;
                int itemZ = _itemDrawMat != null ? _itemDrawMat.GetInt("_ZTest") : -1;

                Plugin.LogSource?.LogInfo("[BreakoutOutline][OCCLUSION DIAG] " + $"cam='{cam.name}' renderPath={cam.actualRenderingPath} "
                                                                               + $"hdr={cam.allowHDR} msaa={cam.allowMSAA} depthMode={cam.depthTextureMode} "
                                                                               + $"addedDepth={_addedDepth} "
                                                                               + $"event={OutlineEvent} | _CameraDepthTexture={depthDesc} | "
                                                                               + $"losCfg={Plugin.LineOfSightCheck.Value} itemDepthOcclude={itemOcc} itemZTest={itemZ} "
                                                                               + $"| maskEdge={_useMaskEdge} threePass={_useThreePass}");
            }
            catch (Exception e)
            {
                Plugin.LogSource?.LogWarning($"[LootOutline][OCCLUSION DIAG] failed: {e.Message}");
            }
        }
    }
}
