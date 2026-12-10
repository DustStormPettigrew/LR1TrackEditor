using System.Linq;

namespace LR1TrackEditor
{
    public partial class GameView
    {
        internal void ApplyDisplaySettings(Settings settings)
        {
            this.doTextures = settings.doTextures;
            this.doTextureTransparency = settings.doTextureTransparency;
            this.doVertexColors = settings.doVertexColors;
            this.doDrawSKB = settings.doSkybox;
            this.doDrawPWB = settings.doDrawPWB;
            this.doDrawRRB = settings.doDrawRRB;
            this.doDrawGHB = settings.doDrawGHB;
            this.doDrawSPB = settings.doDrawSPB;
            this.doDrawCPB = settings.doDrawCPB;
            this.doDrawHZB = settings.doDrawHZB;
            this.doDrawEMB = settings.doDrawEMB;
            this.doDrawCollision = settings.doDrawCollision;
            this.doDrawCheckpointCollision = settings.doDrawCheckpointCollision;
            this.doDrawTriggerCollision = settings.doDrawTriggerCollision;
            this.doDrawEnvironmentTRB = settings.doDrawEnvironmentTRB;
            this.doDrawMainTRB = settings.doDrawMainTRB;
            if (this.cameraPaths != null)
                foreach (CameraPathEntry path in this.cameraPaths) path.Visible = settings.doDrawCameraPath;
        }

        internal void CaptureDisplaySettings(Settings settings)
        {
            settings.doTextures = this.doTextures;
            settings.doTextureTransparency = this.doTextureTransparency;
            settings.doVertexColors = this.doVertexColors;
            settings.doSkybox = this.doDrawSKB;
            settings.doDrawPWB = this.doDrawPWB;
            settings.doDrawRRB = this.doDrawRRB;
            settings.doDrawGHB = this.doDrawGHB;
            settings.doDrawSPB = this.doDrawSPB;
            settings.doDrawCPB = this.doDrawCPB;
            settings.doDrawHZB = this.doDrawHZB;
            settings.doDrawEMB = this.doDrawEMB;
            settings.doDrawCollision = this.doDrawCollision;
            settings.doDrawCheckpointCollision = this.doDrawCheckpointCollision;
            settings.doDrawTriggerCollision = this.doDrawTriggerCollision;
            settings.doDrawEnvironmentTRB = this.doDrawEnvironmentTRB;
            settings.doDrawMainTRB = this.doDrawMainTRB;
            CameraPathEntry camera = this.cameraPaths?.FirstOrDefault();
            if (camera != null) settings.doDrawCameraPath = camera.Visible;
        }
    }
}
