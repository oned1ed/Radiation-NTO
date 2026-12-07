using System.Collections.Generic;
using UnityEngine;

namespace RadSandbox
{
    public class Emitter : IEditable
    {
        public Vector3 Position { get; set; }
        public Vector3 OriginOffset = Vector3.up * 0.6f;
        public float Yaw, Rate = 400f, Speed = 8f, Life = 4f, Angle = 25f;
        public bool On = true;
        public int Mode;
        float acc;
        public string Title { get { return "Излучатель"; } }
        public string Info { get { return ""; } }
        public List<Param> Params { get; private set; }
        public Vector3 Origin { get { return Position + OriginOffset; } }

        public Emitter(Vector3 pos)
        {
            Position = pos;
            Params = new List<Param>
            {
                new Param { Name = "Включён", IsBool = true, Get = () => On ? 1f : 0f, Set = v => On = v > 0.5f },
                new Param { Name = "Режим", Options = new[] { "Конус", "Всенаправленный", "Луч" }, Get = () => Mode, Set = v => Mode = (int)v },
                new Param { Name = "Частиц в секунду", Min = 20, Max = 1500, Step = 10, Get = () => Rate, Set = v => Rate = v },
                new Param { Name = "Скорость", Min = 1, Max = 20, Step = 1, Get = () => Speed, Set = v => Speed = v },
                new Param { Name = "Время жизни", Min = 1, Max = 10, Step = 0.5f, Get = () => Life, Set = v => Life = v },
                new Param { Name = "Угол конуса", Min = 5, Max = 80, Step = 1, Get = () => Angle, Set = v => Angle = v },
                new Param { Name = "Поворот", Min = 0, Max = 360, Step = 5, Get = () => Yaw, Set = v => Yaw = v },
            };
        }

        public void Step(RadiationSim s, float dt)
        {
            if (!On) return;
            acc += Rate * dt;
            while (acc >= 1f) { acc -= 1f; Spawn(s); }
        }

        void Spawn(RadiationSim s)
        {
            Vector3 d;
            if (Mode == 1) d = Random.onUnitSphere;
            else
            {
                float ang = (Mode == 2 ? 0.5f : Angle) * Mathf.Deg2Rad;
                float ct = 1f - Random.value * (1f - Mathf.Cos(ang));
                float st = Mathf.Sqrt(1f - ct * ct), ph = Random.value * 6.2832f;
                d = Quaternion.Euler(0f, Yaw, 0f) * new Vector3(st * Mathf.Cos(ph), st * Mathf.Sin(ph), ct);
            }
            s.Emit(Origin, d, Speed * (0.8f + 0.4f * Random.value), Life * (0.6f + 0.8f * Random.value));
        }
    }

    public class Mirror : IEditable, IInteractor
    {
        public Vector3 Position { get; set; }
        public Vector3 CenterOffset = Vector3.zero;
        public float Angle = 135f, Width = 6f, Height = 2f;
        public string Title { get { return "Зеркало"; } }
        public string Info { get { return "Отражает с лицевой стороны"; } }
        public List<Param> Params { get; private set; }

        public Mirror(Vector3 pos)
        {
            Position = pos;
            Params = new List<Param>
            {
                new Param { Name = "Угол", Min = 0, Max = 360, Step = 5, Get = () => Angle, Set = v => Angle = v },
            };
        }

        public bool Interact(RadiationSim sim, int i, Vector3 from)
        {
            Vector3 C = Position + CenterOffset;
            Vector3 nf = Quaternion.Euler(0, Angle, 0) * Vector3.forward;
            Vector3 u = Quaternion.Euler(0, Angle, 0) * Vector3.right;

            float sa = Vector3.Dot(from - C, nf);
            float sb = Vector3.Dot(sim.Pos[i] - C, nf);

            if (sa * sb >= 0f) return false;

            Vector3 hit = Vector3.Lerp(from, sim.Pos[i], sa / (sa - sb));

            if (Mathf.Abs(Vector3.Dot(hit - C, u)) >= Width * 0.5f) return false;
            if (Mathf.Abs(hit.y - C.y) >= Height * 0.5f) return false;

            if (sa > 0f) return false;

            sim.Vel[i] = Vector3.Reflect(sim.Vel[i], nf);
            sim.Pos[i] = hit + nf * 0.01f;
            return false;
        }
    }

    public class Dosimeter : IEditable, IInteractor
    {
        public Vector3 Position { get; set; }
        public Vector3 BaseCenterOffset = Vector3.up * 0.5f;
        public float ModelMinY = 0f;
        public float BaseRadius = 0.5f;
        public float ScaleMultiplier = 1f;
        public float Limit = 15f, Dose;

        public string Title { get { return "Дозиметр"; } }
        public string Info { get { return "Доза: " + Dose.ToString("0.0"); } }
        public List<Param> Params { get; private set; }

        public Vector3 Center
        {
            get
            {
                return Position + new Vector3(BaseCenterOffset.x * ScaleMultiplier, (BaseCenterOffset.y - ModelMinY) * ScaleMultiplier, BaseCenterOffset.z * ScaleMultiplier);
            }
        }
        public float Radius { get { return BaseRadius * ScaleMultiplier; } }
        public float Fill { get { return Mathf.Clamp01(Dose / Mathf.Max(Limit, 0.01f)); } }

        public Dosimeter(Vector3 pos)
        {
            Position = pos;
            Params = new List<Param>
            {
                new Param { Name = "Размер", Min = 0.5f, Max = 2f, Step = 0.1f, Get = () => ScaleMultiplier, Set = v => ScaleMultiplier = v },
                new Param { Name = "Предел дозы", Min = 1, Max = 100, Step = 1, Get = () => Limit, Set = v => Limit = v },
            };
        }

        public bool Interact(RadiationSim sim, int i, Vector3 from)
        {
            if ((sim.Pos[i] - Center).sqrMagnitude < Radius * Radius)
                Dose += sim.Intensity(i) * sim.Dt;
            return false;
        }
    }
}