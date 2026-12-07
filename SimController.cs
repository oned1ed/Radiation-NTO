using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Unity.Profiling;

namespace RadSandbox
{
    public static class Bootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
            var go = new GameObject("RadiationSandbox");
            go.AddComponent<SimUI>();
            go.AddComponent<SimController>();
        }
    }

    public class SimController : MonoBehaviour
    {
        SimConfig config;
        Light sunLight;

        ProfilerRecorder cpuRecorder;
        ProfilerRecorder gpuRecorder;

        class Item
        {
            public IEditable Data;
            public GameObject Go;
            public Transform Model;
            public float BaseY;
            public Material[] DoseMaterials;
            public LineRenderer[] Lines;
        }

        [Serializable]
        class SavedObject
        {
            public string Kind;
            public Vector3 Pos;
            public bool BoolVal;
            public int IntVal;
            public float F1, F2, F3, F4, F5;
        }

        [Serializable]
        class SavedScene
        {
            public string Name;
            public float TimeScale = 1f;
            public float VectorSpeed = 1f;
            public List<SavedObject> Items = new List<SavedObject>();
        }

        readonly RadiationSim sim = new RadiationSim();
        readonly List<Item> items = new List<Item>();
        Item held, sel;
        Camera cam;
        LineRenderer hl;
        Material pMat;
        bool playing, draggingSelected;
        Vector3 dragOffset;
        float camZoom = 0f;
        float camYaw = 0f;
        const float camYawSpeed = 90f;

        Mesh particleMesh;
        List<Vector3> particleVerts = new List<Vector3>();
        List<int> particleTris = new List<int>();

        static readonly Vector3 BaseCamPos = new Vector3(0f, 8.5f, 4.5f);
        static readonly Vector3 BaseCamTarget = new Vector3(0f, 0.5f, -3.5f);

        static readonly Dictionary<string, Vector3> ModelRotationFix = new Dictionary<string, Vector3>
        {
            { "Barrier",        new Vector3(-90f, 0f, 0f)   },
            { "Wall",           new Vector3(-90f, 0f, 0f)   },
            { "CriticalSource", new Vector3(-90f, 0f, 0f)   },
            { "Emitter",        new Vector3(-90f, 0f, 0f)   },
            { "Magnet",         new Vector3(-90f, 0f, 0f)   },
            { "Mirror",         new Vector3(-90f, 0f, 0f)   },
        };

        public IEditable SelectedItem => sel != null ? sel.Data : null;
        string SaveDir => Path.Combine(Application.persistentDataPath, "RadSandboxScenes");

        static GameObject AttachModel(GameObject parent, string modelName, float fixedScale = 1f)
        {
            var prefab = Resources.Load<GameObject>("Models/" + modelName);
            if (prefab == null)
            {
                Debug.LogError("[RadSandbox] Модель не найдена: Resources/Models/" + modelName);
                return null;
            }
            var inst = Instantiate(prefab);
            inst.transform.SetParent(parent.transform, false);
            inst.transform.localPosition = Vector3.zero;
            Vector3 rotFix;
            if (!ModelRotationFix.TryGetValue(modelName, out rotFix)) rotFix = Vector3.zero;
            inst.transform.localRotation = Quaternion.Euler(rotFix);
            inst.transform.localScale = Vector3.one * fixedScale;
            inst.name = modelName + "_Model";
            EnsurePickColliders(inst);
            return inst;
        }

        static void EnsurePickColliders(GameObject model)
        {
            if (model == null) return;
            foreach (var mf in model.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.sharedMesh == null) continue;
                if (mf.GetComponent<Collider>() != null) continue;
                var mc = mf.gameObject.AddComponent<MeshCollider>();
                mc.sharedMesh = mf.sharedMesh;
            }
        }

        static Bounds GetModelBounds(GameObject model, Transform parent)
        {
            if (model == null) return new Bounds(Vector3.zero, Vector3.zero);
            Bounds b = new Bounds();
            bool init = false;
            foreach (var r in model.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled) continue;
                if (!init) { b = r.bounds; init = true; }
                else b.Encapsulate(r.bounds);
            }
            if (!init) return new Bounds(Vector3.zero, Vector3.zero);
            Vector3 c = parent.InverseTransformPoint(b.center);
            Vector3 s = parent.InverseTransformVector(b.size);
            return new Bounds(c, new Vector3(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z)));
        }

        static Material[] FindDoseMaterials(GameObject model, Material targetMat)
        {
            var list = new List<Material>();
            if (model == null || targetMat == null) return list.ToArray();

            foreach (var r in model.GetComponentsInChildren<Renderer>())
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == targetMat || mats[i].name == targetMat.name || mats[i].name.StartsWith(targetMat.name + " "))
                    {
                        var instMats = r.materials;
                        if (!list.Contains(instMats[i])) list.Add(instMats[i]);
                    }
                }
            }
            return list.ToArray();
        }

        static void SetMaterialColor(Material m, Color c)
        {
            if (m == null || m.shader == null) return;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_TintColor")) m.SetColor("_TintColor", c);
            if (m.HasProperty("_Tint")) m.SetColor("_Tint", c);

            int count = m.shader.GetPropertyCount();
            for (int i = 0; i < count; i++)
            {
                if (m.shader.GetPropertyType(i) == UnityEngine.Rendering.ShaderPropertyType.Color)
                {
                    string propName = m.shader.GetPropertyName(i);
                    if (propName != "_EmissionColor" && propName != "_EmissiveColor")
                        m.SetColor(propName, c);
                }
            }
            m.color = c;
        }

        void Awake()
        {
            config = Resources.Load<SimConfig>("SimConfig");
            if (config == null) config = ScriptableObject.CreateInstance<SimConfig>();

            cpuRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "CPU Main Thread Frame Time");
            gpuRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "GPU Frame Time");

            Directory.CreateDirectory(SaveDir);
            SetupWorld();

            SimBus.OnStart += StartGame;
            SimBus.OnRestart += StartGame;
            SimBus.OnMenu += GoMenu;
            SimBus.OnExit += ExitApp;
            SimBus.OnSpawn += SpawnItem;
            SimBus.OnDelete += DeleteSel;
            SimBus.OnResetDoses += ResetDoses;
            SimBus.OnPause += SetPause;
            SimBus.OnSpeed += SetSpeed;
        }

        void Start() { if (GetComponent<SimUI>() == null) StartGame(); }

        void OnDestroy()
        {
            if (cpuRecorder.Valid) cpuRecorder.Dispose();
            if (gpuRecorder.Valid) gpuRecorder.Dispose();

            SimBus.OnStart -= StartGame;
            SimBus.OnRestart -= StartGame;
            SimBus.OnMenu -= GoMenu;
            SimBus.OnExit -= ExitApp;
            SimBus.OnSpawn -= SpawnItem;
            SimBus.OnDelete -= DeleteSel;
            SimBus.OnResetDoses -= ResetDoses;
            SimBus.OnPause -= SetPause;
            SimBus.OnSpeed -= SetSpeed;
        }

        static Shader FindShader(params string[] names)
        {
            foreach (var n in names) { var s = Shader.Find(n); if (s != null) return s; }
            return Shader.Find("Sprites/Default");
        }

        static Material Mat(Color c)
        {
            return new Material(FindShader("Universal Render Pipeline/Lit", "Standard")) { color = c };
        }

        void ApplyLighting()
        {
            if (cam != null) cam.backgroundColor = config.backgroundColor;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = config.ambientColor;

            if (sunLight != null)
            {
                sunLight.intensity = config.sunIntensity;
                sunLight.color = config.sunColor;
            }
        }

        void ApplyStaticCamera()
        {
            if (cam == null) return;
            Vector3 offset = BaseCamPos - BaseCamTarget;
            offset = Quaternion.Euler(0f, camYaw, 0f) * offset;
            float zoomOffset = Mathf.Clamp(camZoom, -6.5f, 5.5f);
            Vector3 toTarget = -offset.normalized;
            cam.transform.position = BaseCamTarget + offset + toTarget * zoomOffset;
            cam.transform.LookAt(BaseCamTarget);
        }

        void UpdateCameraZoom()
        {
            float scroll = Input.mouseScrollDelta.y;
            if (Mathf.Abs(scroll) > 0.001f)
            {
                camZoom = Mathf.Clamp(camZoom + scroll * 0.9f, -6.5f, 5.5f);
                ApplyStaticCamera();
            }
        }

        void UpdateCameraYaw(float dt)
        {
            bool left = Input.GetKey(KeyCode.Q);
            bool right = Input.GetKey(KeyCode.E);
            if (left) camYaw += camYawSpeed * dt;
            if (right) camYaw -= camYawSpeed * dt;
            if (left || right) ApplyStaticCamera();
        }

        void SetupWorld()
        {
            cam = Camera.main;
            if (cam == null)
            {
                var cg = new GameObject("Main Camera");
                cg.tag = "MainCamera";
                cam = cg.AddComponent<Camera>();
            }
            cam.clearFlags = CameraClearFlags.SolidColor;

            var lg = new GameObject("Sun");
            sunLight = lg.AddComponent<Light>();
            sunLight.type = LightType.Directional;
            lg.transform.rotation = Quaternion.Euler(50, -30, 0);

            ApplyLighting();
            ApplyStaticCamera();

            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.transform.localScale = new Vector3(20, 1, 20);
            floor.GetComponent<Renderer>().material = Mat(new Color(0.08f, 0.10f, 0.14f));

            if (config.particleMaterial != null)
            {
                pMat = new Material(config.particleMaterial);
            }
            else
            {
                Shader s = Shader.Find("Universal Render Pipeline/Unlit");
                if (s == null) s = Shader.Find("Unlit/Color");
                if (s == null) s = Shader.Find("Sprites/Default");

                pMat = new Material(s);
                pMat.color = config.particleColor;
                if (pMat.HasProperty("_BaseColor")) pMat.SetColor("_BaseColor", config.particleColor);
            }

            if (pMat.HasProperty("_EmissionColor"))
            {
                pMat.EnableKeyword("_EMISSION");
                pMat.SetColor("_EmissionColor", config.particleEmission);
            }

            var pGo = new GameObject("Particles");
            var mf = pGo.AddComponent<MeshFilter>();
            particleMesh = new Mesh();
            particleMesh.MarkDynamic();
            mf.sharedMesh = particleMesh;
            var mr = pGo.AddComponent<MeshRenderer>();
            mr.sharedMaterial = pMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;

            hl = new GameObject("Highlight").AddComponent<LineRenderer>();
            hl.positionCount = 16;
            hl.widthMultiplier = 0.05f;
            hl.enabled = false;
            hl.material = new Material(FindShader("Sprites/Default"));
        }

        GameObject NewGo(string name, IEditable data)
        {
            var go = new GameObject(name);
            go.AddComponent<ItemRef>().Data = data;
            return go;
        }

        Item Register(Item it) { items.Add(it); return it; }
        Vector3 FloorPos(Vector3 p) => new Vector3(p.x, 0f, p.z);

        Item AddEmitter(Vector3 p)
        {
            var e = new Emitter(FloorPos(p));
            sim.Emitters.Add(e);
            var go = NewGo("Излучатель", e);
            var model = AttachModel(go, "Emitter");
            if (model != null)
            {
                var b = GetModelBounds(model, go.transform);
                e.OriginOffset = b.center;
            }
            return Register(new Item { Data = e, Go = go, Model = model ? model.transform : null, BaseY = 0f });
        }

        Item AddMirror(Vector3 p)
        {
            var m = new Mirror(new Vector3(p.x, 1.1f, p.z));
            sim.Interactors.Add(m);
            var go = NewGo("Зеркало", m);
            var model = AttachModel(go, "Mirror", 0.5f);
            if (model != null)
            {
                var b = GetModelBounds(model, go.transform);
                m.CenterOffset = b.center;
                m.Width = b.size.x;
                m.Height = b.size.y;
            }
            return Register(new Item { Data = m, Go = go, Model = model ? model.transform : null, BaseY = 1.1f });
        }

        Item AddMagnet(Vector3 p, bool on = true)
        {
            var mg = new Magnet(FloorPos(p), on);
            sim.Interactors.Add(mg);
            var go = NewGo("Магнит", mg);
            var model = AttachModel(go, "Magnet", 1f / 1.5f);
            if (model != null)
            {
                var b = GetModelBounds(model, go.transform);
                mg.CenterOffset = b.center;
                mg.BaseRadius = Mathf.Max(b.extents.x, b.extents.y, b.extents.z);
            }
            return Register(new Item { Data = mg, Go = go, Model = model ? model.transform : null, BaseY = 0f });
        }

        Item AddBarrier(Vector3 p, float thickness = 0.6f)
        {
            var br = new Barrier(FloorPos(p), thickness);
            sim.Interactors.Add(br);
            var go = NewGo("Преграда", br);
            var model = AttachModel(go, "Barrier");
            if (model != null)
            {
                var b = GetModelBounds(model, go.transform);
                br.CenterOffset = b.center;
                br.Width = b.size.x;
                br.Height = b.size.y;
                br.Thickness = b.size.z;
            }
            return Register(new Item { Data = br, Go = go, Model = model ? model.transform : null, BaseY = 0f });
        }

        Item AddWall(Vector3 p)
        {
            var w = new Wall(FloorPos(p));
            sim.Interactors.Add(w);
            var go = NewGo("Глухая преграда", w);
            var model = AttachModel(go, "Wall");
            if (model != null)
            {
                var b = GetModelBounds(model, go.transform);
                w.CenterOffset = b.center;
                w.Width = b.size.x;
                w.Height = b.size.y;
                w.Thickness = b.size.z;
            }
            return Register(new Item { Data = w, Go = go, Model = model ? model.transform : null, BaseY = 0f });
        }

        Item AddModerator(Vector3 p)
        {
            var md = new Moderator(FloorPos(p));
            sim.Interactors.Add(md);
            var go = NewGo("Замедлитель", md);
            var model = AttachModel(go, "Moderator", 0.2f);
            if (model != null)
            {
                var b = GetModelBounds(model, go.transform);
                md.CenterOffset = b.center;
                md.BaseRadius = Mathf.Max(b.extents.x, b.extents.y, b.extents.z);
            }
            var lines = new LineRenderer[3];
            for (int k = 0; k < 3; k++)
            {
                var lg = new GameObject("Ring");
                lg.transform.SetParent(go.transform, false);
                var lr = lg.AddComponent<LineRenderer>();
                lr.positionCount = 33;
                lr.widthMultiplier = 0.03f;
                lr.material = new Material(FindShader("Sprites/Default"));
                lr.startColor = new Color(0.3f, 0.85f, 0.9f, 0.8f);
                lr.endColor = lr.startColor;
                lines[k] = lr;
            }
            return Register(new Item
            {
                Data = md,
                Go = go,
                Model = model ? model.transform : null,
                BaseY = 0f,
                Lines = lines
            });
        }

        Item AddCritical(Vector3 p)
        {
            var c = new CriticalSource(FloorPos(p));
            sim.Interactors.Add(c);
            sim.Emitters.Add(c.Inner);
            var go = NewGo("Графитовый стержень", c);
            var model = AttachModel(go, "CriticalSource", 0.5f);
            if (model != null)
            {
                var b = GetModelBounds(model, go.transform);
                c.CenterOffset = b.center;
                c.Height = b.size.y;
                c.Radius = Mathf.Max(b.extents.x, b.extents.z);
            }
            c.Inner.Position = c.Position;
            c.Inner.OriginOffset = c.CenterOffset;
            var mats = FindDoseMaterials(model, config.criticalSourceMaterial);
            return Register(new Item
            {
                Data = c,
                Go = go,
                Model = model ? model.transform : null,
                BaseY = 0f,
                DoseMaterials = mats
            });
        }

        Item AddDos(Vector3 p)
        {
            var d = new Dosimeter(FloorPos(p));
            sim.Interactors.Add(d);
            var go = NewGo("Дозиметр", d);
            var model = AttachModel(go, "Dosimeter");
            if (model != null)
            {
                var b = GetModelBounds(model, go.transform);
                d.ModelMinY = b.min.y;
                d.BaseCenterOffset = b.center;
                d.BaseRadius = Mathf.Max(b.extents.x, b.extents.y, b.extents.z);
            }
            var mats = FindDoseMaterials(model, config.dosimeterMaterial);
            return Register(new Item
            {
                Data = d,
                Go = go,
                Model = model ? model.transform : null,
                BaseY = 0f,
                DoseMaterials = mats
            });
        }

        void ClearWorld()
        {
            foreach (var it in items) if (it.Go != null) Destroy(it.Go);
            items.Clear();
            sim.Emitters.Clear();
            sim.Interactors.Clear();
            sim.Clear();
            held = null;
            draggingSelected = false;
            Select(null);
        }

        public void ClearScene() { ClearWorld(); }

        void StartGame() { camZoom = 0f; camYaw = 0f; LoadTemplate(SimBus.TemplateNames[0]); }

        void GoMenu()
        {
            playing = false;
            draggingSelected = false;
            hl.enabled = false;
            SimBus.State = 0;
            ApplyStaticCamera();
        }

        void ExitApp()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        void SetPause(bool p) { sim.Paused = p; SimBus.PausedState = p; }
        void SetSpeed(float s) { sim.TimeScale = s; SimBus.SpeedState = s; }
        public void SetVectorSpeed(float vs) { sim.VectorSpeed = Mathf.Clamp(vs, 0.1f, 5f); }
        public float GetVectorSpeed() { return sim.VectorSpeed; }

        void ResetDoses()
        {
            foreach (var it in items)
            {
                var d = it.Data as Dosimeter; if (d != null) d.Dose = 0f;
                var c = it.Data as CriticalSource; if (c != null) c.Reset();
            }
        }

        void Select(Item i)
        {
            sel = i;
            draggingSelected = false;
            SimBus.Selected = i != null ? i.Data : null;
        }

        public void ClearSelection() { Select(null); }

        public string[] GetSavedSceneNames()
        {
            if (!Directory.Exists(SaveDir)) return Array.Empty<string>();
            var files = Directory.GetFiles(SaveDir, "*.json");
            var names = new List<string>(files.Length);
            foreach (var f in files) names.Add(Path.GetFileNameWithoutExtension(f));
            names.Sort();
            return names.ToArray();
        }

        string SceneFilePath(string name)
        {
            string safe = string.IsNullOrWhiteSpace(name) ? "Сцена" : name.Trim();
            foreach (char c in Path.GetInvalidFileNameChars()) safe = safe.Replace(c, '_');
            return Path.Combine(SaveDir, safe + ".json");
        }

        public void SaveScene(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) name = "Сцена_" + DateTime.Now.ToString("HHmmss");
            var sc = new SavedScene
            {
                Name = name.Trim(),
                TimeScale = sim.TimeScale,
                VectorSpeed = sim.VectorSpeed
            };
            foreach (var it in items)
            {
                var so = new SavedObject { Pos = it.Data.Position };
                if (it.Data is Emitter e)
                {
                    so.Kind = "emitter";
                    so.BoolVal = e.On; so.IntVal = e.Mode;
                    so.F1 = e.Rate; so.F2 = e.Speed; so.F3 = e.Life; so.F4 = e.Angle; so.F5 = e.Yaw;
                }
                else if (it.Data is Mirror m)
                {
                    so.Kind = "mirror";
                    so.F1 = m.Angle;
                }
                else if (it.Data is Magnet mg)
                {
                    so.Kind = "magnet";
                    so.BoolVal = mg.On;
                    so.F1 = mg.Strength; so.F2 = mg.RangeMultiplier;
                }
                else if (it.Data is Barrier br)
                {
                    so.Kind = "barrier";
                    so.F1 = br.Width; so.F2 = br.Height; so.F3 = br.Thickness; so.F4 = br.Density; so.F5 = br.Yaw;
                }
                else if (it.Data is Wall wl)
                {
                    so.Kind = "wall";
                    so.F1 = wl.Width; so.F2 = wl.Height; so.F3 = wl.Thickness; so.F4 = wl.Yaw;
                }
                else if (it.Data is Moderator md)
                {
                    so.Kind = "moderator";
                    so.F1 = md.RadiusMultiplier; so.F2 = md.Drag;
                }
                else if (it.Data is CriticalSource cs)
                {
                    so.Kind = "critical";
                    so.F1 = cs.Limit; so.F2 = cs.Dose; so.F3 = cs.Inner.Rate; so.BoolVal = cs.Inner.On;
                }
                else if (it.Data is Dosimeter d)
                {
                    so.Kind = "dos";
                    so.F1 = d.ScaleMultiplier; so.F2 = d.Limit; so.F3 = d.Dose;
                }
                sc.Items.Add(so);
            }
            File.WriteAllText(SceneFilePath(sc.Name), JsonUtility.ToJson(sc, true));
        }

        void ApplyScene(SavedScene sc)
        {
            if (sc == null) return;
            ClearWorld();
            playing = true;
            SimBus.State = 1;
            SetSpeed(sc.TimeScale > 0f ? sc.TimeScale : 1f);
            SetVectorSpeed(sc.VectorSpeed > 0f ? sc.VectorSpeed : 1f);

            foreach (var so in sc.Items)
            {
                if (so.Kind == "emitter")
                {
                    var it = AddEmitter(so.Pos);
                    var e = (Emitter)it.Data;
                    e.On = so.BoolVal; e.Mode = so.IntVal;
                    e.Rate = so.F1; e.Speed = so.F2; e.Life = so.F3; e.Angle = so.F4; e.Yaw = so.F5;
                }
                else if (so.Kind == "mirror")
                {
                    var it = AddMirror(so.Pos);
                    var m = (Mirror)it.Data;
                    m.Angle = so.F1;
                }
                else if (so.Kind == "magnet")
                {
                    var it = AddMagnet(so.Pos, so.BoolVal);
                    var mg = (Magnet)it.Data;
                    mg.Strength = so.F1;
                    if (so.F2 > 0f) mg.RangeMultiplier = so.F2;
                }
                else if (so.Kind == "barrier")
                {
                    var it = AddBarrier(so.Pos, so.F3 > 0f ? so.F3 : 0.6f);
                    var br = (Barrier)it.Data;
                    br.Density = so.F4; br.Yaw = so.F5;
                }
                else if (so.Kind == "wall")
                {
                    var it = AddWall(so.Pos);
                    var wl = (Wall)it.Data;
                    wl.Yaw = so.F4;
                }
                else if (so.Kind == "moderator")
                {
                    var it = AddModerator(so.Pos);
                    var md = (Moderator)it.Data;
                    if (so.F1 > 0f) md.RadiusMultiplier = so.F1;
                    md.Drag = so.F2;
                }
                else if (so.Kind == "critical")
                {
                    var it = AddCritical(so.Pos);
                    var cs = (CriticalSource)it.Data;
                    cs.Limit = so.F1; cs.Dose = so.F2; cs.Inner.Rate = so.F3; cs.Inner.On = so.BoolVal;
                }
                else if (so.Kind == "dos")
                {
                    var it = AddDos(so.Pos);
                    var d = (Dosimeter)it.Data;
                    d.ScaleMultiplier = so.F1 > 0f ? so.F1 : 1f;
                    d.Limit = so.F2; d.Dose = so.F3;
                }
            }
            foreach (var it in items) Refresh(it);
            ApplyStaticCamera();
        }

        public void LoadScene(string name)
        {
            string p = SceneFilePath(name);
            if (!File.Exists(p)) return;
            ApplyScene(JsonUtility.FromJson<SavedScene>(File.ReadAllText(p)));
        }

        public void RenameScene(string oldName, string newName)
        {
            if (string.IsNullOrWhiteSpace(oldName) || string.IsNullOrWhiteSpace(newName)) return;
            string oldPath = SceneFilePath(oldName);
            string newPath = SceneFilePath(newName);
            if (!File.Exists(oldPath)) return;
            var sc = JsonUtility.FromJson<SavedScene>(File.ReadAllText(oldPath));
            if (sc != null)
            {
                sc.Name = newName.Trim();
                if (File.Exists(newPath) && !string.Equals(oldPath, newPath, StringComparison.OrdinalIgnoreCase))
                    File.Delete(newPath);
                File.WriteAllText(newPath, JsonUtility.ToJson(sc, true));
                if (!string.Equals(oldPath, newPath, StringComparison.OrdinalIgnoreCase))
                    File.Delete(oldPath);
            }
        }

        public void DeleteScene(string name)
        {
            string p = SceneFilePath(name);
            if (File.Exists(p)) File.Delete(p);
        }

        public void LoadTemplate(string tpl)
        {
            var sc = new SavedScene { Name = tpl, TimeScale = 1f, VectorSpeed = 1f };

            if (tpl == "1. Затухание в преграде")
            {
                sc.Items.Add(new SavedObject { Kind = "emitter", Pos = new Vector3(0f, 0f, -10f), BoolVal = true, IntVal = 0, F1 = 400f, F2 = 8f, F3 = 6f, F4 = 30f, F5 = 0f });
                sc.Items.Add(new SavedObject { Kind = "dos", Pos = new Vector3(0f, 0f, -8f), F1 = 1f, F2 = 15f });
                sc.Items.Add(new SavedObject { Kind = "barrier", Pos = new Vector3(0f, 0f, -6f), F3 = 0.5f, F4 = 0.2f, F5 = 90f });
                sc.Items.Add(new SavedObject { Kind = "dos", Pos = new Vector3(0f, 0f, -4f), F1 = 1f, F2 = 15f });
                sc.Items.Add(new SavedObject { Kind = "barrier", Pos = new Vector3(0f, 0f, -2f), F3 = 1.0f, F4 = 0.3f, F5 = 90f });
                sc.Items.Add(new SavedObject { Kind = "dos", Pos = new Vector3(0f, 0f, 0f), F1 = 1f, F2 = 15f });
            }
            else if (tpl == "2. Отражение и магнит")
            {
                sc.Items.Add(new SavedObject { Kind = "emitter", Pos = new Vector3(-4f, 0f, -8f), BoolVal = true, IntVal = 0, F1 = 800f, F2 = 8f, F3 = 5f, F4 = 10f, F5 = 0f });
                sc.Items.Add(new SavedObject { Kind = "mirror", Pos = new Vector3(-4f, 0f, -4f), F1 = 315f });

                sc.Items.Add(new SavedObject { Kind = "wall", Pos = new Vector3(3f, 0f, -1f), F4 = 0f });
                sc.Items.Add(new SavedObject { Kind = "wall", Pos = new Vector3(3f, 0f, -7f), F4 = 0f });
                sc.Items.Add(new SavedObject { Kind = "wall", Pos = new Vector3(7f, 0f, -4f), F4 = 90f });

                sc.Items.Add(new SavedObject { Kind = "dos", Pos = new Vector3(5f, 0f, -4f), F1 = 1f, F2 = 15f });

                sc.Items.Add(new SavedObject { Kind = "magnet", Pos = new Vector3(0.5f, 0f, -4f), BoolVal = true, F1 = 6f, F2 = 5f });
                sc.Items.Add(new SavedObject { Kind = "magnet", Pos = new Vector3(0.5f, 0f, -2.5f), BoolVal = false, F1 = 5f, F2 = 3f });
                sc.Items.Add(new SavedObject { Kind = "magnet", Pos = new Vector3(-1f, 0f, -6f), BoolVal = false, F1 = 5f, F2 = 3f });
            }
            else if (tpl == "3. Вторичная эмиссия")
            {
                sc.Items.Add(new SavedObject { Kind = "emitter", Pos = new Vector3(-4f, 0f, -6f), BoolVal = true, IntVal = 0, F1 = 600f, F2 = 8f, F3 = 5f, F4 = 15f, F5 = 90f });
                sc.Items.Add(new SavedObject { Kind = "moderator", Pos = new Vector3(-1f, 0f, -6f), F1 = 5f, F2 = 2.5f });
                sc.Items.Add(new SavedObject { Kind = "critical", Pos = new Vector3(1.5f, 0f, -6f), F1 = 5f, F3 = 400f });

                sc.Items.Add(new SavedObject { Kind = "dos", Pos = new Vector3(1.5f, 0f, -3f), F1 = 1f, F2 = 20f });
                sc.Items.Add(new SavedObject { Kind = "dos", Pos = new Vector3(1.5f, 0f, -9f), F1 = 1f, F2 = 20f });
                sc.Items.Add(new SavedObject { Kind = "dos", Pos = new Vector3(4f, 0f, -6f), F1 = 1f, F2 = 20f });
                sc.Items.Add(new SavedObject { Kind = "dos", Pos = new Vector3(-1f, 0f, -9f), F1 = 1f, F2 = 20f });
            }

            ApplyScene(sc);
        }

        void Update()
        {
            SimBus.Fps = Mathf.Lerp(SimBus.Fps, 1f / Mathf.Max(Time.unscaledDeltaTime, 1e-4f), 0.1f);
            SimBus.CpuTime = cpuRecorder.Valid ? cpuRecorder.LastValue / 1000000f : 0f;
            SimBus.GpuTime = gpuRecorder.Valid ? gpuRecorder.LastValue / 1000000f : 0f;

            ApplyLighting();
            ApplyStaticCamera();

            if (!playing) return;

            float dt = Time.deltaTime;
            if (!SimUI.ModalOpen)
            {
                if (Input.GetKeyDown(KeyCode.Space)) SimBus.RaisePause(!SimBus.PausedState);
                if (Input.GetKeyDown(KeyCode.R)) ResetDoses();
                if (Input.GetKeyDown(KeyCode.X) || Input.GetKeyDown(KeyCode.Delete)) DeleteSel();

                if (Input.GetKeyDown(KeyCode.Escape))
                {
                    if (sel != null) Select(null);
                    else GoMenu();
                    return;
                }

                if (sel != null) SelectedItemInteraction();
                else
                {
                    UpdateCameraZoom();
                    UpdateCameraYaw(dt);
                    if (Input.GetMouseButtonDown(0) && !SimUI.Over(Input.mousePosition)) PickClick();
                }
            }

            sim.Step(dt);
            foreach (var it in items) Refresh(it);
            UpdateHighlight(sel);
            DrawParticles();

            SimBus.Particles = sim.Alive;
            SimBus.Objects = items.Count;
        }

        void SelectedItemInteraction()
        {
            if (sel == null || cam == null) return;

            float wheel = Input.mouseScrollDelta.y;
            if (Mathf.Abs(wheel) > 0.001f)
            {
                Vector3 p = sel.Data.Position;
                p.y = Mathf.Max(0f, p.y + wheel * 0.35f);
                sel.Data.Position = p;
            }

            Plane movePlane = new Plane(Vector3.up, new Vector3(0f, sel.Data.Position.y, 0f));
            Ray ray = cam.ScreenPointToRay(Input.mousePosition);

            if (Input.GetMouseButtonDown(0) && !SimUI.Over(Input.mousePosition) && movePlane.Raycast(ray, out float enter))
            {
                dragOffset = sel.Data.Position - ray.GetPoint(enter);
                draggingSelected = true;
            }
            if (Input.GetMouseButton(0) && draggingSelected && movePlane.Raycast(ray, out enter))
            {
                Vector3 next = ray.GetPoint(enter) + dragOffset;
                next.y = Mathf.Max(0f, sel.Data.Position.y);
                sel.Data.Position = next;
            }
            if (Input.GetMouseButtonUp(0)) draggingSelected = false;
            if (Input.GetMouseButtonDown(1)) Select(null);
        }

        void PickClick()
        {
            Item found = null;
            if (Physics.Raycast(cam.ScreenPointToRay(Input.mousePosition), out RaycastHit hit, 200f))
            {
                var r = hit.collider.GetComponentInParent<ItemRef>();
                if (r != null) found = items.Find(i => i.Data == r.Data);
            }
            Select(found);
        }

        Vector3 SpawnFloorPoint() { return new Vector3(0f, 0f, -4f); }

        void SpawnItem(string type)
        {
            if (!playing) return;
            Vector3 p = SpawnFloorPoint();
            Item it = type == "dos" ? AddDos(p)
                    : type == "mirror" ? AddMirror(p)
                    : type == "magnet" ? AddMagnet(p)
                    : type == "barrier" ? AddBarrier(p)
                    : type == "wall" ? AddWall(p)
                    : type == "moderator" ? AddModerator(p)
                    : type == "critical" ? AddCritical(p)
                    : AddEmitter(p);

            it.Data.Position = new Vector3(p.x, it.BaseY, p.z);
            Select(it);
        }

        void DeleteSel()
        {
            var t = sel ?? held;
            if (t == null) return;
            var e = t.Data as Emitter; if (e != null) sim.Emitters.Remove(e);
            var ii = t.Data as IInteractor; if (ii != null) sim.Interactors.Remove(ii);
            var cs2 = t.Data as CriticalSource; if (cs2 != null) sim.Emitters.Remove(cs2.Inner);
            if (t.Go != null) Destroy(t.Go);
            items.Remove(t);
            if (held == t) held = null;
            if (sel == t) Select(null);
        }

        void Refresh(Item it)
        {
            if (it == null || it.Go == null || it.Data == null) return;
            var t = it.Go.transform;
            t.position = it.Data.Position;

            var e = it.Data as Emitter;
            var m = it.Data as Mirror;
            var d = it.Data as Dosimeter;
            var br = it.Data as Barrier;
            var wl = it.Data as Wall;
            var md = it.Data as Moderator;
            var cs = it.Data as CriticalSource;

            if (e != null) t.rotation = Quaternion.Euler(0, e.Yaw, 0);
            else if (m != null) t.rotation = Quaternion.Euler(0, m.Angle, 0);
            else if (wl != null) t.rotation = Quaternion.Euler(0, wl.Yaw, 0);
            else if (br != null) t.rotation = Quaternion.Euler(0, br.Yaw, 0);
            else if (md != null)
            {
                for (int k = 0; k < 3; k++) SetRing(it.Lines[k], k, md.Radius, md.Center);
            }
            else if (d != null)
            {
                if (it.Model != null)
                {
                    it.Model.localScale = Vector3.one * d.ScaleMultiplier;
                    it.Model.localPosition = new Vector3(0, -d.ModelMinY * d.ScaleMultiplier, 0);
                }
                if (it.DoseMaterials != null && it.DoseMaterials.Length > 0)
                {
                    Color c = Color.HSVToRGB(0.33f * (1f - d.Fill), 0.85f, 0.9f);
                    for (int k = 0; k < it.DoseMaterials.Length; k++)
                        SetMaterialColor(it.DoseMaterials[k], c);
                }
            }
            else if (cs != null)
            {
                cs.Inner.Position = cs.Position;
                cs.Inner.OriginOffset = cs.CenterOffset;

                if (it.DoseMaterials != null && it.DoseMaterials.Length > 0)
                {
                    Color baseCol = cs.Active
                        ? new Color(1f, 0.9f, 0.25f)
                        : Color.Lerp(new Color(0.35f, 0.35f, 0.35f), new Color(1f, 0.45f, 0.1f), cs.Fill);
                    float emitIntensity = cs.Active ? 3.2f : cs.Fill * 2.2f;
                    Color emitCol = new Color(1f, 0.55f, 0.1f) * emitIntensity;
                    for (int k = 0; k < it.DoseMaterials.Length; k++)
                    {
                        var mat = it.DoseMaterials[k];
                        if (mat == null) continue;
                        SetMaterialColor(mat, baseCol);

                        if (emitIntensity > 0.01f)
                        {
                            mat.EnableKeyword("_EMISSION");
                            if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", emitCol);
                            if (mat.HasProperty("_EmissiveColor")) mat.SetColor("_EmissiveColor", emitCol);
                        }
                        else
                        {
                            mat.DisableKeyword("_EMISSION");
                            if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", Color.black);
                            if (mat.HasProperty("_EmissiveColor")) mat.SetColor("_EmissiveColor", Color.black);
                        }
                    }
                }
            }
        }

        static void SetRing(LineRenderer lr, int axis, float r, Vector3 c)
        {
            for (int k = 0; k <= 32; k++)
            {
                float a = k / 32f * 6.2832f, x = Mathf.Cos(a) * r, y = Mathf.Sin(a) * r;
                Vector3 o = axis == 0 ? new Vector3(x, y, 0)
                            : axis == 1 ? new Vector3(x, 0, y)
                            : new Vector3(0, x, y);
                lr.SetPosition(k, c + o);
            }
        }

        void UpdateHighlight(Item target)
        {
            if (target == null || target.Go == null) { hl.enabled = false; return; }
            var b = new Bounds(target.Go.transform.position, Vector3.zero);
            foreach (var r in target.Go.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
            Vector3 a = b.min, z = b.max;
            Vector3[] c =
            {
                new Vector3(a.x, a.y, a.z), new Vector3(z.x, a.y, a.z), new Vector3(z.x, a.y, z.z), new Vector3(a.x, a.y, z.z),
                new Vector3(a.x, z.y, a.z), new Vector3(z.x, z.y, a.z), new Vector3(z.x, z.y, z.z), new Vector3(a.x, z.y, z.z)
            };
            int[] path = { 0, 1, 2, 3, 0, 4, 5, 6, 7, 4, 5, 1, 2, 6, 7, 3 };
            for (int k = 0; k < 16; k++) hl.SetPosition(k, c[path[k]]);
            Color col = new Color(0.25f, 0.82f, 1f);
            hl.startColor = col;
            hl.endColor = col;
            hl.enabled = true;
        }

        void DrawParticles()
        {
            particleVerts.Clear();
            particleTris.Clear();

            Vector3 camRight = cam.transform.right;
            Vector3 camUp = cam.transform.up;
            float baseSize = config.particleSize;

            int idx = 0;
            for (int i = 0; i < RadiationSim.Max; i++)
            {
                if (sim.Life[i] <= 0f) continue;

                float intensity = sim.Intensity(i);
                float s = baseSize * intensity * Mathf.Min(1f, sim.Life[i] / 0.4f);
                if (s <= 0.001f) continue;

                Vector3 pos = sim.Pos[i];
                Vector3 r = camRight * s;
                Vector3 u = camUp * s;

                particleVerts.Add(pos - r - u);
                particleVerts.Add(pos + r - u);
                particleVerts.Add(pos + r + u);
                particleVerts.Add(pos - r + u);

                particleTris.Add(idx + 0); particleTris.Add(idx + 1); particleTris.Add(idx + 2);
                particleTris.Add(idx + 0); particleTris.Add(idx + 2); particleTris.Add(idx + 3);
                idx += 4;
            }

            particleMesh.Clear();
            if (particleVerts.Count > 0)
            {
                particleMesh.SetVertices(particleVerts);
                particleMesh.SetTriangles(particleTris, 0);
                particleMesh.RecalculateBounds();
            }
        }
    }
}