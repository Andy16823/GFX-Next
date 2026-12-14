using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace LibGFX.Graphics.Shader
{
    public class PointLightShadowShader : RenderShader
    {
        public PointLightShadowShader()
        {
            this.VertexShader = new Shader(@"
                #version 460 core
                layout (location = 0) in vec3 inPosition;

                out vec3 fragPos;

                uniform mat4 p_mat;
                uniform mat4 v_mat;
                uniform mat4 m_mat;

                void main()
                {
                    vec4 worldPosition = vec4(inPosition, 1.0) * m_mat;
                    fragPos = worldPosition.xyz;
                    gl_Position =  worldPosition * v_mat * p_mat;
                }
            ");

            this.FragmentShader = new Shader(@"
                #version 460 core

                uniform vec3 lightPos;
                uniform float farPlane;

                in vec3 fragPos;

                void main()
                { 
                    float lightDistance = length(fragPos - lightPos);
                    gl_FragDepth = lightDistance / farPlane;
                }
            ");
        }
    }
}
