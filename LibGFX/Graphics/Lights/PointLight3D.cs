using LibGFX.Core;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using OpenTK.Mathematics;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

namespace LibGFX.Graphics.Lights
{
    /// <summary>
    /// Represents the data structure for a point light for the shader.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct PointLight3DData
    {
        public Vector4 Position;
        public Vector4 ConstantLinearQuadratic;
        public Vector4 Ambient;
        public Vector4 Diffuse;
        public Vector4 Specular;
    }

    /// <summary>
    /// The faces of a point light for shadow mapping.
    /// </summary>
    public enum PointLightFace
    {
        PositiveX = 0,
        NegativeX = 1,
        PositiveY = 2,
        NegativeY = 3,
        PositiveZ = 4,
        NegativeZ = 5
    }

    /// <summary>
    /// The shadow mode of the point light. It can be None, Static or Dynamic.
    /// </summary>
    public enum PointLight3DShadowMode
    {
        None = 0,
        Static = 1,
        Dynamic = 2
    }

    /// <summary>
    /// The culling state of the point light. It can be Culled or NotCulled.
    /// </summary>
    public enum PointLight3DCullingState
    {
        Culled = 0,
        NotCulled = 1
    }

    /// <summary>
    /// Represents a point light in the scene.
    /// </summary>
    public class PointLight3D : Light
    {
        /// <summary>
        /// The range of the light.
        /// </summary>
        public float Range { get => _range; set => SetRange(value); }

        /// <summary>
        /// The constant of the light. It get calculated based on the range and intensity.
        /// </summary>
        public float Constant { get; internal set; }

        /// <summary>
        /// The linear attenuation of the light. It get calculated based on the range and intensity.
        /// </summary>
        public float Linear { get; internal set; }

        /// <summary>
        /// The quadratic attenuation of the light. It get calculated based on the range and intensity.
        /// </summary>
        public float Quadratic { get; internal set; }

        /// <summary>
        /// The ambient color of the light.
        /// </summary>
        public Vector4 Ambient { get; set; }

        /// <summary>
        /// The specular color of the light.
        /// </summary>
        public Vector4 Specular { get; set; }

        /// <summary>
        /// The shadow mode of the light. It can be None, Static or Dynamic.
        /// </summary>
        public PointLight3DShadowMode ShadowMode { get; set; } = PointLight3DShadowMode.Static;

        /// <summary>
        /// The culling state of the light. It can be Culled or NotCulled. This is used to determine if the light should be rendered or not.
        /// </summary>
        public PointLight3DCullingState CullingState { get; set; } = PointLight3DCullingState.NotCulled;

        /// <summary>
        /// The intensity of the light.
        /// </summary>
        public override float Intensity { get => _intensity; set => SetIntensity(value); }

        /// <summary>
        /// Gets the far plane distance for the light's shadow map. 
        /// This value is used to determine the maximum distance at which shadows are rendered for this light.
        /// </summary>
        public float FarPlane { get => Range; }

        /// <summary>
        /// Index of the shadow map layer
        /// </summary>
        public int ShadowMapIndex { get; set; } = -1;

        // light intensity
        private float _intensity;

        // light range
        private float _range;

        /// <summary>
        /// Initializes a new instance of the PointLight3D class with default property values.
        /// </summary>
        public PointLight3D()
        {
            
        }

        /// <summary>
        /// Creates a new instance of the <see cref="PointLight3D"/> class.
        /// </summary>
        /// <param name="postion"></param>
        /// <param name="color"></param>
        public PointLight3D(Vector3 position, Vector4 color, float range = 10f, float intesity = 1.0f)
        {
            Position = position;
            Color = color;
            Ambient = new Vector4(0.05f);
            Specular = new Vector4(1.0f);
            this.SetRange(range);
            this.SetIntensity(intesity);
        }

        /// <summary>
        /// Sets the intensity of the light and calculates the attenuation coefficients.
        /// </summary>
        /// <param name="intensity"></param>
        private void SetIntensity(float intensity)
        {
            _intensity = intensity;
            CalculateLightIntensitiy();
        }

        /// <summary>
        /// Sets the range of the light and calculates the attenuation coefficients.
        /// </summary>
        /// <param name="range"></param>
        private void SetRange(float range)
        {
            _range = range;
            CalculateLightIntensitiy();
        }

        /// <summary>
        /// Sets the attenuation coefficients for the light based on a given range.
        /// </summary>
        /// <param name="range"></param>
        public void CalculateLightIntensitiy()
        {
            Constant = 1.0f;
            Linear = 4.5f / Intensity;
            Quadratic = 75.0f / (Range * Range);
        }

        /// <summary>
        /// Converts the light data to a structure for use in the shader.
        /// </summary>
        /// <returns></returns>
        public PointLight3DData ToStruct()
        {
            return new PointLight3DData()
            {
                Position = new Vector4(Position, Range),
                ConstantLinearQuadratic = new Vector4(Constant, Linear, Quadratic, ShadowMapIndex),
                Ambient = Ambient,
                Diffuse = Color * Intensity,
                Specular = Specular
            };
        }

        /// <summary>
        /// Calculates the axis-aligned bounding box (AABB) of the light based on its range.
        /// </summary>
        /// <param name="minThreshold"></param>
        /// <returns></returns>
        public (Vector3 min, Vector3 max) GetAABB(float minThreshold = 0.01f)
        {
            float range = this.Range;
            Vector3 center = Position;

            Vector3 min = center - new Vector3(range);
            Vector3 max = center + new Vector3(range);

            return (min, max);
        }

        /// <summary>
        /// Initializes the object using the specified render device.
        /// </summary>
        /// <param name="renderer">The render device to use for initialization. Cannot be null.</param>
        public override void Init(IRenderDevice renderer)
        {

        }

        /// <summary>
        /// Releases all resources used by the object and performs any necessary cleanup using the specified render
        /// device.
        /// </summary>
        /// <param name="renderer">The render device to use for releasing graphics resources associated with this object. Cannot be null.</param>
        public override void Dispose(IRenderDevice renderer)
        {

        }

        public void ComputeLightView(PointLightFace face, out Matrix4 viewMatrix)
        {
            Vector3 lightPos = this.Position;
            Vector3 target = Vector3.Zero;
            Vector3 up = Vector3.UnitY;
            switch (face)
            {
                case PointLightFace.PositiveX:
                    target = lightPos + Vector3.UnitX;
                    up = -Vector3.UnitY;
                    break;

                case PointLightFace.NegativeX:
                    target = lightPos - Vector3.UnitX;
                    up = -Vector3.UnitY;
                    break;

                case PointLightFace.PositiveY:
                    target = lightPos + Vector3.UnitY;
                    up = Vector3.UnitZ;
                    break;

                case PointLightFace.NegativeY:
                    target = lightPos - Vector3.UnitY;
                    up = -Vector3.UnitZ;
                    break;

                case PointLightFace.PositiveZ:
                    target = lightPos + Vector3.UnitZ;
                    up = -Vector3.UnitY;
                    break;

                case PointLightFace.NegativeZ:
                    target = lightPos - Vector3.UnitZ;
                    up = -Vector3.UnitY;
                    break;
            }
            viewMatrix = Matrix4.LookAt(lightPos, target, up);
        }

        public void ComputeLightProjection(float nearPlane, out Matrix4 projectionMatrix)
        {
            float aspectRatio = 1.0f; // For cube maps, the aspect ratio is 1:1
            float fov = MathHelper.DegreesToRadians(90.0f); // 90 degrees for cube maps
            projectionMatrix = Matrix4.CreatePerspectiveFieldOfView(fov, aspectRatio, nearPlane, FarPlane);
        }

        /// <summary>
        /// Serializes the current light object to a JSON representation suitable for storage or transmission.
        /// </summary>
        /// <remarks>The returned JSON object includes all relevant properties needed to reconstruct the
        /// light's state. The format is intended for interoperability with systems that consume or persist light
        /// definitions in JSON.</remarks>
        /// <param name="serializationContext">The context that provides information and services required for the serialization process.</param>
        /// <returns>A <see cref="JObject"/> containing the serialized properties of the light, including type, color, position,
        /// intensity, shadow map size, range, attenuation factors, ambient, and specular values.</returns>
        public override void Serialize(JsonWriter writer, SerializationContext serializationContext, Action<JsonWriter> callback = null)
        {
            base.Serialize(writer,serializationContext, (w) =>
            {
                w.WritePropertyName("Range");
                w.WriteValue(this.Range);
                w.WritePropertyName("Constant");
                w.WriteValue(this.Constant);
                w.WritePropertyName("Linear");
                w.WriteValue(this.Linear);
                w.WritePropertyName("Quadratic");
                w.WriteValue(this.Quadratic);
                w.WritePropertyName("Ambient");
                Utils.SerializeVec4(this.Ambient, w);
                w.WritePropertyName("Specular");
                Utils.SerializeVec4(this.Specular, w);
                callback?.Invoke(w);
            });
        }

        /// <summary>
        /// Populates the object's properties from the specified JSON object using the provided serialization context.
        /// </summary>
        /// <param name="jObject">A JSON object containing the serialized data to deserialize into the object's properties. Must not be null
        /// and must contain the expected fields.</param>
        /// <param name="serializationContext">The context to use during deserialization, providing additional information or services required for the
        /// process.</param>
        public override void Deserialize(JObject obj, SerializationContext serializationContext, Func<JObject, bool> callback = null)
        {
            base.Deserialize(obj, serializationContext, (refObj) =>
            {
                this.Range = obj.Value<float>("Range");
                this.Constant = obj.Value<float>("Constant");
                this.Linear = obj.Value<float>("Linear");
                this.Quadratic = obj.Value<float>("Quadratic");
                this.Ambient = Utils.DeserializeVec4(obj.Value<JObject>("Ambient"));
                this.Specular = Utils.DeserializeVec4(obj.Value<JObject>("Specular"));

                if(callback != null)
                {
                    return callback(refObj);
                }
                return true;
            });
        }
    }
}

