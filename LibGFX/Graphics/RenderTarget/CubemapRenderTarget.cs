using OpenTK.Mathematics;
using System;
using System.Collections.Generic;
using System.Text;

namespace LibGFX.Graphics.RenderTarget
{
    public class CubemapRenderTarget : IRenderTarget
    {
        public int FramebufferId { get; set; }
        public int TextureId { get; set; }
        public int DepthBufferId { get; set; }
        public Vector2i Size { get; set; } = new Vector2i(512, 512);
        public GFXColorFormatHint InternalFormat { get; set; } = GFXColorFormatHint.RGBA;
        public GFXColorFormatHint ColorFormat { get; set; } = GFXColorFormatHint.RGBA;

        public static CubemapRenderTarget CreateWithHalfFloatPixelFormat(int width, int height)
        {
            return new CubemapRenderTarget
            {
                Size = new Vector2i(width, height),
                InternalFormat = GFXColorFormatHint.RGBA16F,
                ColorFormat = GFXColorFormatHint.RGBA
            };
        }

        public RenderTargetScope Begin(IRenderDevice renderDevice)
        {
            return new RenderTargetScope(this, renderDevice);
        }
    }
}
