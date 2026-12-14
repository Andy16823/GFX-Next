using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace LibGFX.Graphics.Shader
{
    public class InstancedPointLightShadowShader : RenderShader
    {
        public InstancedPointLightShadowShader()
        {
            this.VertexShader = new Shader(@"
                #version 430 core
                layout (location = 0) in vec3 inPosition;

                layout(binding = 0, std430, row_major) buffer matrixBuffer {
                    mat4 modelMatrices[];
                };

                layout(std430, binding = 1) buffer extrasBuffer {
                    vec4 extraBuffer[];
                };

                out vec3 fragPos;
                out flat int visibility;

                uniform mat4 p_mat;
                uniform mat4 v_mat;
                uniform mat4 mesh_matrix;

                void main()
                {
                    mat4 m_mat = mesh_matrix * modelMatrices[gl_InstanceID];                     
                    vec4 worldPosition = vec4(inPosition, 1.0) * m_mat;
                    fragPos = worldPosition.xyz;
                    visibility = int(extraBuffer[gl_InstanceID].x);
                    gl_Position =  worldPosition * v_mat * p_mat;
                }
            ");

            this.FragmentShader = new Shader(@"
                #version 430 core

                in vec3 fragPos;
                in flat int visibility;

                uniform vec3 lightPos;
                uniform float farPlane;

                void main()
                {
                    if (visibility == 0)
                    {
                        discard;
                    }
                    float lightDistance = length(fragPos - lightPos);
                    gl_FragDepth = lightDistance / farPlane;
                }
            ");
        }
    }
}
