using System;
using System.Collections.Generic;
using UnityEngine;

namespace RadSandbox
{
    public class Param
    {
        public string Name;
        public float Min, Max, Step;
        public string[] Options;
        public bool IsBool;
        public Func<float> Get;
        public Action<float> Set;
    }

    public interface IEditable
    {
        string Title { get; }
        string Info { get; }
        Vector3 Position { get; set; }
        List<Param> Params { get; }
    }

    public interface IInteractor
    {
        bool Interact(RadiationSim sim, int i, Vector3 from);
    }

    public class RadiationSim
    {
        public const int Max = 4000;
        public readonly Vector3[] Pos = new Vector3[Max], Vel = new Vector3[Max], Org = new Vector3[Max];
        public readonly float[] Life = new float[Max], Weight = new float[Max];
        public readonly List<Emitter> Emitters = new List<Emitter>();
        public readonly List<IInteractor> Interactors = new List<IInteractor>();
        public bool Paused;
        public float TimeScale = 1f;
        public float VectorSpeed = 1f;
        public float Dt;
        public int Alive;
        int head;

        public void Emit(Vector3 org, Vector3 dir, float speed, float life)
        {
            int i = head; head = (head + 1) % Max;
            Pos[i] = Org[i] = org; Vel[i] = dir * speed; Life[i] = life; Weight[i] = 1f;
        }

        public float Intensity(int i) { return Weight[i] / (1f + (Pos[i] - Org[i]).sqrMagnitude / 16f); }

        public void Step(float dt)
        {
            if (Paused) return;
            float vecDt = dt * TimeScale * VectorSpeed;
            Dt = vecDt;
            for (int e = 0; e < Emitters.Count; e++) Emitters[e].Step(this, vecDt);
            int alive = 0;
            for (int i = 0; i < Max; i++)
            {
                if (Life[i] <= 0f) continue;
                Life[i] -= vecDt;
                Vector3 from = Pos[i];
                Pos[i] += Vel[i] * vecDt;
                for (int k = 0; k < Interactors.Count; k++)
                    if (Interactors[k].Interact(this, i, from)) break;
                if (Pos[i].y < 0f || Weight[i] < 0.03f) Life[i] = 0f;
                if (Life[i] > 0f) alive++;
            }
            Alive = alive;
        }

        public void Clear() { Array.Clear(Life, 0, Max); Alive = 0; }
    }

    public static class SimBus
    {
        public static event Action OnStart, OnExit, OnMenu, OnRestart, OnResetDoses, OnDelete;
        public static event Action<string> OnSpawn;
        public static event Action<bool> OnPause;
        public static event Action<float> OnSpeed;

        public static int State;
        public static IEditable Selected;
        public static float Fps;
        public static float CpuTime;
        public static float GpuTime;
        public static int Particles, Objects;
        public static bool PausedState;
        public static float SpeedState = 1f;
        public static List<string> SavedSceneNames = new List<string>();

        public static string[] TemplateNames = {
            "1. Затухание в преграде",
            "2. Отражение и магнит",
            "3. Вторичная эмиссия"
        };

        public static void RaiseStart() { if (OnStart != null) OnStart(); }
        public static void RaiseExit() { if (OnExit != null) OnExit(); }
        public static void RaiseMenu() { if (OnMenu != null) OnMenu(); }
        public static void RaiseRestart() { if (OnRestart != null) OnRestart(); }
        public static void RaiseResetDoses() { if (OnResetDoses != null) OnResetDoses(); }
        public static void RaiseDelete() { if (OnDelete != null) OnDelete(); }
        public static void RaiseSpawn(string t) { if (OnSpawn != null) OnSpawn(t); }
        public static void RaisePause(bool p) { if (OnPause != null) OnPause(p); }
        public static void RaiseSpeed(float s) { if (OnSpeed != null) OnSpeed(s); }
    }
}