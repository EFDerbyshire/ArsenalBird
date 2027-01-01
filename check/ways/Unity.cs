// Just enough of Unity for Paths.cs to run outside the game.
using System; using System.Collections.Generic; using System.Linq; using N = System.Numerics;
namespace UnityEngine
{
    public struct Vector2 { public float x, y; public Vector2(float a, float b) { x = a; y = b; } }
    public struct Vector3
    { public static Vector3 Scale(Vector3 a, Vector3 b) => new Vector3(a.x * b.x, a.y * b.y, a.z * b.z);
        public float x, y, z; public Vector3(float a, float b, float c) { x = a; y = b; z = c; }
        public static Vector3 zero => default; public static Vector3 right => new(1, 0, 0); public static Vector3 Lerp(Vector3 a, Vector3 b, float t) => a + (b - a) * Math.Clamp(t, 0, 1); public static Vector3 up => new(0, 1, 0); public static Vector3 down => new(0, -1, 0); public static Vector3 forward => new(0, 0, 1); public static Vector3 back => new(0, 0, -1); public static Vector3 one => new(1, 1, 1);
        public static Vector3 operator +(Vector3 a, Vector3 b) => new(a.x + b.x, a.y + b.y, a.z + b.z); public static Vector3 operator -(Vector3 a, Vector3 b) => new(a.x - b.x, a.y - b.y, a.z - b.z); public static Vector3 operator -(Vector3 a) => a * -1f;
        public static Vector3 operator *(Vector3 a, float b) => new(a.x * b, a.y * b, a.z * b); public float this[int i] { get => i == 0 ? x : i == 1 ? y : z; set { if (i == 0) x = value; else if (i == 1) y = value; else z = value; } } public static Vector3 operator *(float b, Vector3 a) => a * b; public static Vector3 operator /(Vector3 a, float b) => a * (1 / b);
        public static float Dot(Vector3 a, Vector3 b) => a.x * b.x + a.y * b.y + a.z * b.z; public static Vector3 Cross(Vector3 a, Vector3 b) => new(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
        public float sqrMagnitude => Dot(this, this); public float magnitude => MathF.Sqrt(sqrMagnitude); public Vector3 normalized => magnitude < 1e-9f ? zero : this / magnitude;
        public static Vector3 ClampMagnitude(Vector3 a, float m) => a.magnitude > m ? a.normalized * m : a; public static float Angle(Vector3 a, Vector3 b) => MathF.Acos(Math.Clamp(Dot(a.normalized, b.normalized), -1, 1)) * 57.29578f;
    }
    public struct Quaternion
    {
        public N.Quaternion q; static Quaternion Of(N.Quaternion q) => new() { q = q }; public static Quaternion identity => Of(N.Quaternion.Identity);
        public static Quaternion AngleAxis(float a, Vector3 n) { n = n.normalized; return Of(N.Quaternion.CreateFromAxisAngle(new(n.x, n.y, n.z), a / 57.29578f)); }
        public static Quaternion Euler(float x, float y, float z) => AngleAxis(y, Vector3.up) * AngleAxis(x, new(1, 0, 0)) * AngleAxis(z, Vector3.forward);
        public static Quaternion operator *(Quaternion a, Quaternion b) => Of(a.q * b.q);
        public static Vector3 operator *(Quaternion a, Vector3 v) { var r = N.Vector3.Transform(new(v.x, v.y, v.z), a.q); return new(r.X, r.Y, r.Z); }
        public static Quaternion Inverse(Quaternion a) => Of(N.Quaternion.Inverse(a.q));
        public static Quaternion LookRotation(Vector3 f) { f = f.normalized; return AngleAxis(MathF.Atan2(f.x, f.z) * 57.29578f, Vector3.up) * AngleAxis(-MathF.Asin(f.y) * 57.29578f, new(1, 0, 0)); }
    }
    public static class Mathf
    { public static float PerlinNoise(float x, float y) { int X = (int)MathF.Floor(x), Y = (int)MathF.Floor(y); float u = x - X, v = y - Y; static float F(float t) => t * t * t * (t * (t * 6 - 15) + 10); static float G(int a, int b, float p, float q) { var h = (uint)(a * 374761393 + b * 668265263); h = (h ^ (h >> 13)) * 1274126177; var g = (h ^ (h >> 16)) % 8 * .7853982f; return p * MathF.Cos(g) + q * MathF.Sin(g); } float a = G(X, Y, u, v), b = G(X + 1, Y, u - 1, v), c = G(X, Y + 1, u, v - 1), d = G(X + 1, Y + 1, u - 1, v - 1), s = F(u), t = F(v); return MathF.Min(MathF.Max(.5f + .7f * (a + s * (b - a) + t * (c + s * (d - c) - a - s * (b - a))), 0), 1); }
        public const float Deg2Rad = MathF.PI / 180, Rad2Deg = 180 / MathF.PI, PI = MathF.PI;
        public static float DeltaAngle(float a, float b) { var d = (b - a) % 360; return d > 180 ? d - 360 : d < -180 ? d + 360 : d; } public static float Acos(float a) => MathF.Acos(a); public static float Log(float a) => MathF.Log(a); public static float Sin(float a) => MathF.Sin(a); public static float Cos(float a) => MathF.Cos(a); public static float Atan(float a) => MathF.Atan(a); public static float Atan2(float a, float b) => MathF.Atan2(a, b); public static float Asin(float a) => MathF.Asin(a); public static float Sqrt(float a) => MathF.Sqrt(a); public static float Abs(float a) => MathF.Abs(a);
        public static float Max(params float[] a) => a.Max(); public static float Pow(float a, float b) => MathF.Pow(a, b); public static float Tan(float a) => MathF.Tan(a); public static float Min(float a, float b) => MathF.Min(a, b); public static float Clamp(float a, float b, float c) => Math.Clamp(a, b, c); public static float Clamp01(float a) => Math.Clamp(a, 0, 1);
        public static float Sign(float a) => a < 0 ? -1 : 1; public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t); public static float InverseLerp(float a, float b, float v) => a == b ? 0 : Clamp01((v - a) / (b - a)); public static float SmoothStep(float a, float b, float t) { t = Clamp01(t); return a + (b - a) * t * t * (3 - 2 * t); }
        public static float MoveTowards(float a, float b, float d) => Abs(b - a) <= d ? b : a + MathF.Sign(b - a) * d;
    }
    public static class Time { public static float timeSinceLevelLoad, fixedDeltaTime = 0.02f; }
    public class Object { public static void Destroy(Object o, float t = 0) { } public static T Instantiate<T>(T o, Vector3 p, Quaternion q) => o; }
    public class GameObject : Object { public Transform transform; public void SetActive(bool b) { } public T GetComponent<T>() where T : new() => new(); public T GetComponentInChildren<T>(bool b) where T : new() => new(); public T AddComponent<T>() where T : new() => new(); }
    public class Component : Object { public Transform transform = new(); public GameObject gameObject = new(); public T[] GetComponentsInChildren<T>(bool b) => Array.Empty<T>(); }
    public class Light : Component { public string name; public bool enabled; }
    public class Renderer : Component { public bool enabled; }
    public class ParticleSystem : Component { public void Play() { } }
    public class AudioClip { public float length; }
    public class AudioSource : Component { public AudioClip clip; public float volume, spatialBlend, minDistance, maxDistance, dopplerLevel; public int rolloffMode, outputAudioMixerGroup; public void Play() { } }
    public class Transform : Object
    {
        public Vector3 size = Vector3.one;
        public GameObject gameObject = new(); public string name = ""; public Transform parent; public List<Transform> children = new(); public Vector3 localPosition; public Quaternion localRotation = Quaternion.identity; public Vector3 localScale { get => size; set => size = value; }
        public Vector3 position => parent == null ? localPosition : parent.TransformPoint(localPosition); public Quaternion rotation => parent == null ? localRotation : parent.rotation * localRotation;
        public Vector3 TransformPoint(Vector3 v) => position + rotation * v; public Vector3 InverseTransformPoint(Vector3 v) => Quaternion.Inverse(rotation) * (v - position); public Vector3 InverseTransformDirection(Vector3 v) => Quaternion.Inverse(rotation) * v;
        public T GetComponent<T>() where T : new() => new();
        public Vector3 forward => rotation * Vector3.forward;
        public void SetPositionAndRotation(Vector3 p, Quaternion q) { localPosition = parent == null ? p : parent.InverseTransformPoint(p); localRotation = parent == null ? q : Quaternion.Inverse(parent.rotation) * q; }
        public Transform[] GetComponentsInChildren<T>(bool b) => children.SelectMany(c => c.GetComponentsInChildren<T>(b)).Prepend(this).ToArray();
    }
}
