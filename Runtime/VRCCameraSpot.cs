using UdonSharp;
using UnityEngine;
using VRC.SDK3.Rendering;
using VRC.SDKBase;

namespace PuetsuaWorkshop.VRCCameraSpot
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class VRCCameraSpot : UdonSharpBehaviour
    {
        [Header("Camera Feed")]
        [SerializeField] private Camera sourceCamera;
        [SerializeField] private RenderTexture sourceTexture;

        [Header("Overlay")]
        [SerializeField] private Material spotMaterial;
        [SerializeField] private Renderer spotRenderer;

        [Header("Performance")]
        [Tooltip("Feeds wider than this show a live preview at Preview Width; the full-resolution feed only renders every High Res Interval seconds.")]
        [SerializeField] private int liveMaxWidth = 2560;
        [SerializeField] private int previewWidth = 1920;
        [Tooltip("Seconds between full-resolution renders while a camera is in the spot.")]
        [SerializeField] private float highResInterval = 0.25f;

        private Material _overlayMaterial;
        private RenderTexture _previewTexture;
        private bool _cameraInside;
        private float _nextHighResTime;

        private void Start()
        {
            // The source camera renders on demand, only while a camera is in the spot.
            if (Utilities.IsValid(sourceCamera))
            {
                sourceCamera.enabled = false;
            }

            ApplyCameraFeed();
        }

        private void LateUpdate()
        {
            if (!Utilities.IsValid(sourceCamera) || !Utilities.IsValid(sourceTexture))
            {
                return;
            }

            if (!IsCameraInside())
            {
                if (_cameraInside)
                {
                    _cameraInside = false;
                    ReleaseTextures();
                }

                return;
            }

            if (!_cameraInside)
            {
                _cameraInside = true;
                _nextHighResTime = 0f;
            }

            if (!UsesPreview())
            {
                RenderInto(sourceTexture);
                return;
            }

            RenderInto(GetPreviewTexture());
            if (Time.time >= _nextHighResTime)
            {
                _nextHighResTime = Time.time + highResInterval;
                RenderInto(sourceTexture);
            }
        }

        private void OnDestroy()
        {
            if (Utilities.IsValid(_previewTexture))
            {
                _previewTexture.Release();
                Destroy(_previewTexture);
            }
        }

        public void RefreshCameraFeed()
        {
            ApplyCameraFeed();
        }

        public void SetSourceTexture(RenderTexture texture)
        {
            if (!Utilities.IsValid(texture) || texture == sourceTexture)
            {
                return;
            }

            RenderTexture previous = sourceTexture;
            sourceTexture = texture;
            _nextHighResTime = 0f;
            ApplyCameraFeed();

            // Free the old resolution's GPU memory; 8K is large.
            if (Utilities.IsValid(previous))
            {
                previous.Release();
            }
        }

        private void ApplyCameraFeed()
        {
            if (Utilities.IsValid(sourceCamera) && Utilities.IsValid(sourceTexture))
            {
                sourceCamera.targetTexture = sourceTexture;
            }

            Material material = GetOverlayMaterial();
            if (Utilities.IsValid(material) && Utilities.IsValid(sourceTexture))
            {
                material.SetTexture("_MainTex", sourceTexture);
                // The shader shows _MainTex only for handheld-camera or screenshot renders larger than the preview.
                material.SetTexture("_PreviewTex", UsesPreview() ? GetPreviewTexture() : sourceTexture);
            }

            if (Utilities.IsValid(spotRenderer))
            {
                spotRenderer.enabled = true;
            }
        }

        // Same test as the overlay shader: distance to the overlay quad, or Force Desktop Spot.
        private bool IsCameraInside()
        {
            Material material = GetOverlayMaterial();
            if (!Utilities.IsValid(material))
            {
                return false;
            }

            if (material.GetFloat("_ForceSpot") > 0f)
            {
                return true;
            }

            float distance = material.GetFloat("_Distance");
            Vector3 spot = spotRenderer.transform.position;

            VRCCameraSettings screen = VRCCameraSettings.ScreenCamera;
            if (screen != null && Vector3.Distance(screen.Position, spot) <= distance)
            {
                return true;
            }

            VRCCameraSettings photo = VRCCameraSettings.PhotoCamera;
            return photo != null && photo.Active && Vector3.Distance(photo.Position, spot) <= distance;
        }

        private bool UsesPreview()
        {
            return Utilities.IsValid(sourceTexture) && sourceTexture.width > liveMaxWidth && previewWidth < sourceTexture.width;
        }

        private RenderTexture GetPreviewTexture()
        {
            int height = Mathf.Max(1, Mathf.RoundToInt(previewWidth * (float)sourceTexture.height / sourceTexture.width));
            if (Utilities.IsValid(_previewTexture))
            {
                if (_previewTexture.width == previewWidth && _previewTexture.height == height)
                {
                    return _previewTexture;
                }

                _previewTexture.Release();
                Destroy(_previewTexture);
            }

            _previewTexture = new RenderTexture(previewWidth, height, 24);
            _previewTexture.antiAliasing = 2;
            return _previewTexture;
        }

        private void RenderInto(RenderTexture target)
        {
            sourceCamera.targetTexture = target;
            sourceCamera.Render();
        }

        // Free GPU memory once no camera is in the spot; Unity recreates the textures on the next render.
        private void ReleaseTextures()
        {
            if (!UsesPreview())
            {
                return;
            }

            sourceTexture.Release();
            if (Utilities.IsValid(_previewTexture))
            {
                _previewTexture.Release();
            }
        }

        // Per-spot material copy, so spots don't overwrite each other's texture
        // or modify the shared material asset in the editor.
        private Material GetOverlayMaterial()
        {
            if (Utilities.IsValid(_overlayMaterial))
            {
                return _overlayMaterial;
            }

            if (!Utilities.IsValid(spotRenderer))
            {
                return null;
            }

            if (Utilities.IsValid(spotMaterial))
            {
                spotRenderer.sharedMaterial = spotMaterial;
            }

            _overlayMaterial = spotRenderer.material;
            return _overlayMaterial;
        }
    }
}
