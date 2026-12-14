using LibGFX.Graphics;
using LibGFX.Graphics.Lights;
using LibGFX.Graphics.Materials;
using LibGFX.Graphics.Shader;
using LibGFX.Math;
using OpenTK.Mathematics;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace LibGFX.Core.GameElements
{
    /// <summary>
    /// Represents a mesh instancer that can render multiple instances of a mesh with a material.
    /// </summary>
    public class MeshInstancer : GameElement, ICascadedShadowCaster, IPointLight3DShadowCaster
    {
        /// <summary>
        /// The shader used for rendering the mesh instances.
        /// </summary>
        public RenderShader Shader { get; set; }

        /// <summary>
        /// The material used for rendering the mesh instances.
        /// </summary>
        public IMaterial Material { get; set; }

        /// <summary>
        /// The mesh to be instanced.
        /// </summary>
        public Mesh Mesh { get; set; }

        /// <summary>
        /// The container that holds the instances of the mesh.
        /// </summary>
        public RenderInstanceContainer InstanceContainer { get; set; }

        /// <summary>
        /// Gets a value indicating whether the image contains any transparent pixels.
        /// </summary>
        public override bool HasTransparency => false;

        /// <summary>
        /// Creates a new instance of the MeshInstancer class.
        /// </summary>
        /// <param name="mesh"></param>
        /// <param name="material"></param>
        public MeshInstancer(Mesh mesh, IMaterial material)
        {
            this.Mesh = mesh;
            this.Material = material;
            this.InstanceContainer = new RenderInstanceContainer();
        }

        /// <summary>
        /// Creates a new instance of the MeshInstancer class with the specified name, mesh, and material.
        /// </summary>
        /// <param name="name"></param>
        /// <param name="mesh"></param>
        /// <param name="material"></param>
        public MeshInstancer(string name, Mesh mesh, IMaterial material)
        {
            this.Name = name;
            this.Mesh = mesh;
            this.Material = material;
            this.InstanceContainer = new RenderInstanceContainer();
        }

        /// <summary>
        /// Initializes the mesh instancer with the specified scene, viewport, and renderer.
        /// </summary>
        /// <param name="scene"></param>
        /// <param name="viewport"></param>
        /// <param name="renderer"></param>
        public override void Init(BaseScene scene, Viewport viewport, IRenderDevice renderer)
        {
            base.Init(scene, viewport, renderer);

            this.InstanceContainer.Init(renderer);
            renderer.BindMeshForInstance(this.InstanceContainer, this.Mesh);

            if (this.InstanceContainer.Instances.Count > 0)
            {
                renderer.LoadInstances(this.InstanceContainer);
            }

            if (this.Shader == null)
            {
                this.Shader = renderer.GetRenderShader<InstancedShader3D>();
            }
        }

        /// <summary>
        /// Adds a new instance of the mesh to the instancer.
        /// </summary>
        /// <param name="transform"></param>
        public int AddInstance(Transform transform, bool visible = true)
        {
            var instanceId = this.InstanceContainer.AddInstance(transform, visible);
            return instanceId;
        }

        /// <summary>
        /// Update the handles of the mesh instances in the instancer.
        /// </summary>
        /// <param name="scene"></param>
        public override void Update(BaseScene scene, float dt)
        {
            base.Update(scene, dt);
        }

        /// <summary>
        /// Renders the mesh instances using the specified scene, viewport, renderer, and camera.
        /// </summary>
        /// <param name="scene"></param>
        /// <param name="viewport"></param>
        /// <param name="renderer"></param>
        /// <param name="camera"></param>
        public override void Render(BaseScene scene, Viewport viewport, IRenderDevice renderer, Camera camera)
        {
            if(this.Visible)
            {
                // Call the base render method
                base.Render(scene, viewport, renderer, camera);

                using (Shader.Begin(renderer))
                {
                    using (var scope = this.Material.Begin(renderer))
                    {
                        renderer.PrepareShader("viewPos", camera.Transform.Position);
                        scene.BindLights(viewport, renderer, camera);
                        renderer.DrawInstances(InstanceContainer);
                        scene.RenderStats.IncrementDrawCalls();
                    }
                }
            }
        }

        public void RenderCascadedShadows(IRenderDevice renderer, Viewport viewport, DirectionalLight3D directionalLight)
        {
            if (this.Visible)
            {
                var shader = renderer.GetRenderShader<DepthInstancedShader3D>();
                using (shader.Begin(renderer))
                {
                    renderer.DrawInstances(InstanceContainer);
                }
            }
        }

        public void RenderPointLightShadow(IRenderDevice renderer, Viewport viewport, PointLight3D pointLight, PointLightFace face)
        {
            if (this.Visible)
            {
                var shader = renderer.GetRenderShader<InstancedPointLightShadowShader>();
                using (shader.Begin(renderer))
                {
                    renderer.PrepareShader("lightPos", pointLight.Position);
                    renderer.PrepareShader("farPlane", pointLight.FarPlane);
                    renderer.DrawInstances(InstanceContainer);
                }
            }
        }

        /// <summary>
        /// Disposes the mesh instancer and its resources.
        /// </summary>
        /// <param name="scene"></param>
        /// <param name="renderer"></param>
        public override void Dispose(BaseScene scene, IRenderDevice renderer)
        {
            base.Dispose(scene, renderer);
            this.InstanceContainer.Dispose(renderer);
        }

        /// <summary>
        /// Creates a new instance handle for the specified instance ID.
        /// </summary>
        /// <param name="instanceId"></param>
        /// <returns></returns>
        public InstanceHandle CreateInstanceHandle(int instanceId)
        {
            if(instanceId < 0 || instanceId >= this.InstanceContainer.Instances.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(instanceId), "Instance ID is out of range.");
            }

            var handle = new InstanceHandle(this.InstanceContainer, instanceId);
            return handle;
        }

        /// <summary>
        /// Bakes a specified number of instances into the instancer. 
        /// This instances are hidden untill you set them to visible.
        /// </summary>
        /// <param name="instanceCount">The amount of instances you want bake</param>
        /// <exception cref="ArgumentOutOfRangeException"></exception>
        public void BakeInstances(uint instanceCount = 10)
        {
            if (instanceCount == 0)
            {
                throw new ArgumentOutOfRangeException(nameof(instanceCount), "Instance count must be greater than zero.");
            }

            for (uint i = 0; i < instanceCount; i++)
            {
                var transform = new Transform();
                transform.Position = Vector3.Zero;
                transform.Rotation = Quaternion.Identity;
                transform.Scale = Vector3.One;
                this.AddInstance(transform, false);
            }
        }

        /// <summary>
        /// Finds hidden instances in the instancer and returns their indices.
        /// </summary>
        /// <param name="count"></param>
        /// <returns></returns>
        public IEnumerable<int> FindHiddenInstances(int count)
        {
            int found = 0;
            for (int i = 0; i < this.InstanceContainer.Instances.Count; i++)
            {
                if (!this.InstanceContainer.Instances[i].Visible)
                {
                    yield return i;
                    found++;
                    if (found >= count)
                    {
                        yield break;
                    }
                }
            }
        }

        public override void ComputeAABB()
        {
            this.AABB = AABB.Zero;
        }
    }
}
