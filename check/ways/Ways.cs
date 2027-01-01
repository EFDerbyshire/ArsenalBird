// Flies src/Paths.cs without the game: every drone out of its bay, and back to its arm while she turns, climbs and banks. Writes the ways as lines for ways.py.
using System; using System.IO; using System.Linq; using UnityEngine; using ArsenalBirdTest;
static class Ways
{
    static void Main(string[] a)
    {
        var bays = File.ReadAllLines(a[0]).Where(l => l != "" && l[0] != '#').Select(l => l.Split(';')).Select(l => new Vector3(float.Parse(l[2]), float.Parse(l[3]), float.Parse(l[4]))).ToArray();
        const float dt = 0.02f; const float rests = 4.3f - 0.6f, below = 2f; // Bays.cs: Rack less a belly, Below
        using var o = new StreamWriter(a[1]);
        foreach (var turn in new[] { 0f, 1f, -1f }) foreach (var climb in new[] { 0f, 15f, -15f })
        for (var b = 0; b < bays.Length; b++)
        {
            string name = $"{turn};{climb};{b}";
            float V = float.Parse(a[2]), w = turn * 9.81f * 0.356f / V /* 19.6 degrees of bank, the most at which one goes or comes */, bank = MathF.Atan(V * w / 9.81f) * Mathf.Rad2Deg, pitch = -Mathf.Atan2(climb, V) * Mathf.Rad2Deg * 0.6f;
            Vector3 ship = default; Quaternion R(float t) => Quaternion.Euler(pitch, w * Mathf.Rad2Deg * t, -bank);
            Vector3 Vel(float t) => Quaternion.Euler(0, w * Mathf.Rad2Deg * t, 0) * Vector3.forward * V + Vector3.up * climb;
            Vector3 Moves(float t, Vector3 at) => Vel(t) + Vector3.Cross(Vector3.up * w, at - ship);
            // out: from the rack, upside down
            var hold = bays[b] + new Vector3(0, rests, 0);
            Vector3 p = R(0) * hold, v0 = Moves(0, p), ahead = R(0) * Vector3.forward, vel = v0;
            for (var t = 0f; t < 12.5f; t += dt)
            {
                if (t < Paths.Leaves) { var d = Paths.Drop(t) + Paths.Fan(b, bays[b].x < 0, t); ahead = R(t) * Vector3.forward; vel = Moves(t, p) + R(t) * d; }
                p += vel * dt; ship += Vel(t) * dt;
                var q = Quaternion.Inverse(R(t + dt)) * (p - ship);
                if ((int)(t / dt) % 5 == 0) o.WriteLine($"out;{name};{t:0.00};{q.x:0.00};{q.y:0.00};{q.z:0.00};{Paths.Over(t):0}");
            }
            // back
            var row = b % 20; hold = bays[b] + new Vector3(0, -below, 0); ship = default;
            p = R(0) * (hold + Paths.Station(row) + new Vector3(b % 2 == 0 ? 150 : -150, 60, -150)); var s = new Vector3(20, -10, b % 3 == 0 ? 50 : -15); float held = 0, caught = -1, most = 0; var lane = false; Vector3 last = s;
            for (var t = 0f; t < 180f; t += dt)
            {
                var off = Quaternion.Inverse(R(t)) * (p - ship) - hold; var was = s; var ready = t > 70f || off.z < -60f;
                s = Paths.Step(off, s, row, ready, ref lane, a.Length > 3 ? 0f : 1f, dt); most = MathF.Max(most, (s - was).magnitude / dt);
                p += (Moves(t, p) + R(t) * s) * dt; ship += Vel(t) * dt;
                if ((int)(t / dt) % 5 == 0) o.WriteLine($"in;{name};{t:0.00};{off.x + hold.x:0.00};{off.y + hold.y:0.00};{off.z + hold.z:0.00};{Paths.Turned(off.z):0}");
                held = off.magnitude < Paths.Window ? held + dt : 0; if (held > (a.Length > 3 ? 0.25f : 0f)) { caught = t; break; }
            }
            o.WriteLine($"caught;{name};{caught:0.0};{most:0.0};0;0;0");
        }
    }
}
