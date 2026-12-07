using UnityEngine;

namespace RadSandbox
{
    public class SimUI : MonoBehaviour
    {
        public static bool ModalOpen;

        static Rect leftR, rightR, vecR, modalR, hudR;
        static float S = 1f;
        GUIStyle titleStyle, hudTitleStyle, hudTextStyle, panelStyle, windowStyle, headerStyle, labelStyle, buttonStyle, toggleStyle, fieldStyle;
        Texture2D panelTex, buttonTex, buttonHoverTex, fieldTex, modalBgTex;
        static Texture2D _whiteTex;

        static Texture2D WhiteTex
        {
            get
            {
                if (_whiteTex == null)
                {
                    _whiteTex = new Texture2D(1, 1);
                    _whiteTex.SetPixel(0, 0, Color.white);
                    _whiteTex.Apply();
                }
                return _whiteTex;
            }
        }

        SimController ctrl;
        string sceneNameInput = "Моя_сцена";
        string selectedScene = "";
        string renameInput = "";
        int templateIndex = 0;
        Vector2 scenesScroll;
        Vector2 rightScroll;

        public static bool Over(Vector2 mouse)
        {
            var p = new Vector2(mouse.x, Screen.height - mouse.y) / S;
            if (ModalOpen) return modalR.Contains(p);
            return leftR.Contains(p) || rightR.Contains(p) || vecR.Contains(p) || hudR.Contains(p);
        }

        static Texture2D MakeTex(Color col)
        {
            var tex = new Texture2D(1, 1);
            tex.SetPixel(0, 0, col);
            tex.Apply();
            return tex;
        }

        void InitStyles()
        {
            if (panelStyle != null) return;

            panelTex = MakeTex(new Color(0.06f, 0.10f, 0.16f, 0.95f));
            buttonTex = MakeTex(new Color(0.12f, 0.20f, 0.32f, 1f));
            buttonHoverTex = MakeTex(new Color(0.18f, 0.35f, 0.55f, 1f));
            fieldTex = MakeTex(new Color(0.03f, 0.06f, 0.10f, 1f));
            modalBgTex = MakeTex(new Color(0.04f, 0.08f, 0.14f, 0.98f));

            Color textLight = new Color(0.85f, 0.92f, 1f);
            Color accentCyan = new Color(0.3f, 0.8f, 1f);
            Color accentOrange = new Color(1f, 0.6f, 0.2f);

            titleStyle = new GUIStyle(GUI.skin.label) { fontSize = 42, alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            titleStyle.normal.textColor = textLight;

            hudTitleStyle = new GUIStyle(GUI.skin.label) { fontSize = 14, fontStyle = FontStyle.Bold };
            hudTitleStyle.normal.textColor = accentCyan;

            hudTextStyle = new GUIStyle(GUI.skin.label) { fontSize = 12 };
            hudTextStyle.normal.textColor = textLight;

            panelStyle = new GUIStyle(GUI.skin.box) { padding = new RectOffset(10, 10, 10, 10) };
            panelStyle.normal.background = panelTex;

            windowStyle = new GUIStyle(GUI.skin.window) { padding = new RectOffset(12, 12, 30, 12) };
            windowStyle.normal.background = modalBgTex;
            windowStyle.normal.textColor = accentCyan;
            windowStyle.fontStyle = FontStyle.Bold;

            headerStyle = new GUIStyle(GUI.skin.label) { fontSize = 15, fontStyle = FontStyle.Bold };
            headerStyle.normal.textColor = accentOrange;

            labelStyle = new GUIStyle(GUI.skin.label) { fontSize = 12 };
            labelStyle.normal.textColor = textLight;

            buttonStyle = new GUIStyle(GUI.skin.button) { fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            buttonStyle.normal.background = buttonTex;
            buttonStyle.normal.textColor = textLight;
            buttonStyle.hover.background = buttonHoverTex;
            buttonStyle.hover.textColor = Color.white;
            buttonStyle.active.background = buttonHoverTex;
            buttonStyle.active.textColor = accentCyan;
            buttonStyle.margin = new RectOffset(0, 0, 2, 2);

            toggleStyle = new GUIStyle(GUI.skin.toggle) { fontSize = 13, fontStyle = FontStyle.Bold };
            toggleStyle.normal.textColor = textLight;
            toggleStyle.onNormal.textColor = accentCyan;

            fieldStyle = new GUIStyle(GUI.skin.textField) { fontSize = 13, padding = new RectOffset(6, 6, 4, 4) };
            fieldStyle.normal.background = fieldTex;
            fieldStyle.normal.textColor = textLight;
            fieldStyle.focused.background = fieldTex;
            fieldStyle.focused.textColor = Color.white;
        }

        void Awake()
        {
            ctrl = GetComponent<SimController>();
        }

        void OnGUI()
        {
            if (ctrl == null) ctrl = FindObjectOfType<SimController>();
            InitStyles();

            S = Mathf.Max(1f, Screen.height / 800f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(S, S, 1f));
            float W = Screen.width / S, H = Screen.height / S;

            if (SimBus.State == 0)
            {
                Menu(W, H);
                leftR = rightR = vecR = modalR = hudR = Rect.zero;
                ModalOpen = false;
                return;
            }

            Left(H);
            VectorSpeedPanel();
            Right(W, H);
            Hud(W, H);

            if (ModalOpen) ScenesModal(W, H);
            else modalR = Rect.zero;
        }

        void Menu(float W, float H)
        {
            GUI.color = new Color(0.02f, 0.04f, 0.08f, 1f);
            GUI.DrawTexture(new Rect(0, 0, W, H), WhiteTex);
            GUI.color = Color.white;

            GUI.Label(new Rect(0, H / 2 - 180, W, 60), "ПЕСОЧНИЦА РАДИАЦИИ", titleStyle);

            if (GUI.Button(new Rect(W / 2 - 140, H / 2 - 60, 280, 50), "НАЧАТЬ", buttonStyle)) SimBus.RaiseStart();
            if (GUI.Button(new Rect(W / 2 - 140, H / 2 + 0, 280, 50), "ПУСТАЯ СЦЕНА", buttonStyle))
            {
                SimBus.RaiseStart();
                if (ctrl != null) ctrl.ClearScene();
            }
            if (GUI.Button(new Rect(W / 2 - 140, H / 2 + 60, 280, 50), "ВЫЙТИ", buttonStyle)) SimBus.RaiseExit();
        }

        void Left(float H)
        {
            leftR = new Rect(15, 15, 220, H - 30);
            GUILayout.BeginArea(leftR, panelStyle);

            GUILayout.Label("СОЗДАНИЕ ОБЪЕКТОВ", headerStyle);
            GUILayout.Space(5);
            if (GUILayout.Button("Дозиметр", buttonStyle)) SimBus.RaiseSpawn("dos");
            if (GUILayout.Button("Зеркало", buttonStyle)) SimBus.RaiseSpawn("mirror");
            if (GUILayout.Button("Излучатель", buttonStyle)) SimBus.RaiseSpawn("emitter");
            if (GUILayout.Button("Магнит", buttonStyle)) SimBus.RaiseSpawn("magnet");
            if (GUILayout.Button("Преграда", buttonStyle)) SimBus.RaiseSpawn("barrier");
            if (GUILayout.Button("Глухая преграда", buttonStyle)) SimBus.RaiseSpawn("wall");
            if (GUILayout.Button("Замедлитель", buttonStyle)) SimBus.RaiseSpawn("moderator");
            if (GUILayout.Button("Графитовый стержень", buttonStyle)) SimBus.RaiseSpawn("critical");

            GUILayout.Space(15);
            GUILayout.Label("СЦЕНЫ И ШАБЛОНЫ", headerStyle);
            GUILayout.Space(5);
            sceneNameInput = GUILayout.TextField(sceneNameInput, 40, fieldStyle);
            if (GUILayout.Button("Сохранить сцену", buttonStyle) && ctrl != null)
            {
                ctrl.SaveScene(sceneNameInput);
                selectedScene = sceneNameInput.Trim();
                renameInput = selectedScene;
            }
            if (GUILayout.Button("Менеджер сцен", buttonStyle))
            {
                if (ctrl != null)
                {
                    var list = ctrl.GetSavedSceneNames();
                    if (string.IsNullOrEmpty(selectedScene) && list.Length > 0)
                    {
                        selectedScene = list[0];
                        renameInput = selectedScene;
                    }
                }
                ModalOpen = true;
            }

            GUILayout.Space(5);
            int nextTpl = GUILayout.SelectionGrid(templateIndex, SimBus.TemplateNames, 1, buttonStyle);
            if (nextTpl != templateIndex)
            {
                templateIndex = nextTpl;
                if (ctrl != null) ctrl.LoadTemplate(SimBus.TemplateNames[templateIndex]);
            }

            GUILayout.Space(15);
            GUILayout.Label("УПРАВЛЕНИЕ", headerStyle);
            GUILayout.Space(5);
            bool p = GUILayout.Toggle(SimBus.PausedState, " ПАУЗА (Space)", toggleStyle);
            if (p != SimBus.PausedState) SimBus.RaisePause(p);

            GUILayout.Label("Скорость времени: x" + SimBus.SpeedState.ToString("0.0"), labelStyle);
            float sp = GUILayout.HorizontalSlider(SimBus.SpeedState, 0.1f, 3f);
            if (!Mathf.Approximately(sp, SimBus.SpeedState)) SimBus.RaiseSpeed(sp);

            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Сбросить дозы", buttonStyle)) SimBus.RaiseResetDoses();
            if (GUILayout.Button("Очистить сцену", buttonStyle) && ctrl != null) ctrl.ClearScene();
            if (GUILayout.Button("В главное меню", buttonStyle)) SimBus.RaiseMenu();

            GUILayout.EndArea();
        }

        void VectorSpeedPanel()
        {
            vecR = new Rect(245, 15, 240, 140);
            GUILayout.BeginArea(vecR, panelStyle);
            GUILayout.Label("ПРОСЧЁТ ВЕКТОРОВ", headerStyle);
            float cur = ctrl != null ? ctrl.GetVectorSpeed() : 1f;
            GUILayout.Label("Скорость: x" + cur.ToString("0.00"), labelStyle);
            float next = GUILayout.HorizontalSlider(cur, 0.1f, 5f);
            next = Mathf.Round(next * 20f) / 20f;
            if (!Mathf.Approximately(next, cur) && ctrl != null) ctrl.SetVectorSpeed(next);

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("0.5x", buttonStyle) && ctrl != null) ctrl.SetVectorSpeed(0.5f);
            if (GUILayout.Button("1.0x", buttonStyle) && ctrl != null) ctrl.SetVectorSpeed(1.0f);
            if (GUILayout.Button("2.0x", buttonStyle) && ctrl != null) ctrl.SetVectorSpeed(2.0f);
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        void Right(float W, float H)
        {
            var s = SimBus.Selected;
            if (s == null) { rightR = Rect.zero; return; }

            float maxH = H - 220f;

            rightR = new Rect(W - 275, 15, 260, maxH);
            GUILayout.BeginArea(rightR, panelStyle);

            rightScroll = GUILayout.BeginScrollView(rightScroll);
            GUILayout.Label(s.Title.ToUpper(), headerStyle);
            GUILayout.Space(5);
            if (!string.IsNullOrEmpty(s.Info)) GUILayout.Label(s.Info, labelStyle);

            foreach (var p in s.Params)
            {
                if (p.IsBool)
                {
                    p.Set(GUILayout.Toggle(p.Get() > 0.5f, " " + p.Name, toggleStyle) ? 1f : 0f);
                }
                else if (p.Options != null)
                {
                    GUILayout.Label(p.Name, labelStyle);
                    p.Set(GUILayout.SelectionGrid((int)p.Get(), p.Options, 1, buttonStyle));
                }
                else
                {
                    GUILayout.Label(p.Name + ": " + p.Get().ToString("0.#"), labelStyle);
                    float v = GUILayout.HorizontalSlider(p.Get(), p.Min, p.Max);
                    if (p.Step > 0f) v = Mathf.Round(v / p.Step) * p.Step;
                    p.Set(v);
                }
            }
            GUILayout.Space(10);
            if (GUILayout.Button("Сбросить выделение", buttonStyle) && ctrl != null) ctrl.ClearSelection();
            if (GUILayout.Button("УДАЛИТЬ ОБЪЕКТ", buttonStyle)) SimBus.RaiseDelete();
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        void ScenesModal(float W, float H)
        {
            GUI.color = new Color(0f, 0f, 0f, 0.8f);
            GUI.DrawTexture(new Rect(0, 0, W, H), WhiteTex);
            GUI.color = Color.white;

            float mw = 450f, mh = 450f;
            modalR = new Rect((W - mw) * 0.5f, (H - mh) * 0.5f, mw, mh);

            GUI.Window(1001, modalR, id =>
            {
                var names = ctrl != null ? ctrl.GetSavedSceneNames() : System.Array.Empty<string>();

                GUILayout.Label("СОХРАНЁННЫЕ СЦЕНЫ", headerStyle);
                scenesScroll = GUILayout.BeginScrollView(scenesScroll, GUILayout.Height(180));
                if (names.Length == 0) GUILayout.Label("Нет сохранённых сцен.", labelStyle);
                else
                {
                    foreach (var n in names)
                    {
                        bool active = n == selectedScene;
                        if (GUILayout.Toggle(active, n, buttonStyle) && !active)
                        {
                            selectedScene = n;
                            renameInput = n;
                        }
                    }
                }
                GUILayout.EndScrollView();

                GUILayout.Space(10);
                GUILayout.Label("Имя сцены:", labelStyle);
                renameInput = GUILayout.TextField(renameInput, 40, fieldStyle);

                GUILayout.Space(10);
                GUILayout.BeginHorizontal();
                GUI.enabled = !string.IsNullOrEmpty(selectedScene) && ctrl != null;
                if (GUILayout.Button("Загрузить", buttonStyle, GUILayout.Height(35)))
                {
                    ctrl.LoadScene(selectedScene);
                    ModalOpen = false;
                }
                if (GUILayout.Button("Переименовать", buttonStyle, GUILayout.Height(35)))
                {
                    ctrl.RenameScene(selectedScene, renameInput);
                    selectedScene = renameInput.Trim();
                }
                if (GUILayout.Button("Удалить", buttonStyle, GUILayout.Height(35)))
                {
                    ctrl.DeleteScene(selectedScene);
                    var updated = ctrl.GetSavedSceneNames();
                    selectedScene = updated.Length > 0 ? updated[0] : "";
                    renameInput = selectedScene;
                }
                GUI.enabled = true;
                GUILayout.EndHorizontal();

                GUILayout.FlexibleSpace();
                if (GUILayout.Button("ЗАКРЫТЬ", buttonStyle, GUILayout.Height(35))) ModalOpen = false;
            }, "Управление сценами", windowStyle);
        }

        void Hud(float W, float H)
        {
            hudR = new Rect(W - 380, H - 180, 365, 165);
            GUI.Box(hudR, "", panelStyle);

            GUILayout.BeginArea(hudR);
            GUILayout.Label("СИСТЕМНАЯ ДИАГНОСТИКА", hudTitleStyle);
            GUILayout.Space(2);

            string stats1 = $"FPS: {SimBus.Fps:0} | CPU: {SimBus.CpuTime:0.0} ms | GPU: {SimBus.GpuTime:0.0} ms";
            string stats2 = $"Частиц: {SimBus.Particles} | Объектов: {SimBus.Objects}";

            GUILayout.Label(stats1, hudTextStyle);
            GUILayout.Label(stats2, hudTextStyle);

            GUILayout.Space(5);
            GUILayout.Label("УПРАВЛЕНИЕ", hudTitleStyle);
            GUILayout.Label("[Q/E] Вращение камеры | [Колесо] Зум / Высота Y", hudTextStyle);
            GUILayout.Label("[ЛКМ] Выбор / Перетаскивание | [ПКМ / Esc] Сброс", hudTextStyle);
            GUILayout.Label("[Space] Пауза | [X / Del] Удалить | [R] Сброс доз", hudTextStyle);

            GUILayout.EndArea();
        }
    }
}