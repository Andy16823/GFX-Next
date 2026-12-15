using LibGFX.Core.GameElements;
using LibGFX.Graphics;
using LibGFX.Graphics.Enviroment;
using LibGFX.Graphics.Lights;
using LibGFX.Graphics.PostProcessing;
using LibGFX.Graphics.Renderer.OpenGL;
using LibGFX.Graphics.RenderTarget;
using LibGFX.Graphics.Shader;
using LibGFX.Math;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

namespace LibGFX.Core
{
    /// <summary>
    /// Represents a 3D scene for rendering 3D objects and lights.
    /// </summary>
    public class Scene3D : BaseScene
    {
        #region Properties
        public override IRenderTarget RenderTarget { get => _renderTarget; }
        public List<GameElement> Elements { get; set; } = new List<GameElement>();
        public bool RenderEnviromentTexture { get; set; } = true;
        public IEnviroment Enviroment { get; set; }
        public DirectionalLight3D DirectionalLight { get; set; }
        public List<PointLight3D> PointLights { get; set; } = new List<PointLight3D>();
        public uint Samples { get; set; } = 4;
        public bool PerformShadowPass { get; set; } = true;
        #endregion

        #region Actions
        public override event Action<BaseScene, Viewport, IRenderDevice> OnInitStart;
        public override event Action<BaseScene, Viewport, IRenderDevice> AfterRenderTargetCreation;
        public override event Action<BaseScene, Viewport, IRenderDevice> OnInitEnd;
        public override event Action<BaseScene, Viewport, IRenderDevice, Camera> OnRenderStart;
        public override event Action<BaseScene, Viewport, IRenderDevice, Camera> AfterLightCulling;
        public override event Action<BaseScene, Viewport, IRenderDevice, Camera> OnRenderPassBegin;
        public override event Action<BaseScene, Viewport, IRenderDevice, Camera> OnRenderPassEnd;
        public override event Action<BaseScene, Viewport, IRenderDevice, Camera> OnRenderEnd;
        public override event Action<BaseScene, Viewport, IRenderDevice, Camera> OnShadowPassStart;
        public override event Action<BaseScene, Viewport, IRenderDevice, Camera> OnShadowPassEnd;
        public override event Action<BaseScene, float> OnUpdateStart;
        public override event Action<BaseScene, float> OnUpdateEnd;
        public override event Action<BaseScene, float> OnPhysicsUpdateStart;
        public override event Action<BaseScene, float> OnPhysicsUpdateEnd;
        public override event Action<BaseScene, IRenderDevice> OnDisposeStart;
        public override event Action<BaseScene, IRenderDevice> OnDispose;
        public override event Action<BaseScene, IRenderDevice> OnDisposeEnd;
        #endregion

        #region Private Fields
        private MSAARenderTarget2D _renderTarget;
        private PointLight3DShadowMap _pointLightShadows;
        private float _physicsAccumulator = 0.0f;
        private int _pointLightBuffer = -1;
        #endregion

        public Scene3D(uint samples = 4) : base()
        {
            this.Samples = samples;
        }

        public override void Init(Viewport viewport, IRenderDevice renderer)
        {
            OnInitStart?.Invoke(this, viewport, renderer);

            // Create the main render target with MSAA support
            _renderTarget = new MSAARenderTarget2D(viewport.Width, viewport.Height, (int)this.Samples);
            renderer.CreateRenderTarget(_renderTarget);
            AfterRenderTargetCreation?.Invoke(this, viewport, renderer);

            // Initialize the environment, elements, and lights
            this.Enviroment?.Init(renderer);
            this.Elements.ForEach(e => e.Init(this, viewport, renderer));
            this.InitialLights(renderer);

            // Create the point light shadow map and bake shadows for point lights that cast shadows
            _pointLightShadows = new PointLight3DShadowMap(this.PointLights.Count(pl => pl.ShadowCastType != ShadowCastType.None));
            renderer.CreateRenderTarget(_pointLightShadows);
            BakePointLightShadows(renderer);

            OnInitEnd?.Invoke(this, viewport, renderer);
            this.RenderStats.Start();
        }

        public override void DisposeScene(IRenderDevice renderer)
        {
            OnDisposeStart?.Invoke(this, renderer);

            this.Enviroment?.Dispose(renderer);
            this.Elements.ForEach(e => e.Dispose(this, renderer));

            OnDispose?.Invoke(this, renderer);

            renderer.DisposeRenderTarget(_renderTarget);
            this.DisposeLights(renderer);

            OnDisposeEnd?.Invoke(this, renderer);
        }

        public void InitialLights(IRenderDevice renderer)
        {
            this.DirectionalLight?.Init(renderer);

            if (_pointLightBuffer != -1)
            {
                renderer.DisposeBuffer(_pointLightBuffer);
            }
            _pointLightBuffer = renderer.CreateBuffer();

            var lightData = new List<PointLight3DData>();
            foreach (var pointLight in this.PointLights)
            {
                pointLight.Init(renderer);
                lightData.Add(pointLight.ToStruct());
            }
            renderer.SetVertexBufferData<PointLight3DData>(_pointLightBuffer, lightData.ToArray(), true);
        }

        private void BakePointLightShadows(IRenderDevice renderer)
        {
            if (this.PointLights.Count == 0)
            {
                Debug.WriteLine($"[Scene3D] No point lights found in the scene. Skipping shadow baking.");
                return;
            }

            using (_pointLightShadows.Begin(renderer))
            {
                var viewport = new Viewport(_pointLightShadows.Size.X, _pointLightShadows.Size.Y);
                var oldvp = renderer.GetViewport();

                renderer.SetViewport(viewport);
                renderer.Clear(GFXClearFlags.Depth);
                renderer.EnableDepthTest();
                renderer.SetCullMode(GFXCullMode.Front);
                int index = 0;

                foreach (var pointLight in this.PointLights)
                {
                    if (pointLight.ShadowCastType == ShadowCastType.None) continue;
                    pointLight.ShadowMapIndex = index;
                    index++;

                    Matrix4 lightProjection;
                    pointLight.ComputeLightProjection(0.1f, out lightProjection);

                    for (int j = 0; j < 6; j++)
                    {
                        Matrix4 lightViewMatrix;
                        pointLight.ComputeLightView((PointLightFace)j, out lightViewMatrix);

                        renderer.SetRenderTargetDepthLayer(_pointLightShadows, _pointLightShadows.TextureId, pointLight.ShadowMapIndex * 6 + j);

                        renderer.SetProjectionMatrix(lightProjection);
                        renderer.SetViewMatrix(lightViewMatrix);

                        this.ForEachElement(e =>
                        {
                            if (e.Visible && e is IPointLight3DShadowCaster shadowCaster)
                            {
                                shadowCaster.RenderPointLightShadow(renderer, viewport, pointLight, (PointLightFace)j);
                            }
                        });
                    }
                }
                renderer.SetCullMode(GFXCullMode.Back);
                renderer.DisableDepthTest();
                renderer.SetViewport(oldvp);
            }
        }

        private void UpdatePointLightShadowmaps(IRenderDevice renderer)
        {
            // Define the viewport for rendering point light shadows
            var viewport = new Viewport(_pointLightShadows.Size.X, _pointLightShadows.Size.Y);
            var oldvp = renderer.GetViewport();
            var oldCullMode = renderer.GetCullMode();
            var depthTestEnabled = renderer.IsDepthTestEnabled();

            // Set the render state for shadow map rendering
            renderer.SetViewport(viewport);
            renderer.EnableDepthTest();
            renderer.SetCullMode(GFXCullMode.Front);

            using(_pointLightShadows.Begin(renderer))
            {
                // Iterate through each point light and render its shadow map if it is dynamic and not culled
                foreach (var pointLight in this.PointLights)
                {
                    if (pointLight.ShadowMapIndex != -1 &&
                        pointLight.ShadowCastType == ShadowCastType.Dynamic &&
                        pointLight.CullState == PointLight3DCullState.NotCulled)
                    {
                        Matrix4 lightProjection;
                        pointLight.ComputeLightProjection(0.1f, out lightProjection);

                        for (int j = 0; j < 6; j++)
                        {
                            Matrix4 lightViewMatrix;
                            pointLight.ComputeLightView((PointLightFace)j, out lightViewMatrix);

                            // Set the render target to the appropriate layer of the point light shadow map in order to clear
                            // only the depth buffer for that layer and avoid clearing the entire shadow map
                            renderer.SetRenderTargetDepthLayer(_pointLightShadows, _pointLightShadows.TextureId, pointLight.ShadowMapIndex * 6 + j);
                            renderer.Clear(GFXClearFlags.Depth);

                            renderer.SetProjectionMatrix(lightProjection);
                            renderer.SetViewMatrix(lightViewMatrix);

                            // Render the shadow caster for the current point light face
                            this.ForEachElement(e =>
                            {
                                if (e.Visible && e is IPointLight3DShadowCaster shadowCaster)
                                {
                                    shadowCaster.RenderPointLightShadow(renderer, viewport, pointLight, (PointLightFace)j);
                                }
                            });
                        }
                    }
                }
            }

            renderer.SetCullMode(oldCullMode);
            if (depthTestEnabled)
            {
                renderer.EnableDepthTest();
            }
            else
            {
                renderer.DisableDepthTest();
            }
            renderer.SetViewport(oldvp);
        }

        private void DisposeLights(IRenderDevice renderer)
        {
            renderer.DisposeRenderTarget(_pointLightShadows);
            this.DirectionalLight?.Dispose(renderer);
            this.PointLights.ForEach(pl => pl.Dispose(renderer));
            renderer.DisposeBuffer(_pointLightBuffer);
            _pointLightBuffer = -1;
        }

        public override void CullLights(Viewport viewport, IRenderDevice renderer, Camera camera)
        {
            var frustum = camera.GetFrustum(viewport);
            List<PointLight3DData> lightData = new List<PointLight3DData>();
            this.PointLights.ForEach(pointLight =>
            {
                var lightAABB = pointLight.GetAABB();
                if (Frustum.ContainsAABB(frustum, lightAABB.min, lightAABB.max))
                {
                    pointLight.CullState = PointLight3DCullState.NotCulled;
                    lightData.Add(pointLight.ToStruct());
                }
                else
                {
                    pointLight.CullState = PointLight3DCullState.Culled;
                }
            });
            renderer.SetVertexBufferData<PointLight3DData>(_pointLightBuffer, lightData.ToArray(), true);
        }

        public override void BindLights(Viewport viewport, IRenderDevice renderer, Camera camera)
        {
            this.DirectionalLight?.Bind(renderer, viewport, camera);
            renderer.PrepareShaderCubemapArrayTexture("pointShadowMaps", 7, _pointLightShadows.TextureId);
            renderer.BindBufferBase(GFXBufferTarget.ShaderStorageBuffer, 4, _pointLightBuffer);
        }

        public override void Render(Viewport viewport, IRenderDevice renderer, Camera camera)
        {
            this.RenderStats.NewFrame();

            OnRenderStart?.Invoke(this, viewport, renderer, camera);

            this.CullLights(viewport, renderer, camera);
            AfterLightCulling?.Invoke(this, viewport, renderer, camera);

            // Update dynamic point light shadow maps if necessary
            UpdatePointLightShadowmaps(renderer);

            var dephTest = renderer.IsDepthTestEnabled();

            renderer.EnableDepthTest();
            renderer.SetViewport(viewport);
            renderer.SetProjectionMatrix(camera.GetProjectionMatrix(viewport));
            renderer.SetViewMatrix(camera.GetViewMatrix());

            renderer.ResizeRenderTarget(_renderTarget, viewport.Width, viewport.Height);

            using(_renderTarget.Begin(renderer))
            {
                renderer.ClearColor(0.0f, 0.0f, 0.0f, 0.0f);
                renderer.Clear(GFXClearFlags.Color | GFXClearFlags.Depth);

                OnRenderPassBegin?.Invoke(this, viewport, renderer, camera);

                if (this.Enviroment != null && this.RenderEnviromentTexture)
                {
                    this.Enviroment.Render(renderer, camera, viewport);
                }

                OrderScene(camera);

                this.Elements.ForEach(e =>
                {
                    e.Render(this, viewport, renderer, camera);
                });

                if (this.PhysicsHandler != null && this.PhysicsHandler.DebugPhysics)
                {
                    if (this.PhysicsHandler.HasDebugDrawer())
                    {
                        renderer.DisableDepthTest();
                        this.PhysicsHandler.DebugDraw(renderer);
                        renderer.EnableDepthTest();
                    }
                    else
                    {
                        Debug.Assert(this.PhysicsHandler.DebugPhysics, "DebugPhysics is enabled but no debug drawer is set");
                    }
                }

                OnRenderPassEnd?.Invoke(this, viewport, renderer, camera);
            }
            renderer.BlitRenderTarget(_renderTarget);
            renderer.SetDepthTest(dephTest);

            OnRenderEnd?.Invoke(this, viewport, renderer, camera);
        }

        public override void BuildShadowMaps(Viewport viewport, IRenderDevice renderer, Camera camera)
        {
            var light = this.DirectionalLight as DirectionalLight3D;
            if(light == null || light.ShadowMap == null || !light.CastsShadows || !this.PerformShadowPass)
            {
                return;
            }

            var csm = light.ShadowMap as CascadedShadowMap;
            if(csm == null)
            {
                return;
            }

            OnShadowPassStart?.Invoke(this, viewport, renderer, camera);

            light.ComputeLightSpaceMatrix(camera, viewport);

            var shader = renderer.GetRenderShader<DepthMeshShader>();
            using(shader.Begin(renderer))
            {
                light.BindLightSpaceMatrix(renderer, 3);

                using (light.ShadowMap.Begin(renderer))
                {
                    renderer.SetViewport(new Viewport(csm.Width, csm.Height));
                    renderer.Clear(GFXClearFlags.Depth);
                    renderer.EnableDepthTest();
                    renderer.SetCullMode(GFXCullMode.Front);
                    this.Elements.ForEach(e =>
                    {
                        if (e.Visible && e is ICascadedShadowCaster shadowCaster)
                        {
                            shadowCaster.RenderCascadedShadows(renderer, viewport, light);
                        }
                    });
                    renderer.SetCullMode(GFXCullMode.Back);
                    renderer.DisableDepthTest();
                }

                OnShadowPassEnd?.Invoke(this, viewport, renderer, camera);
            }
        }

        public override void Update(float dt)
        {
            OnUpdateStart?.Invoke(this, dt);

            this.Elements.ForEach(e =>
            {
                e.Update(this, dt);
            });

            OnUpdateEnd?.Invoke(this, dt);
        }

        public override void UpdatePhysics(float dt)
        {
            if(this.PhysicsHandler == null) return;
            _physicsAccumulator += dt;

            while (_physicsAccumulator >= this.PhysicsHandler.FixedTimeStep)
            {
                // Before physics update behaviors
                OnPhysicsUpdateStart?.Invoke(this, dt);

                // Process the physics handler
                this.PhysicsHandler.Process(this);
                _physicsAccumulator -= this.PhysicsHandler.FixedTimeStep;

                // After physics update behaviors
                OnPhysicsUpdateEnd?.Invoke(this, dt);
            }
        }

        public override void AddLight<T>(T light)
        {
            if (light is PointLight3D pointLight)
            {
                // Only add the point light if it is not already present in the scene
                if (this.PointLights.Find(l => l.ID == pointLight.ID) == null)
                {
                    this.PointLights.Add(pointLight);
                }
            }
            else if (light is DirectionalLight3D directionalLight)
            {
                this.DirectionalLight = directionalLight;
            }
            else
            {
                throw new NotSupportedException($"Light type {typeof(T).Name} is not supported in Scene3D.");
            }
        }

        public override T GetLight<T>()
        {
            if(typeof(T) == typeof(DirectionalLight3D))
            {
                return (T)(object)this.DirectionalLight;
            }
            else
            {
                throw new NotSupportedException($"Light type {typeof(T).Name} is not supported in Scene3D.");
            }
        }

        public override void RemoveLight<T>(T light)
        {
            if (light is PointLight3D pointLight)
            {
                this.PointLights.Remove(pointLight);
            }
            else
            {
                throw new NotSupportedException($"Light type {typeof(T).Name} is not supported in Scene3D.");
            }
        }

        public override void AddGameElement(GameElement element)
        {
            if (element == null)
                throw new ArgumentNullException(nameof(element));

            this.Elements.Add(element);
        }

        public override IEnumerable<GameElement> GetAllElements()
        {
            return this.Elements;
        }

        public override void ForEachElement(Action<GameElement> action)
        {
            this.Elements.ForEach(action);
        }

        public override GameElement? GetElementByID(string uuid)
        {
            return this.Elements.FirstOrDefault(e => e.ID.ToString() == uuid);
        }

        public override T? FindElement<T>(string name) where T : class
        {
            return this.Elements.OfType<T>().FirstOrDefault(e => e.Name == name);
        }

        public override ICollection<GameElement> GetElements<T>()
        {
            return this.Elements.OfType<T>().Cast<GameElement>().ToList();
        }

        public override ICollection<GameElement> GetElementsWithBehavior<T>()
        {
            return this.Elements.Where(e => e.GetBehavior<T>() != null).ToList();
        }

        public override ICollection<GameElement> GetElementsWithProperty(string key)
        {
            return this.Elements.Where(e => e.HasProperty(key)).ToList();
        }

        public override void RemoveElement(GameElement element)
        {
            if (element == null)
                throw new ArgumentNullException(nameof(element));

            this.Elements.Remove(element);
        }

        public override void ClearElements()
        {
            this.Elements.Clear();
        }

        public override void EnqueElements()
        {
            foreach (EnqueScene3DEntry entry in EnqueEntries)
            {
                // Skip null elements
                if (entry.Element == null)
                {
                    continue;
                }

                // Trigger the event before adding the element to the scene
                entry.EnqueAction?.Invoke(this, entry.Element, entry.ExtraData ?? new Dictionary<string, object>());

                // Add the element to the scene
                if (entry.Element != null)
                {
                    AddGameElement(entry.Element);
                }
                else
                {
                    throw new InvalidOperationException("EnqueScene3DEntry contains a null Element after EnqueAction execution.");
                }
            }
            EnqueEntries.Clear();
        }

        public override void AddEnqueEntry(IEnqueEntry entry)
        {
            if (entry is EnqueScene3DEntry sceneEntry)
            {
                EnqueEntries.Add(sceneEntry);
            }
            else
            {
                throw new ArgumentException("Entry must be of type EnqueScene3DEntry", nameof(entry));
            }
        }

        public override void FreeScene(IRenderDevice renderer)
        {
            // Dispose the game elements and clear the list
            this.Elements.ForEach(e =>
            {
                e.Dispose(this, renderer);
            });
            this.Elements.Clear();

            // Dispose the lights and clear the point lights list
            this.DisposeLights(renderer);
        }

        public override void InitializeElements(Viewport viewport, IRenderDevice renderer)
        {
            this.Elements.ForEach(e =>
            {
                e.Init(this, viewport, renderer);
            });
        }

        private void OrderScene(Camera camera)
        {
            this.Elements.Sort((a, b) =>
            {
                bool aTransparent = a.HasTransparency;
                bool bTransparent = b.HasTransparency;

                // Opaque first
                if (aTransparent != bTransparent)
                    return aTransparent ? 1 : -1;

                // Both transparent → back-to-front
                if (aTransparent)
                {
                    float da = (camera.Transform.Position - a.Transform.Position).LengthSquared;
                    float db = (camera.Transform.Position - b.Transform.Position).LengthSquared;

                    return db.CompareTo(da);
                }

                // Both opaque → order doesn't matter
                return 0;
            });
        }

        /// <summary>
        /// Serializes the scene to JSON
        /// </summary>
        /// <param name="writer"></param>
        /// <param name="serializationContext"></param>
        /// <param name="callback"></param>
        public override void Serialize(JsonWriter writer, SerializationContext serializationContext, Action<JsonWriter> callback = null)
        {
            base.Serialize(writer, serializationContext, (w) =>
            {
                if(this.DirectionalLight != null)
                {
                    w.WritePropertyName("DirectionalLight");
                    this.DirectionalLight.Serialize(w, serializationContext);
                }
                if(this.PointLights.Count > 0)
                {
                    w.WritePropertyName("PointLights");
                    w.WriteStartArray();
                    this.PointLights.ForEach(l =>
                    {
                        l.Serialize(w, serializationContext);
                    });
                    w.WriteEndArray();
                }
                w.WritePropertyName("Elements");
                w.WriteStartArray();
                this.Elements.ForEach(e =>
                {
                    e.Serialize(w, serializationContext);
                });
                w.WriteEndArray();
                callback?.Invoke(w);
            });
        }

        /// <summary>
        /// Deserializes the scene from JSON
        /// </summary>
        /// <param name="obj"></param>
        /// <param name="serializationContext"></param>
        /// <param name="callback"></param>
        /// <exception cref="Exception"></exception>
        public override void Deserialize(JObject obj, SerializationContext serializationContext, Func<JObject, bool> callback = null)
        {
            base.Deserialize(obj, serializationContext, (refObj) =>
            {
                // Deserialize the directional light
                if (refObj.TryGetValue("DirectionalLight", out JToken directionalLightToken) && directionalLightToken is JObject directionalLightObj)
                {
                    this.DirectionalLight = new DirectionalLight3D();
                    this.DirectionalLight.Deserialize(directionalLightObj, serializationContext);
                }

                // Deserialize the point lights
                if (refObj.TryGetValue("PointLights", out JToken pointLightsToken) && pointLightsToken is JArray pointLightsArray)
                {
                    this.PointLights.Clear();
                    foreach (var pointLightToken in pointLightsArray)
                    {
                        if (pointLightToken is JObject pointLightObj)
                        {
                            var pointLight = new PointLight3D();
                            pointLight.Deserialize(pointLightObj, serializationContext);
                            this.PointLights.Add(pointLight);
                        }
                    }
                }

                // Deserialize the scene elements
                var elementsToken = refObj.Value<JArray>("Elements");
                if (elementsToken != null)
                {
                    this.Elements.Clear();
                    foreach (var elementToken in elementsToken)
                    {
                        if (elementToken is JObject elementObj)
                        {
                            var element = Utils.DeserializeGameElement(elementObj, serializationContext);
                            if (element == null)
                            {
                                throw new Exception("Failed to deserialize child GameElement.");
                            }
                            this.Elements.Add(element);
                        }
                    }
                }

                // Invoke the callback if provided
                if (callback != null)
                {
                    return callback(refObj);
                }

                return true;
            });
        }
    }
}
