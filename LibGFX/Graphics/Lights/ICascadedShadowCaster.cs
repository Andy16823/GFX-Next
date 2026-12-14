using System;
using System.Collections.Generic;
using System.Text;

namespace LibGFX.Graphics.Lights
{
    public interface ICascadedShadowCaster
    {
        void RenderCascadedShadows(IRenderDevice renderer, Viewport viewport, DirectionalLight3D directionalLight);
    }
}
