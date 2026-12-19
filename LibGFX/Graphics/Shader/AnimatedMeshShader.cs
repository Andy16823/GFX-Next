using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace LibGFX.Graphics.Shader
{
    public class AnimatedMeshShader : RenderShader
    {
        public AnimatedMeshShader()
        {
            this.VertexShader = new Shader(@"
                #version 430 core

                layout(location = 0) in vec3 pos;
                layout(location = 1) in vec2 tex;
                layout(location = 2) in vec3 norm;
                layout(location = 3) in vec4 tan;
                layout(location = 4) in ivec4 boneIds; 
                layout(location = 5) in vec4 weights;
	
                uniform mat4 p_mat;
                uniform mat4 v_mat;
                uniform mat4 m_mat;
	
                const int MAX_BONES = 100;
                const int MAX_BONE_INFLUENCE = 4;
                uniform mat4 finalBonesMatrices[MAX_BONES];
	
                out vec2 texCoord;
                out vec4 tangent;  
                out vec3 position;
                out vec3 normal;
                out vec4 fragPosViewSpace;
	
                void main()
                {
                    vec4 totalPosition = vec4(0.0f);
                    for(int i = 0 ; i < MAX_BONE_INFLUENCE ; i++)
                    {
                        if(boneIds[i] == -1) 
                            continue;
                        if(boneIds[i] >=MAX_BONES) 
                        {
                            totalPosition = vec4(pos,1.0f);
                            break;
                        }
                        vec4 localPosition =vec4(pos,1.0f) * finalBonesMatrices[boneIds[i]];
                        totalPosition +=  weights[i] * localPosition;
                        vec3 localNormal = norm * mat3(finalBonesMatrices[boneIds[i]]);
                    }
		
                    mat4 viewModel = m_mat * v_mat;
                    gl_Position = totalPosition * viewModel * p_mat;
                    position = vec3(totalPosition * m_mat);
                    normal = norm * transpose(inverse(mat3(m_mat)));
                    texCoord = tex;
                    tangent = tan;
                    fragPosViewSpace = vec4(position, 1.0) * v_mat;
                }
            ");

            //Creating the fragment shader
            this.FragmentShader = new Shader(@"
                #version 430 core

                in vec3 position;
                in vec3 normal;
                in vec2 texCoord;
                in vec4 tangent;
                in vec4 fragPosViewSpace;

                out vec4 fragColor;
                uniform vec3 viewPos;

                uniform sampler2DArray shadowMap;
                uniform int cascadeCount;
                uniform float cascadePlaneDistances[16];
                uniform mat4 lightSpaceMatrices[16];
                uniform float farPlane;
                uniform int castsShadows;
                uniform int shadowDebugMode;
                uniform samplerCubeArray pointShadowMaps;

                struct DirLight {
                    vec3 direction;
                    vec3 lightColor;
                    float lightIntensity;
                    vec3 ambient;
                    vec3 specular;
                };
                uniform DirLight dirLight;

                struct PointLight {
                    vec4 position;
                    vec4 constantLinearQuadratic;
                    vec4 ambient;
                    vec4 diffuse;
                    vec4 specular;
                };
                layout(std430, binding = 4) buffer PointLightsBuffer {
                    PointLight pointLights[];
                };

                struct Material {
                    sampler2D textureSampler;
                    sampler2D normalSampler;
                    sampler2D specularSampler;
                    vec4 vertexColor;
                    float shininess;
                    bool flipNormal;
                    vec2 uvScale;
                };
                uniform Material material;

                mat3 getTBN(vec4 tangent, vec3 normal, bool flipnormal) {
                   if (flipnormal == false) {
                        normal = -normal;
                    }
                    vec3 T = normalize(tangent.xyz);
                    vec3 N = normalize(normal);
                    vec3 B = cross(N, T)*tangent.w;
                    mat3 TBN = mat3(T, B, N);
                    return TBN;
                }

                vec3 CalcDirLight(DirLight light, vec3 normal, vec3 viewDir, float shadow, vec2 texCoords)
                {
                    vec3 lightDir = normalize(-light.direction);
                    // diffuse shading
                    float diff = max(dot(normal, lightDir), 0.0);
                    // specular shading
                    vec3 reflectDir = reflect(lightDir, normal);
                    float spec = pow(max(dot(viewDir, reflectDir), 0.0), material.shininess);
                    // combine results
                    vec3 ambient  = light.ambient * vec3(texture(material.textureSampler, texCoords));
                    vec3 diffuse  = light.lightColor * diff * vec3(texture(material.textureSampler, texCoords));
                    vec3 specular = light.specular * spec * vec3(texture(material.specularSampler, texCoords));

                    vec3 lightning = (ambient + (1.0 -shadow) * (diffuse + specular));
                    return lightning;
                }  

                vec3 CalcPointLight(PointLight light, vec3 normal, vec3 fragPos, vec3 viewDir, vec2 texCoords, float shadow)
                {
                    vec3 lightPos = light.position.xyz;
                    float constant = light.constantLinearQuadratic.x;
                    float linear = light.constantLinearQuadratic.y;
                    float quadratic = light.constantLinearQuadratic.z;
                    vec3 lambient = light.ambient.xyz;
                    vec3 ldiffuse = light.diffuse.xyz;
                    vec3 lspecular = light.specular.xyz;
                    float range = light.position.w;

                    vec3 lightDir = normalize(-(lightPos - fragPos));
                    // diffuse shading
                    float diff = max(dot(normal, lightDir), 0.0);
                    // specular shading
                    vec3 reflectDir = reflect(lightDir, normal);
                    float spec = pow(max(dot(viewDir, reflectDir), 0.0), material.shininess);
                    // attenuation
                    float distance = length(lightPos - fragPos);
                    float attenuation = 1.0 / (constant + linear * distance + quadratic * (distance * distance));  
                    float rangeFade = 1.0 - smoothstep(range * 0.7, range, distance);
                    attenuation *= rangeFade;
                    // combine results
                    vec3 ambient  = lambient * vec3(texture(material.textureSampler, texCoords));
                    vec3 diffuse  = ldiffuse  * diff * vec3(texture(material.textureSampler, texCoords));
                    vec3 specular = lspecular * spec * vec3(texture(material.specularSampler, texCoords));
                    ambient  *= attenuation;
                    diffuse  *= attenuation;
                    specular *= attenuation;
                    return ambient + (1.0 - shadow) * (diffuse + specular);
                } 

                float ShadowCalculation(vec3 fragPosWorldSpace, vec4 fragPosViewSpace, vec3 normal, DirLight light, out vec3 debugValue) {
    
                    float depthValue = abs(fragPosViewSpace.z);
    
                    int layer = cascadeCount - 1;
                    for (int i = 0; i < cascadeCount; ++i) {
                        if (depthValue < cascadePlaneDistances[i]) {
                            layer = i;
                            break;
                        }
                    }

                    vec4 fragPosLightSpace = vec4(fragPosWorldSpace, 1.0) * lightSpaceMatrices[layer];
    
                    vec3 projCoords = fragPosLightSpace.xyz / fragPosLightSpace.w;
                    projCoords = projCoords * 0.5 + 0.5;

                    debugValue = vec3(projCoords.z, 1.0, 0.0);
                    if (shadowDebugMode == 1) {
                        debugValue = layer == 0 ? vec3(1.0, 0.0, 0.0) :
                                     layer == 1 ? vec3(0.0, 1.0, 0.0) :
                                     layer == 2 ? vec3(0.0, 0.0, 1.0) : vec3(1.0, 1.0, 0.0);
                    } else if (shadowDebugMode == 2) {
                        debugValue = projCoords;
                    }

                    // Fragments outside this cascade's light-space frustum are not shadowed by it.
                    if (projCoords.x < 0.0 || projCoords.x > 1.0 ||
                        projCoords.y < 0.0 || projCoords.y > 1.0 ||
                        projCoords.z < 0.0 || projCoords.z > 1.0) {
                        return 0.0;
                    }

                    float currentDepth = projCoords.z;

                    vec3 lightDir = normalize(-light.direction);
                    float bias = max(0.0005 * (1.0 - dot(normal, lightDir)), 0.00005);

                    float shadow = 0.0;
                    float sampledDepth = 0.0;
                    vec2 texelSize = 1.0 / vec2(textureSize(shadowMap, 0));
                    for (int x = -1; x <= 1; ++x) {
                        for (int y = -1; y <= 1; ++y) {
                            float pcfDepth = texture(
                                shadowMap,
                                vec3(projCoords.xy + vec2(x, y) * texelSize, layer)
                            ).r;
                            shadow += (currentDepth - bias) > pcfDepth ? 1.0 : 0.0;
                            sampledDepth += pcfDepth;
                        }
                    }
                    shadow /= 9.0;
                    sampledDepth /= 9.0;

                    // Fade into the next cascade before the split to avoid a hard shadow discontinuity.
                    if (layer < cascadeCount - 1) {
                        float previousSplit = layer == 0 ? 0.0 : cascadePlaneDistances[layer - 1];
                        float splitDistance = cascadePlaneDistances[layer];
                        float blendStart = splitDistance - (splitDistance - previousSplit) * 0.1;
                        if (depthValue > blendStart) {
                            int nextLayer = layer + 1;
                            vec4 nextLightSpace = vec4(fragPosWorldSpace, 1.0) * lightSpaceMatrices[nextLayer];
                            vec3 nextCoords = nextLightSpace.xyz / nextLightSpace.w;
                            nextCoords = nextCoords * 0.5 + 0.5;
                            if (nextCoords.x >= 0.0 && nextCoords.x <= 1.0 &&
                                nextCoords.y >= 0.0 && nextCoords.y <= 1.0 &&
                                nextCoords.z >= 0.0 && nextCoords.z <= 1.0) {
                                float nextBias = bias;
                                float nextShadow = 0.0;
                                vec2 nextTexelSize = 1.0 / vec2(textureSize(shadowMap, 0));
                                for (int x = -1; x <= 1; ++x) {
                                    for (int y = -1; y <= 1; ++y) {
                                        float nextDepth = texture(
                                            shadowMap,
                                            vec3(nextCoords.xy + vec2(x, y) * nextTexelSize, nextLayer)
                                        ).r;
                                        nextShadow += (nextCoords.z - nextBias) > nextDepth ? 1.0 : 0.0;
                                    }
                                }
                                nextShadow /= 9.0;
                                float blendFactor = smoothstep(blendStart, splitDistance, depthValue);
                                shadow = mix(shadow, nextShadow, blendFactor);
                            }
                        }
                    }

                    if (shadowDebugMode == 3) debugValue = vec3(currentDepth, sampledDepth, shadow);

                    return shadow;
                }

                float calculatePointLightShadow(vec3 fragPos, vec3 lightPos, int shadowIndex, float farPlane, vec3 normal) {
                    
                    if (shadowIndex < 0) {
                        return 0.0;
                    }

                    const vec3 sampleOffsetDirections[20] = vec3[](
                        vec3( 1,  1,  1), vec3( 1, -1,  1),
                        vec3(-1, -1,  1), vec3(-1,  1,  1),
                        vec3( 1,  1, -1), vec3( 1, -1, -1),
                        vec3(-1, -1, -1), vec3(-1,  1, -1),
                        vec3( 1,  1,  0), vec3( 1, -1,  0),
                        vec3(-1, -1,  0), vec3(-1,  1,  0),
                        vec3( 1,  0,  1), vec3(-1,  0,  1),
                        vec3( 1,  0, -1), vec3(-1,  0, -1),
                        vec3( 0,  1,  1), vec3( 0, -1,  1),
                        vec3( 0, -1, -1), vec3( 0,  1, -1)
                    );

                    vec3 fragToLight = fragPos - lightPos;
                    float currentDepth = length(fragToLight);

                    float bias = max(
                        0.05 * (1.0 - dot(
                            normalize(normal),
                            normalize(lightPos - fragPos)
                        )),
                        0.005
                    );

                    float diskRadius = 0.005;
                    float shadow = 0.0;

                    for (int i = 0; i < 20; ++i)
                    {
                        float closestDepth = texture(
                            pointShadowMaps,
                            vec4(
                                fragToLight +
                                sampleOffsetDirections[i] * diskRadius,
                                float(shadowIndex)
                            )
                        ).r;

                        closestDepth *= farPlane;

                        shadow += currentDepth - bias > closestDepth ? 1.0 : 0.0;
                    }

                    return shadow / 20.0;
                }

                void main() {
                    vec2 localUV = fract(texCoord * material.uvScale);

                    mat3 TBN = getTBN(tangent, normal, material.flipNormal);
                    vec3 normalMap = texture(material.normalSampler, localUV).rgb;
                    normalMap = normalMap*2.0-1.0;
                    vec3 norm = normalize(TBN*normalMap);
                    vec3 viewDir = normalize(viewPos-position);
                    
                    float shadow = 0.0;
                    vec3 shadowDebug = vec3(0.0);
                    if (castsShadows == 1 || shadowDebugMode > 0) {
                        shadow = ShadowCalculation(position, fragPosViewSpace, norm, dirLight, shadowDebug);
                    }
                    if (shadowDebugMode > 0) {
                        fragColor = vec4(shadowDebug, 1.0);
                        return;
                    }
                    vec3 result = CalcDirLight(dirLight, norm, viewDir, shadow, localUV);
                    for (int i = 0; i < pointLights.length(); i++) {
                        float range = pointLights[i].position.w;
                        vec3 lightPos = pointLights[i].position.xyz;
                        
                        float distance = length(lightPos - position);
                        if (distance > range) {
                            continue;
                        }

                        int shadowIndex = int(pointLights[i].constantLinearQuadratic.w);
                        shadow = calculatePointLightShadow(position, lightPos, shadowIndex, range, norm);
                        result += CalcPointLight(pointLights[i], norm, position, viewDir, localUV, shadow);
                    } 

                    float alpha = texture(material.textureSampler, localUV).a;
                    result *= material.vertexColor.rgb;
                    alpha *= material.vertexColor.a;

                    fragColor = vec4(result, alpha);
                }
            ");
        }
    }
}
