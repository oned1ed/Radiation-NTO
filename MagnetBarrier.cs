using System.Collections.Generic;
using UnityEngine;

namespace RadSandbox
{
    public class Magnet : IEditable, IInteractor
    {
        public Vector3 Position { get; set; }
        public Vector3 CenterOffset = Vector3.up * 0.6f;

        public bool On = true;
        public float Strength = 2.5f;
        public float BaseRadius = 3f;
        public float RangeMultiplier = 3f;
        const float ChargeToMass = 0.5f;

        public float Radius => BaseRadius * RangeMultiplier;

        public string Title { get { return "Магнит"; } }
        public string Info { get { return "Дальность: " + (BaseRadius * RangeMultiplier).ToString("0.00"); } }
        public List<Param> Params { get; private set; }
        public Vector3 Center { get { return Position + CenterOffset; } }

        public Magnet(Vector3 pos, bool on)
        {
            Position = pos; On = on;
            Params = new List<Param>
            {
                new Param { Name = "Включён", IsBool = true, Get = () => On ? 1f : 0f, Set = v => On = v > 0.5f },
                new Param { Name = "Сила поля B", Min = -10, Max = 10, Step = 0.5f, Get = () => Strength, Set = v => Strength = v },
                new Param { Name = "Дальность (× размера)", Min = 1, Max = 10, Step = 0.5f, Get = () => RangeMultiplier, Set = v => RangeMultiplier = v },
            };
        }

        public bool Interact(RadiationSim sim, int i, Vector3 from)
        {
            if (!On) return false;
            float R = Radius;
            float r2 = (sim.Pos[i] - Center).sqrMagnitude, R2 = R * R;
            if (r2 >= R2) return false;
            float falloff = 1f - r2 / R2;
            float ang = ChargeToMass * Strength * falloff * sim.Dt;
            sim.Vel[i] = Quaternion.AngleAxis(ang * Mathf.Rad2Deg, Vector3.up) * sim.Vel[i];
            return false;
        }
    }

    public class Barrier : IEditable, IInteractor
    {
        public Vector3 Position { get; set; }
        public Vector3 CenterOffset = Vector3.up * 1f;
        public float Width = 1.8f, Height = 2f, Thickness = 0.6f, Density = 2f, Yaw;
        public string Title { get { return "Преграда"; } }
        public string Info { get { return "Пропускание: " + (Mathf.Exp(-Density * Thickness) * 100f).ToString("0") + "%"; } }
        public List<Param> Params { get; private set; }
        public Vector3 Center { get { return Position + CenterOffset; } }

        public Barrier(Vector3 pos, float thickness)
        {
            Position = pos; Thickness = thickness;
            Params = new List<Param>
            {
                new Param { Name = "Плотность", Min = 0.1f, Max = 20, Step = 0.1f, Get = () => Density, Set = v => Density = v },
                new Param { Name = "Поворот, °", Min = 0, Max = 360, Step = 5, Get = () => Yaw, Set = v => Yaw = v },
            };
        }

        public bool Interact(RadiationSim sim, int i, Vector3 from)
        {
            Quaternion inv = Quaternion.Inverse(Quaternion.Euler(0f, Yaw, 0f));
            Vector3 a = inv * (from - Center), b = inv * (sim.Pos[i] - Center), d = b - a;
            Vector3 h = new Vector3(Width, Height, Thickness) * 0.5f;
            float t0 = 0f, t1 = 1f;
            for (int k = 0; k < 3; k++)
            {
                float o = a[k], dd = d[k], hh = h[k];
                if (Mathf.Abs(dd) < 1e-6f) { if (Mathf.Abs(o) > hh) return false; continue; }
                float ta = (-hh - o) / dd, tb = (hh - o) / dd;
                if (ta > tb) { float s = ta; ta = tb; tb = s; }
                t0 = Mathf.Max(t0, ta); t1 = Mathf.Min(t1, tb);
                if (t0 >= t1) return false;
            }
            sim.Weight[i] *= Mathf.Exp(-Density * (t1 - t0) * d.magnitude);
            return false;
        }
    }
}