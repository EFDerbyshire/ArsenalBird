// All eighty come home at once, from everywhere round her, while she flies straight, turns or climbs: Paths.Join and Paths.Step with a drone that answers late and slows down badly, and with the bays' rules (Carrier.MayLineUp).
using System; using System.IO; using System.Linq; using UnityEngine; using ArsenalBirdTest;
static class Home
{
    class D { public int b; public Vector3 p, v, s; public bool last, done, lane; public float held, busy, led, flip; }
    // Room between two that are in line, both lying as she does: along the axis on which they are furthest apart. Open wings, 0.1 m to spare.
    static float Clear(D a, D b, Vector3[] bays, Quaternion R, Vector3 ship, float arm)
    {
        var I = Quaternion.Inverse(R); Vector3 p = I * (a.p - ship), q = I * (b.p - ship); (float, float) Ext(D d, Vector3 at) { var o = Paths.Turned(at.z - bays[d.b].z) / 57.3f; float c = MathF.Abs(MathF.Cos(o)), s = MathF.Abs(MathF.Sin(o)); return (c * 3.4f + s * .95f, s * 3.4f + c * .95f); }
        var (aw, ah) = Ext(a, p); var (bw, bh) = Ext(b, q); return MathF.Max(MathF.Abs(p.x - q.x) - aw - bw, MathF.Max(MathF.Abs(p.y - q.y) - ah - bh, MathF.Abs(p.z - q.z) - 9.2f));
    }
    static float Mid(System.Collections.Generic.IEnumerable<float> v) { var q = v.OrderBy(x => x).ToArray(); return q[q.Length / 2]; }
    // Who is let go when, by the rule of Carrier.MayDrop, 50 pictures a second.
    static float[] Ripple(Vector3[] bays)
    {
        int n = bays.Length, gone = 0; var went = Enumerable.Repeat(-99f, n).ToArray(); var next = 0f;
        for (var t = 0f; gone < n; t += .02f) for (var b = n - 1; b >= 0; b--)
        {
            if (went[b] >= 0 || t < next || Enumerable.Range(0, n).Any(c => c != b && went[c] >= 0 && t < went[c] + (MathF.Abs(bays[b].x - bays[c].x) < Paths.Width ? Paths.Beside : b / 20 == c / 20 ? Paths.Group : 0))) continue;
            went[b] = t; next = t + Paths.Each; gone++;
        }
        return went;
    }
    static void Main(string[] a)
    {
        var bays = File.ReadAllLines(a[0]).Where(l => l != "" && l[0] != '#').Select(l => l.Split(';')).Select(l => new Vector3(float.Parse(l[2]), float.Parse(l[3]), float.Parse(l[4]))).ToArray();
        const float dt = 0.04f, arm = 2f; var rough = float.Parse(Environment.GetEnvironmentVariable("ROUGH") ?? "1"); var bad = 0;
        var all = new[] { (0f, 0f, 154f, 0f), (12f, 0f, 154f, 0f), (-19f, 10f, 154f, 0f), (0f, 0f, 174f, 0f), (0f, -15f, 130f, 0f), (0f, 0f, 154f, 18f), (8f, 5f, 110f, 10f), (0f, 0f, 110f, 0f), (0f, 0f, 150f, -1f), (0f, 0f, 154f, -2f), (0f, 0f, 154f, -3f) }; // degrees of bank, m/s up, m/s, degrees she sways to each side
        // ---- all eighty fired at once, and on into their places beside her, first straight, then in a turn to each side: the room between any two from when their wings are open
        if (a.Length < 2 || a[1] is "0" or "E") foreach (var V in Environment.GetEnvironmentVariable("V1") is { } v1 ? new[] { new[] { 110f, 154f, 267f }[int.Parse(v1)] } : new[] { 110f, 154f, 267f })
        {
            var went = Ripple(bays); var ds = bays.Select((_, b) => new D { b = b, p = bays[b], v = Vector3.forward * V }).ToArray(); Vector3 ship = default; float turned = 0, near = 999, last = 0, off = 0; string told = "", who = "";
            for (var t = 0f; t < 900; t += dt)
            {
                float w = t < 400 ? 0 : t < 650 ? 9.81f * MathF.Tan(25 / 57.3f) / V : -9.81f * MathF.Tan(25 / 57.3f) / V; turned += w * 57.3f * dt; var L = Quaternion.Euler(0, turned, 0); var vel = L * Vector3.forward * V; ship += vel * dt; off = 0;
                void Room(D d) { foreach (var o in ds) if (o != d && t - went[o.b] >= Paths.Shown) { var q = Quaternion.Inverse(L) * (o.p - d.p); var g = MathF.Max(MathF.Abs(q.x) - 6.8f, MathF.Max(MathF.Abs(q.y) - 4f, MathF.Abs(q.z) - 9.2f)); if (g < near) { near = g; who = $"{d.b + 1} & {o.b + 1} at {t:0} s"; } } }
                foreach (var d in ds)
                {
                    var age = t - went[d.b]; if (age < 0) { d.p = ship + L * bays[d.b]; continue; }
                    if (age < Paths.Leaves) { d.v = vel + L * (Paths.Drop(age) + Paths.Fan(d.b, bays[d.b].x < 0, age)); d.p += d.v * dt; off = 999; if (age < Paths.Shown) continue; Room(d); continue; }
                    var place = Wedge.Under(d.b + 1); var rel = ship + L * place - d.p; var want = rel.magnitude > 3000 ? Wedge.Meet(d.v.magnitude, rel, vel, out var s).normalized * s : Wedge.Keep(rel, vel, place, w);
                    if (rel.magnitude > 60) foreach (var o in ds) if (o != d && t - went[o.b] > Paths.Shown) want += Paths.Push(d.p - o.p, d.v - o.v); var acc = (want - d.v) / 2.5f; var dir = d.v.normalized; var has = d.v.magnitude; var f = Vector3.Dot(acc, dir);
                    d.v += (dir * Mathf.Clamp(f, -1.2f * MathF.Max(1, has * has / 16900), 4.2f * (1 - has * has / 82944)) + Vector3.ClampMagnitude(acc - dir * f, 25)) * dt; d.p += d.v * dt; off = MathF.Max(off, rel.magnitude);
                    Room(d);
                    var q = Quaternion.Inverse(L) * (d.p - ship); if (Mathf.Abs(q.x) < 560 && q.y > -60) told = " ONE ROSE INTO HER";
                }
                if (off > 100) last = t; if ((int)(t / dt) is 10000 or 16250 or 22499) Console.Write($"{t:0} s: furthest from its place {off:0} m, ");
            }
            Console.WriteLine($"escorts at {V}: all gone in {went.Max():0.0} s, least room {near:0.0} m ({who}){told}");
        }
        // ---- no round for one of their own: ahead, beside, behind, flying into the line of fire, out of it, beyond reach
        foreach (var (there, goes, holds) in new[] { (new Vector3(5, 0, 400), default(Vector3), true), (new Vector3(60, 0, 400), default, false), (new Vector3(0, 0, -50), default, false), (new Vector3(80, 0, 400), new Vector3(-200, 0, 0), true), (new Vector3(5, 0, 800), new Vector3(200, 0, 0), false), (new Vector3(0, 0, 4000), default, false) })
            if (Paths.InTheWay(there, goes, Vector3.forward, 1000, 2000) != holds) { bad++; Console.WriteLine($"WRONG: in the way at {there.x:0}, {there.z:0}"); }
        // ---- forty or eighty let go at once to hunt the same target: the game's pilot turns each straight for it, Pilots.cs keeps them apart
        if (a.Length < 2 || a[1] is "0" or "H") foreach (var many in new[] { 40, 80 }) foreach (var at in new[] { new Vector3(-9000, -5000, 15000), new Vector3(12000, -3000, 2000), new Vector3(2000, -6000, -9000), new Vector3(0, -3000, 30000) }) foreach (var apart in new[] { false, true })
        {
            var went = Ripple(bays); var ds = bays.Take(many).Select((_, b) => new D { b = b, p = bays[b] }).ToArray(); Vector3 ship = default, vel = Vector3.forward * 154; var near = 999f; var hit = new System.Collections.Generic.HashSet<int>(); var push = new Vector3[many]; var first = "";
            for (var n = 0; n * dt < 90; n++)
            {
                var t = n * dt; ship += vel * dt;
                foreach (var d in ds)
                {
                    var age = t - went[d.b]; if (age < 0) { d.p = ship + bays[d.b]; d.v = vel; continue; }
                    if (age < Paths.Leaves) { d.v = vel + Paths.Drop(age) + Paths.Fan(d.b, bays[d.b].x < 0, age); d.p += d.v * dt; continue; }
                    if ((n + d.b) % 3 == 0) { push[d.b] = default; if (apart) foreach (var o in ds) if (o != d && t - went[o.b] > Paths.Shown) push[d.b] += Paths.Push(d.p - o.p, d.v - o.v); }
                    if ((at - d.p).magnitude < 2500) { d.p += d.v * dt; d.done = true; continue; } // by then it has fired and breaks away
                    var has = d.v.magnitude; var dir = d.v / has; var want = ((at - d.p).normalized * MathF.Max(has, 100) + push[d.b] * Paths.Fights).normalized * 240; var acc = (want - d.v) / 2.5f; var f = Vector3.Dot(acc, dir);
                    d.v += (dir * Mathf.Clamp(f, -1.2f * MathF.Max(1, has * has / 16900), 4.2f * (1 - has * has / 82944)) + Vector3.ClampMagnitude(acc - dir * f, 40)) * dt; d.p += d.v * dt;
                }
                foreach (var d in ds) foreach (var o in ds) if (d.b < o.b && !d.done && !o.done && t - went[d.b] > Paths.Leaves && t - went[o.b] > Paths.Leaves) { var r = (d.p - o.p).magnitude; near = MathF.Min(near, r); if (r < 9) { if (first == "") first = $"{d.b + 1} & {o.b + 1} at {t:0.0} s, {(at - d.p).magnitude:0} m off"; hit.Add(d.b); hit.Add(o.b); } }
            }
            Console.WriteLine($"{many} hunt at ({at.x:0}, {at.y:0}, {at.z:0}), {(apart ? "kept apart" : "as the game flies them")}: closest {near:0.0} m, {hit.Count} touched {first}"); if (apart && hit.Count > 0) bad++;
        }
        if (a.Length < 2 || a[1] is not ("E" or "H")) foreach (var (lean, climb, goal, sway) in a.Length > 1 ? new[] { all[int.Parse(a[1])] } : all) foreach (var seed in new[] { 1, 2 })
        {
            // The first time from all round; the second from beside her, where they escort her at 520 knots, and she slows down for them.
            var V = seed == 1 ? goal : 267f; var rnd = new Random(seed); float turned = 0, bank = lean, pitch = -Mathf.Atan2(climb, V) * 57.3f * 0.6f; Vector3 ship = default, spin = default, velocity = default; var calm = 0f; float high = -99, aside = 0;
            var ds = bays.Select((_, b) => { var q = Quaternion.Euler(0, 360 * (float)rnd.NextDouble(), 0) * Vector3.forward; return new D { b = b, p = q * (2500 + 9000 * (float)rnd.NextDouble()) + Vector3.up * (-900 + 45 * (b % 40)), v = Quaternion.Euler(0, 90, 0) * q * 155 }; }).ToArray();
            Vector3 Others(D d) { Vector3 push = default; foreach (var o in ds) if (o != d && !o.done) push += Paths.Push(d.p - o.p, d.v - o.v, d.last); return push; }
            if (seed == 2) foreach (var d in ds) { d.p = Wedge.Under(d.b + 1); d.v = Vector3.forward * V; }
            float t = 0, nearest = 999, closest = 999, room = 999; string who = "", tight = "", whose = ""; var gap = 99f; int most = 0;
            for (; t < 700 && ds.Any(d => !d.done); t += dt)
            {
                var full = Environment.GetEnvironmentVariable("CALM"); var was = V; var odd = t % 24 < 12; V = Mathf.MoveTowards(V, sway == -1 ? odd ? 132 : 172 : goal, (sway == -1 && t > 60 ? 4 : 2) * dt); // -1: full throttle and none in turn; -2: thrown from one side to the other; -3: the roughest air
                // She sways once in 50 s, and the bays only learn how she turns a little late (Carrier.Spin).
                var wasBank = bank; bank = sway == -1 ? 0 : sway == -3 ? rough * (1.2f * MathF.Sin(t * .9f) + .35f * MathF.Sin(t * 2.1f)) : sway == -2 ? Mathf.MoveTowards(bank, t is < 60 or > 160 ? 0 : t % 20 < 10 ? 30 : -30, 6 * dt) : lean + sway * MathF.Sin(t * 0.1257f); var w = 9.81f * MathF.Tan(bank / 57.3f) / V; turned += w * 57.3f * dt;
                float wasPitch = pitch; if (sway == -3) pitch = rough * .35f * MathF.Sin(t * .8f);
                Quaternion R = Quaternion.Euler(pitch, turned, -bank), L = Quaternion.Euler(0, turned, 0); var known = velocity; var vel = L * Vector3.forward * V + Vector3.up * climb; if (t == 0) known = vel; velocity = vel; // the drones know it a moment late
                var steady = MathF.Abs(bank) < 20 && spin.magnitude < .06f; calm = full != null ? float.Parse(full) : Mathf.MoveTowards(calm, steady ? 1 : 0, (steady ? .5f : 4) * dt);
                spin = Vector3.Lerp(spin, Vector3.up * w - R * Vector3.forward * ((bank - wasBank) / dt / 57.3f) + R * Vector3.right * ((pitch - wasPitch) / dt / 57.3f), 5 * dt); Vector3 Moves(Vector3 at) => known + Vector3.Cross(spin, at - ship);
                foreach (var d in ds.Where(d => !d.done))
                {
                    int row = d.b % 20; var hold = bays[d.b] + new Vector3(0, -arm, 0);
                    if (!d.last)
                    {
                        var off = Quaternion.Inverse(L) * (d.p - ship) - hold; var hers = Quaternion.Inverse(L) * Moves(ship + L * (hold + Paths.Station(row))); var rel = Quaternion.Inverse(L) * d.v - hers;
                        var free = V <= Paths.Catching && MathF.Abs(bank) < 20 && !ds.Any(o => o != d && false); // (none is let go meanwhile)
                        if ((Paths.Station(row) - off).magnitude < Paths.Close && rel.magnitude < Paths.Slow && free) { d.last = true; d.led = t; d.s = Quaternion.Inverse(R) * (d.v - Moves(d.p)); }
                        else
                        {
                            var way = Paths.Join(off, hold.x, row, hers); var I = Quaternion.Inverse(R); way.y = Paths.Clear(I * (d.p - ship), I * (d.v - Moves(d.p)), way.y - hers.y) + hers.y; var want = L * way + Others(d); var acc = (want - d.v) / 2.5f; var dir = d.v.normalized; var f = Vector3.Dot(acc, dir); var side = Vector3.ClampMagnitude(acc - dir * f, 25);
                            /* as the game's drones do at 10,000 ft, worked out with drone-aircraft/.../flight.py: 288 m/s at most, slowing down harder the faster */ var has = d.v.magnitude; d.v += (dir * Mathf.Clamp(f, -1.2f * MathF.Max(1, has * has / 16900), 4.2f * (1 - has * has / 82944)) + side) * dt; if (d.v.magnitude < 80) d.v = d.v.normalized * 80;
                        }
                    }
                    if (d.last)
                    {
                        var off = Quaternion.Inverse(R) * (d.p - ship) - hold; d.s = Paths.Step(off, d.s, row, true, ref d.lane, calm, dt); if (!d.lane) d.s += Vector3.ClampMagnitude(Quaternion.Inverse(R) * Others(d), 20) * dt; d.v = Moves(d.p) + R * d.s;
                        if (d.lane && off.z is > -60 and < -4.5f) { high = MathF.Max(high, off.y + (row % 2 == 0 ? 13f : 4.5f)); aside = MathF.Max(aside, MathF.Abs(off.x)); } if (d.flip == 0 && off.z > -17f) d.flip = t; d.held = off.magnitude < Paths.Window ? d.held + dt : 0; if (d.held > .25f * (1 - calm)) { d.done = true; d.busy = t; }
                    }
                }
                foreach (var d in ds) if (!d.done) d.p += d.v * dt; ship += vel * dt;
                if (a.Length > 3 && t > 1300 && (int)(t / dt) % 125 == 0) foreach (var d in ds) if (!d.done) { var o = Quaternion.Inverse(L) * (d.p - ship) - bays[d.b]; var v = Quaternion.Inverse(L) * d.v; Console.WriteLine($"{t:0} {d.b + 1} {d.last} off {o.x:0} {o.y:0} {o.z:0} v {v.x:0} {v.y:0} {v.z:0}"); }
                most = Math.Max(most, ds.Count(d => d.lane && !d.done)); var on = ds.Where(d => !d.done).ToArray(); for (var i = 0; i < on.Length; i++)
                {
                    var q = Quaternion.Inverse(R) * (on[i].p - ship); if (!on[i].last && Mathf.Abs(q.x) < 310 * Ship.Scale && q.z > -170 * Ship.Scale && q.z < 110 * Ship.Scale) { closest = MathF.Min(closest, Mathf.Abs(q.y)); if (a.Length > 2 && Mathf.Abs(q.y) < 45 && (int)(t / dt) % 12 == 0) Console.WriteLine($"{t:0.0} {on[i].b + 1} at {q.x:0} {q.y:0} {q.z:0}, bay {bays[on[i].b].x:0}, v {(Quaternion.Inverse(R) * (on[i].v - vel)).x:0} {(Quaternion.Inverse(R) * (on[i].v - vel)).y:0} {(Quaternion.Inverse(R) * (on[i].v - vel)).z:0}"); }
                    for (var j = 0; j < i; j++) { if (on[i].lane && on[j].lane) { var c = Clear(on[i], on[j], bays, R, ship, arm); if (c < room) { room = c; tight = $"{on[i].b + 1} & {on[j].b + 1} at {t:0} s"; } continue; } var far = (on[i].p - on[j].p).magnitude; if (far < 25) { var qq = Quaternion.Inverse(R) * (on[i].p - on[j].p); var g = MathF.Max(MathF.Abs(qq.x) - 6.8f, MathF.Max(MathF.Abs(qq.y) - 4f, MathF.Abs(qq.z) - 9.2f)); if (t > 30 && g < gap) { gap = g; whose = $"{on[i].b + 1} & {on[j].b + 1} at {t:0} s"; } } if (far < nearest && t > 30) { nearest = far; who = $"{on[i].b + 1}{(on[i].last ? "led" : "")} & {on[j].b + 1}{(on[j].last ? "led" : "")} at {t:0} s"; } }
                }
            }
            if (a.Length > 2) Console.WriteLine();
            var ok = ds.All(d => d.done); if (!ok) bad++;
            Console.WriteLine($"bank {lean,3} swaying {sway,2} climb {climb,3} at {goal}{(seed == 2 ? ", from 267" : "")}: {(ok ? "all home" : $"{ds.Count(d => !d.done)} NOT HOME ({string.Join(",", ds.Where(d => !d.done).Select(d => d.b + 1))})")} after {t:0} s (led from {Mid(ds.Select(d => d.led)):0}, then {Mid(ds.Select(d => d.busy - d.led)):0.0} s to the cell, {Mid(ds.Select(d => d.busy - d.flip)):0.0} from the flip, {ds.Max(d => d.busy - d.flip):0.0} at most); strays {high:0.0} m up, {aside:0.0} aside; at most {most} in line at once, least room between those {room:0.0} m ({tight}); others: least room {gap:0.0} m ({whose}), nearest two {nearest:0.0} m ({who}); over or under her on its own no closer than {closest:0} m");
        }
        Environment.Exit(bad);
    }
}
