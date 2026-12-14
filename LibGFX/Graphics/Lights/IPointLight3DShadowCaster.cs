using Assimp;
using LibGFX.Core;
using System;
using System.Collections.Generic;
using System.Text;

namespace LibGFX.Graphics.Lights
{
    public interface IPointLight3DShadowCaster
    {
        /// <summary>
        /// Called on the point light shadow cast
        /// </summary>
        /// <param name="renderer"></param>
        /// <param name="viewport"></param>
        public void RenderPointLightShadow(IRenderDevice renderer, Viewport viewport, PointLight3D pointLight, PointLightFace face);
    }
}
