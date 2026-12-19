using OpenTK.Mathematics;
using System;
using System.Collections.Generic;
using System.Text;

namespace LibGFX.Graphics.RenderTarget
{
    public class PointLight3DShadowMap : IRenderTarget
    {
        public int FramebufferId { get; set; }
        public int TextureId { get; set; }
        public int MaxLights { get; set; }
        public Vector2i Size { get; set; } = new Vector2i(1024, 1024);
        public int Layers { get; internal set; }

        public PointLight3DShadowMap(int maxLights = 16)
        {
            MaxLights = maxLights;
        }

        public RenderTargetScope Begin(IRenderDevice renderDevice)
        {
            return new RenderTargetScope(this, renderDevice);
        }
    }
}
