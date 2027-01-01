// Flies src/Flight.cs itself over made-up ground: levelling off, hands off, turns, a mountain ahead, lost engines, going down.
using System; using System.Linq; using UnityEngine; using ArsenalBirdTest; using N = System.Numerics;
namespace UnityEngine
{
    public class MonoBehaviour { public Tr transform; }
    public class Tr { public Rigidbody b; public Vector3 position => b.position; public Vector3 eulerAngles => b.rotation.Angles(); }
    public class Rigidbody { public bool useGravity; public Vector3 position, linearVelocity, angularVelocity; public Quaternion rotation = Quaternion.identity; }
    public struct RaycastHit { public Vector3 point; }
    public enum QueryTriggerInteraction { Ignore }
    public static class Physics { public static Func<float, float, float> Ground; public static bool Raycast(Vector3 from, Vector3 dir, out RaycastHit hit, float far, int mask, QueryTriggerInteraction q) { var g = Ground(from.x, from.z); hit = new RaycastHit { point = new Vector3(from.x, g, from.z) }; return g > 0 && from.y >= g && from.y - g < far; } public static bool Raycast(Vector3 from, Vector3 dir, float far, int mask, QueryTriggerInteraction q) => Raycast(from, dir, out _, far, mask, q); }
    public static class Ext
    {
        public static Vector3 Angles(this Quaternion q) { var f = q * Vector3.forward; var y = MathF.Atan2(f.x, f.z) * 57.29578f; return new(-MathF.Asin(Math.Clamp(f.y, -1, 1)) * 57.29578f, y < 0 ? y + 360 : y, 0); }
        public static void ToAngleAxis(this Quaternion q, out float a, out Vector3 n) { var w = q.q; if (w.W < 0) w = -w; a = 2 * MathF.Acos(Math.Clamp(w.W, -1, 1)) * 57.29578f; var s = MathF.Sqrt(Math.Max(1 - w.W * w.W, 0)); n = s < 1e-6f ? new(1, 0, 0) : new(w.X / s, w.Y / s, w.Z / s); }
    }
}
class LevelInfo { public static float Rough; public float GetTurbulence() => Rough; public Vector3 GetWind() => default; } class NetworkSceneSingleton<T> where T : new() { public static T i = new(); }
static class Datum { public static float LocalSeaY = 0; } static class PhysicsLayers { public static int StaticsMask; }
class UnitPart { public bool lost; public int id; public void TakeDamage(float a, float b, float c, float d, float e, PersistentID f) { } } struct PersistentID { public static PersistentID None; } struct DamageInfo { public DamageInfo(float a, float b, float c, float d) { } } class Contact { public Vector3 normal; } class Collision { public object body; public Vector3 relativeVelocity; public Contact GetContact(int i) => null; }
class ControlsFilter { public Wire flyByWire = new(); } class Wire { public float gLimitPositive, cornerSpeed, limitFactorSmoothed, maxPitchAngularVel, maxRollAngularVel, maxRollSpeed, rollTightness; }
class Inputs { public float pitch, roll, yaw, throttle; }
class Aircraft { public Rigidbody rb = new(); public float airDensity => 1.225f * MathF.Pow(1 - 2.2558e-5f * MathF.Max(rb.position.y, 0), 4.2559f); public bool networked = true, LocalSim = true, IsServer = true, disabled; public void Damage(int i, DamageInfo d) { } public ControlsFilter f = new(); public ControlsFilter GetControlsFilter() => f; public Inputs i = new(); public Inputs GetInputs() => i; }
namespace ArsenalBirdTest { static partial class Ship { public static bool Gone(UnitPart p) => p.lost; } class Motor { public float share, Out; public bool Runs = true; } }
static partial class Fly
{
    static readonly System.Reflection.MethodInfo step = typeof(Flight).GetMethod("FixedUpdate", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
    static Action Before; static Aircraft craft; static Flight flight; static float worst, low, high, slowest, spread; const float dt = 0.02f;
    static void New(float height, Func<float, float, float> ground, float speed = Flight.Cruise)
    {
        Physics.Ground = ground; Time.fixedDeltaTime = dt; Time.timeSinceLevelLoad = 0; craft = new(); craft.rb.position = new(0, height, 0); craft.rb.linearVelocity = new(0, 0, speed); craft.i.throttle = Flight.CruiseThrottle;
        var outs = new[] { -27f, 27, -106, 106, -185, 185, -262, 262 }.Select(x => x * Ship.Scale).ToArray();
        flight = new() { aircraft = craft, transform = new Tr { b = craft.rb }, motors = outs.Select((x, i) => new Motor { share = (i < 2 ? 3f : 1f) / 12, Out = x }).ToArray(), wings = Enumerable.Range(0, 7).Select(_ => new UnitPart()).ToArray(), shares = new[] { .24f, .15f, .15f, .13f, .13f, .1f, .1f }, outs = new[] { 0f, 73, -73, 142, -142, 229, -229 }.Select(x => x * Ship.Scale).ToArray() };
    }
    static void Run(float seconds) { worst = slowest = 9999; low = 99999; high = -99999; spread = 0; for (float t = 0; t < seconds; t += dt) { Before?.Invoke(); step.Invoke(flight, null); var b = craft.rb; b.position += b.linearVelocity * dt; var w = b.angularVelocity; if (w.magnitude > 1e-9f) b.rotation = Quaternion.AngleAxis(w.magnitude * dt * 57.29578f, w) * b.rotation; b.rotation.q = N.Quaternion.Normalize(b.rotation.q); Time.timeSinceLevelLoad += dt; worst = MathF.Min(worst, b.position.y - MathF.Max(Physics.Ground(b.position.x, b.position.z), 0)); low = MathF.Min(low, b.position.y); high = MathF.Max(high, b.position.y); slowest = MathF.Min(slowest, b.linearVelocity.magnitude); spread = MathF.Max(spread, MathF.Abs(Bank())); } }
    static float Bank() { var r = craft.rb.rotation * new Vector3(1, 0, 0); return -MathF.Asin(r.y) * 57.3f; }
    static float Kn => craft.rb.linearVelocity.magnitude * 1.944f; static float Up => craft.rb.linearVelocity.y; static float High => craft.rb.position.y; static float Yaw => craft.rb.rotation.Angles().y;
    static string Now() => $"height {High:0} m, {Kn:0} kn, climb {Up:0.0} m/s, heading {Yaw:0.0}, nose {-craft.rb.rotation.Angles().x:0.0}, bank {Bank():0.0}";
    static void Must(bool ok, string what) { Console.WriteLine($"{(ok ? "ok " : "BAD")} {what}: {Now()}"); if (!ok) Environment.ExitCode = 1; }
#if !AUTO
    static void Main()
    {
        Func<float, float, float> sea = (_, _) => -1;
        New(3000, sea); Run(300); Must(high - low < 25 && MathF.Abs(Up) < .1f && Kn is > 512 and < 528, $"hands off for five minutes, height within {high - low:0} m");
        craft.i.throttle = 1; Run(200); Must(Kn is > 560 and < 590, "full throttle"); New(3000, sea, 154); craft.i.throttle = 1; Run(10); var k10 = Kn; var s = 10; while (Kn < 510 && s < 200) { Run(1); s++; } Must(k10 > 340 && s is > 30 and < 60, $"full throttle from 300 kn: {k10:0} kn after 10 s, 510 after {s} s"); craft.i.throttle = 0; s = 0; while (Kn > 310 && s < 200) { Run(1); s++; } Must(s is > 20 and < 60, $"throttle shut, 310 kn after {s} s");
        craft.i.throttle = 0; Run(260); Must(slowest > 62 && Up is < -3 and > -14 && MathF.Abs(Bank()) < 1, $"and 200 s more: glides, slowest {slowest * 1.944f:0} kn");
        New(3000, sea); craft.i.throttle = 1; craft.i.pitch = -1; Run(3); craft.i.pitch = 0; Run(30); Must(Up is > 8 and < 40, "three seconds of stick back, then keeps climbing"); craft.i.pitch = -1; Run(40); Must(slowest > 65, $"stick held back for 40 s, slowest {slowest * 1.944f:0} kn"); Run(120); Must(slowest > 62 && MathF.Abs(Bank()) < 1, $"and for two minutes more, slowest {slowest * 1.944f:0} kn"); craft.i.pitch = 0; Run(20); Must(Up > -5, "let go");
        New(3000, sea); craft.i.throttle = 1; Run(60); craft.i.pitch = 1; Run(60); Must(Kn < 660 && Up < -12, "stick forward for a minute"); craft.i.pitch = -1; Run(20); Must(Up > 0, "and pulled out");
        New(3000, sea); craft.i.roll = 1; Run(3); var b3 = Bank(); Run(12); Must(b3 > 10 && Bank() is > 41 and < 46, $"stick right, {b3:0} degrees after 3 s"); craft.i.roll = 0; var y = Yaw; Run(10); y = (Yaw - y + 360) % 360 / 10; Must(y is > 1.8f and < 2.5f && high - low < 25, $"let go: keeps turning {y:0.0} degrees a second"); Run(120); Must(high - low < 40 && Bank() > 20, $"two minutes of it, height within {high - low:0} m"); craft.i.roll = -1; Run(8); craft.i.roll = 0; Run(20); Must(MathF.Abs(Bank()) < 4, "rolled level again");
        New(3000, sea); craft.i.yaw = 1; Run(20); Must(Yaw is > 5 and < 25 && MathF.Abs(Bank()) < 2, "pedals only");
        New(3000, sea); craft.i.throttle = 1; craft.i.pitch = -.3f; Run(900); Must(High is > 7500 and < 9200 && slowest > 62, "climbs as high as she can");
        New(700, sea); craft.i.pitch = 1; Run(200); Must(worst > 120, $"stick forward down to the sea, lowest {worst:0} m");
        foreach (var top in new[] { 800f, 1500f, 2500f }) foreach (var power in new[] { Flight.CruiseThrottle, 1f }) { New(600, (x, z) => MathF.Max(-1, top - MathF.Abs(z - 20000) * top / 6000)); craft.i.throttle = power; Run(280); Must(top > 2000 || worst > 60, $"mountain of {top} m at {power:0.00} throttle, no closer than {worst:0} m, slowest {slowest * 1.944f:0} kn"); }
        New(3000, sea); Run(5); flight.motors[0].Runs = flight.motors[2].Runs = false; craft.i.throttle = .7f; Run(120); Must(High > 2950 && spread < 3, "one big and one small engine lost, throttle at 70%");
        foreach (var m in flight.motors.Take(5)) m.Runs = false; craft.i.throttle = 1; Run(180); Must(Up < 1 && slowest > 60 && MathF.Abs(Bank()) < 4, "three small ones left: no more climbing, but level");
        for (var i = 1; i < 7; i += 2) { New(3000, sea); Run(5); flight.wings[i].lost = true; craft.i.throttle = .8f; Run(120); Must(spread < 15 && High > 2800 && MathF.Abs(Bank()) < 4, $"wing stretch {i} lost, leans over {spread:0} degrees at most"); }
        var rnd = new Random(3); New(4000, sea); var bad = 0; for (var i = 0; i < 300; i++) { craft.i.pitch = (float)rnd.NextDouble() * 2 - 1; craft.i.roll = (float)rnd.NextDouble() * 2 - 1; craft.i.yaw = (float)rnd.NextDouble() * 2 - 1; craft.i.throttle = (float)rnd.NextDouble(); Run(4); if (spread > 48 || slowest < 54 || float.IsNaN(High) || worst < 60) { bad++; Console.WriteLine($"   bank {spread:0}, slowest {slowest:0}, ground {worst:0}: {Now()}"); } } Must(bad == 0, $"20 minutes of wild stick, {bad} times out of bounds");
        New(3000, sea); craft.disabled = true; Run(40); Must(Up < -50, "shot down, 40 s later"); Run(80); Must(High < 20 && Kn < 10, "in the sea");
        foreach (var q in new[] { .1f, .3f, .6f, 1f }) { LevelInfo.Rough = q; New(3000, sea); float most = 0, sum = 0, tip = 0; var n = 0; Before = () => { var w = flight.Works; most = MathF.Max(most, MathF.Abs(w.z)); sum += MathF.Abs(w.z); n++; tip = MathF.Max(tip, MathF.Abs(craft.rb.angularVelocity.z)); }; Run(600); Must(spread < 8 && most < 1 && high - low < 80 && Kn > 500, $"turbulence {q:0.0}: leans {spread:0.0} degrees, rolls {tip * 57.3f:0.0} a second, controls {sum / n * 100:0} %, at most {most * 100:0} %, height within {high - low:0} m"); Before = null; }
        LevelInfo.Rough = 1; New(3000, sea); flight.motors[0].Runs = false; Run(300); Must(spread < 10 && MathF.Abs(Bank()) < 6, $"roughest air with a big engine lost, leans {spread:0.0}"); LevelInfo.Rough = 0;
        New(3000, (_, _) => 500); craft.disabled = true; Run(110); Must(High is > 480 and < 560 && Kn < 2, "on the ground");
    }
#endif
}
