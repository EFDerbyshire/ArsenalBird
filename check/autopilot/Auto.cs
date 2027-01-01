// SmoothAutopilot's control laws at the stick, called the way its Plugin.cs calls them (Read, PlaneAuthority, BankLimit, ClimbLimit).
using System; using UnityEngine; using ArsenalBirdTest; using SmoothAutopilot;
static partial class Fly
{
    static float course, tall, fast, gone; static PlaneLaw plane; static VerticalLaw up; static SpeedLaw power; static bool trace;
    static FlightState Read()
    {
        var b = craft.rb; Vector3 f = b.rotation * Vector3.forward, r = b.rotation * Vector3.right, u = b.rotation * Vector3.up, v = b.linearVelocity, w = Quaternion.Inverse(b.rotation) * b.angularVelocity;
        return new() { Speed = v.magnitude, Altitude = b.position.y, ClimbRate = v.y, Pitch = MathF.Asin(Math.Clamp(f.y, -1, 1)), Bank = MathF.Atan2(-r.y, u.y), PitchRate = -w.x, RollRate = -w.z, YawRate = w.y, Track = MathF.Atan2(v.x, v.z) };
    }
    static void Engage(float knots) { New(3000, (_, _) => -1, knots / 1.944f); Before = null; Run(5); var s = Read(); (plane, up, power) = (new(), new(), new()); plane.Reset(s); up.Select(VerticalMode.Altitude, s); power.Reset(s.Speed, craft.i.throttle); (course, tall, fast, gone) = (0, 3000, knots / 1.944f, 0); Before = Steer; }
    static void Steer()
    {
        var s = Read(); var w = craft.f.flyByWire; var d = craft.airDensity / 1.225f; const float land = 80;
        var a = new Authority { PitchRate = Laws.StickPitchRate(s.Speed, d, w.gLimitPositive, w.cornerSpeed, w.maxPitchAngularVel, w.limitFactorSmoothed), RollRate = Laws.StickRollRate(s.Speed, d, w.cornerSpeed, w.maxRollAngularVel, w.maxRollSpeed, w.rollTightness) };
        var bank = MathF.Min(30 * Mathf.Deg2Rad, MathF.Acos(1 / MathF.Max(.6f * w.gLimitPositive, 1.1f)));
        float Most(float steepest) => Mathf.Lerp(-5, s.Speed * MathF.Sin(steepest * Mathf.Deg2Rad) * Mathf.Lerp(.2f, 1, Mathf.InverseLerp(.75f * fast, .9f * fast, s.Speed)), Mathf.InverseLerp(.8f * land, 1.05f * land, s.Speed));
        (craft.i.roll, craft.i.yaw) = plane.Track(s, a, course * Mathf.Deg2Rad, bank, dt);
        craft.i.pitch = -up.Step(plane, s, a, tall, fast, Most(10), s.Speed * MathF.Sin(10 * Mathf.Deg2Rad), Most(45), dt);
        power.Cruise(s.Speed, fast, 3.8f, 3.8f, .89f, dt); craft.i.throttle = power.Throttle;
        if (trace && gone % 5 < dt) Console.WriteLine($"  {gone:0} s: {Now()}, stick {-craft.i.pitch:0.00} {craft.i.roll:0.00}, throttle {craft.i.throttle:0.00}"); gone += dt;
    }
    static float Off() { var d = Mathf.DeltaAngle(course, Read().Track * 57.29578f); return d; }
    static void Main(string[] args)
    {
        trace = args.Length > 0;
        foreach (var k in new[] { 200f, 300f, 520f })
        {
            Engage(k); Run(120); Must(high - low < 15 && MathF.Abs(Off()) < 1 && spread < 1.5f, $"{k} kn: holds course and height for two minutes, height within {high - low:0} m, wings within {spread:0.0} degrees");
            foreach (var by in new[] { 20f, 90f, 179f }) { course += by; var h = tall; Run(20 + by / 1.2f); var (l, g) = (low, high); var end = MathF.Abs(Off()); Run(60); Must(end < 6 && MathF.Abs(Off()) < 1 && l > h - 30 && g < h + 30 && MathF.Abs(High - h) < 5, $"{k} kn: turns by {by}, {end:0.0} degrees to go after {20 + by / 1.2f:0} s, height {l - h:+0;-0} to {g - h:+0;-0} m"); }
            tall += 600; Run(160); Must(MathF.Abs(High - tall) < 8 && high < tall + 30 && slowest > 72, $"{k} kn: 600 m up, over by {high - tall:0} m, slowest {slowest * 1.944f:0} kn"); tall -= 1000; Run(200); Must(MathF.Abs(High - tall) < 8 && low > tall - 30, $"{k} kn: 1000 m down, under by {tall - low:0} m");
        }
        Engage(520); fast = 300 / 1.944f; Run(120); Must(MathF.Abs(Kn - 300) < 5 && high - low < 25, "slows down to 300 kn"); fast = 520 / 1.944f; Run(180); Must(MathF.Abs(Kn - 520) < 8 && high - low < 25, "and up to 520 kn");
    }
}
