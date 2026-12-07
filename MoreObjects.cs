using System.Collections.Generic;
using UnityEngine;

namespace RadSandbox
{
    public static class Geo
    {
        public static bool Slab(Vector3 center, float yaw, Vector3 half, Vector3 from, Vector3 to, out float t0, out float t1)
        {
            Quaternion inv = Quaternion.Inverse(Quaternion.Euler(0f, yaw, 0f));
            Vector3 a = inv * (from - center), d = inv * (to - center) - a;
            t0 = 0f; t1 = 1f;
            for (int k = 0; k < 3; k++)
            {
                float o = a[k], dd = d[k], hh = half[k];
                if (Mathf.Abs(dd) < 1e-6f) { if (Mathf.Abs(o) > hh) return false; continue; }
                float ta = (-hh - o) / dd, tb = (hh - o) / dd;
                if (ta > tb) { float s = ta; ta = tb; tb = s; }
                t0 = Mathf.Max(t0, ta); t1 = Mathf.Min(t1, tb);
                if (t0 >= t1) return false;
            }
            return true;
        }
    }

    public class Wall : IEditable, IInteractor
    {
        public Vector3 Position { get; set; }
        public Vector3 CenterOffset = Vector3.up * 1f;
        public float Width = 1.8f, Height = 2f, Thickness = 0.6f, Yaw;
        public string Title { get { return "Глухая преграда"; } }
        public string Info { get { return "Блокирует поток"; } }
        public List<Param> Params { get; private set; }
        public Vector3 Center { get { return Position + CenterOffset; } }

        public Wall(Vector3 pos)
        {
            Position = pos;
            Params = new List<Param>
            {
                new Param { Name = "Поворот, °", Min = 0, Max = 360, Step = 5, Get = () => Yaw, Set = v => Yaw = v },
            };
        }

        public bool Interact(RadiationSim sim, int i, Vector3 from)
        {
            float t0, t1;
            if (!Geo.Slab(Center, Yaw, new Vector3(Width, Height, Thickness) * 0.5f, from, sim.Pos[i], out t0, out t1)) return false;
            sim.Life[i] = 0f;
            return true;
        }
    }

    public class Moderator : IEditable, IInteractor
    {
        public Vector3 Position { get; set; }
        public Vector3 CenterOffset = Vector3.up * 0.6f;

        public float BaseRadius = 0.3f;
        public float RadiusMultiplier = 1f;
        public float Drag = 1.5f;

        public float Radius => BaseRadius * RadiusMultiplier;

        public string Title { get { return "Замедлитель"; } }
        public string Info { get { return "Радиус: " + (BaseRadius * RadiusMultiplier).ToString("0.00") + " | Замедление: " + ((1f - Mathf.Exp(-Drag)) * 100f).ToString("0") + "%/с"; } }
        public List<Param> Params { get; private set; }
        public Vector3 Center { get { return Position + CenterOffset; } }

        public Moderator(Vector3 pos)
        {
            Position = pos;
            Params = new List<Param>
            {
                new Param { Name = "Радиус действия", Min = 1, Max = 10, Step = 0.1f, Get = () => RadiusMultiplier, Set = v => RadiusMultiplier = v },
                new Param { Name = "Замедление", Min = 0.1f, Max = 5, Step = 0.1f, Get = () => Drag, Set = v => Drag = v },
            };
        }

        public bool Interact(RadiationSim sim, int i, Vector3 from)
        {
            float R = Radius;
            if ((sim.Pos[i] - Center).sqrMagnitude < R * R)
                sim.Vel[i] *= Mathf.Exp(-Drag * sim.Dt);
            return false;
        }
    }

    public class CriticalSource : IEditable, IInteractor
    {
        public Vector3 Position { get; set; }
        public Vector3 CenterOffset = Vector3.up * 0.6f;
        public float Radius = 0.25f, Height = 1.2f;
        public float Limit = 10f, Dose;
        public readonly Emitter Inner;
        public bool Active { get { return Inner.On; } }
        public float Fill { get { return Mathf.Clamp01(Dose / Mathf.Max(Limit, 0.01f)); } }
        public string Title { get { return "Графитовый стержень"; } }
        public string Info { get { return "Доза: " + Dose.ToString("0.0") + " / " + Limit.ToString("0") + (Active ? " — излучает" : ""); } }
        public List<Param> Params { get; private set; }
        public Vector3 Center { get { return Position + CenterOffset; } }

        public CriticalSource(Vector3 pos)
        {
            Position = pos;
            Inner = new Emitter(pos) { Mode = 1, On = false, Speed = 5f, Life = 3f, Rate = 200f };
            Params = new List<Param>
            {
                new Param { Name = "Критическая доза", Min = 1, Max = 100, Step = 1, Get = () => Limit, Set = v => Limit = v },
                new Param { Name = "Интенсивность", Min = 20, Max = 600, Step = 10, Get = () => Inner.Rate, Set = v => Inner.Rate = v },
            };
        }

        public void Reset() { Dose = 0f; Inner.On = false; }

        public bool Interact(RadiationSim sim, int i, Vector3 from)
        {
            Vector3 p = sim.Pos[i];
            float dy = p.y - Center.y;
            if (Mathf.Abs(dy) <= Height * 0.5f && new Vector2(p.x - Center.x, p.z - Center.z).sqrMagnitude < Radius * Radius)
            {
                Dose += sim.Intensity(i) * sim.Dt;
                if (Dose >= Limit) Inner.On = true;
            }
            return false;
        }
    }
}