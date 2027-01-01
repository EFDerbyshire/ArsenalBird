// Just enough of Unity's user interface for DronePanel.cs, MapMarks.cs and Shape.cs to lay themselves out outside the game. Show.cs draws what comes of it.
using System; using System.Collections.Generic; using System.Linq; using System.Reflection;
namespace UnityEngine
{
    using UnityEngine.UI;
    public struct Vector2
    {
        public float x, y; public Vector2(float a, float b) { x = a; y = b; } public static Vector2 zero => default; public static Vector2 one => new(1, 1);
        public static Vector2 operator +(Vector2 a, Vector2 b) => new(a.x + b.x, a.y + b.y); public static Vector2 operator -(Vector2 a, Vector2 b) => new(a.x - b.x, a.y - b.y); public static Vector2 operator *(Vector2 a, float b) => new(a.x * b, a.y * b); public static Vector2 operator /(Vector2 a, float b) => a * (1 / b);
        public float magnitude => MathF.Sqrt(x * x + y * y); public Vector2 normalized => this / magnitude; public static implicit operator Vector2(Vector3 v) => new(v.x, v.y); public static implicit operator Vector3(Vector2 v) => new(v.x, v.y, 0);
    }
    public struct Vector3 { public float x, y, z; public Vector3(float a, float b, float c) { x = a; y = b; z = c; } public static Vector3 zero => default; public static Vector3 operator -(Vector3 a) => new(-a.x, -a.y, -a.z); public static Vector3 one => new(1, 1, 1); public static Vector3 operator *(Vector3 a, float b) => new(a.x * b, a.y * b, a.z * b); public static Vector3 operator -(Vector3 a, Vector3 b) => new(a.x - b.x, a.y - b.y, a.z - b.z); public float sqrMagnitude => x * x + y * y + z * z; public static float Distance(Vector3 a, Vector3 b) => MathF.Sqrt((a - b).sqrMagnitude); }
    public struct Color { public float r, g, b, a; public Color(float x, float y, float z, float w = 1) { r = x; g = y; b = z; a = w; } public static Color white => new(1, 1, 1); public static Color clear => new(0, 0, 0, 0); public static Color Lerp(Color p, Color q, float t) => new(p.r + (q.r - p.r) * t, p.g + (q.g - p.g) * t, p.b + (q.b - p.b) * t, p.a + (q.a - p.a) * t); }
    public static class Mathf { public const float PI = MathF.PI; public static float Cos(float a) => MathF.Cos(a); public static float Sin(float a) => MathF.Sin(a); public static float Abs(float a) => MathF.Abs(a); public static float Min(float a, float b) => MathF.Min(a, b); public static int Min(int a, int b) => Math.Min(a, b); public static float Max(float a, float b) => MathF.Max(a, b); public static int Max(int a, int b) => Math.Max(a, b); public static float Clamp01(float a) => Math.Clamp(a, 0, 1); public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t); }
    public static class Time { public static float unscaledTime = 10; public static int frameCount = 1; }
    public static class Screen { public static int height = 1080; } public static class Input { public static bool Down, Up, Right; public static Vector3 mousePosition; public static bool GetMouseButtonDown(int b) => b == 0 ? Down : Right; public static bool GetMouseButtonUp(int b) => Up; }
    public class Camera { }
    public class Object { public string name = ""; public static void Destroy(Object o) { } }
    public static class Resources { public static T[] FindObjectsOfTypeAll<T>() => All.OfType<T>().ToArray(); public static List<object> All = new(); }
    public class GameObject : Object
    {
        public int layer; public bool activeSelf = true; public Transform transform; public List<Component> parts = new();
        public GameObject(string n, params Type[] t) { name = n; transform = new RectTransform { gameObject = this }; parts.Add(transform); }
        public void SetActive(bool b) => activeSelf = b;
        public T AddComponent<T>() where T : Component { var c = (T)Activator.CreateInstance(typeof(T), true); c.gameObject = this; parts.Add(c); return c; }
        public T GetComponent<T>() => parts.OfType<T>().FirstOrDefault(); public T[] GetComponentsOf<T>() => transform.GetComponentsInChildren<T>(true);
    }
    public class Component : Object
    {
        public GameObject gameObject; public Transform transform => this as Transform ?? gameObject.transform; public T GetComponent<T>() => gameObject.GetComponent<T>(); public new string name { get => gameObject.name; set => gameObject.name = value; }
        public T[] GetComponentsInChildren<T>(bool b) => gameObject.parts.OfType<T>().Concat(transform.children.SelectMany(c => c.GetComponentsInChildren<T>(b))).ToArray(); public T GetComponentInChildren<T>(bool b) => GetComponentsInChildren<T>(b).FirstOrDefault();
    }
    public class MonoBehaviour : Component { public bool enabled = true; }
    public class Transform : Component { public Transform parent; public List<Transform> children = new(); public Vector3 localScale = Vector3.one, position; public virtual Vector3 localPosition { get; set; } public void SetParent(Transform p, bool b) { parent = p; p.children.Add(this); } }
    public class RectTransform : Transform
    {
        public Vector2 anchorMin = new(.5f, .5f), anchorMax = new(.5f, .5f), pivot = new(.5f, .5f), anchoredPosition, sizeDelta = new(100, 100);
        public (float x, float y, float w, float h) In((float x, float y, float w, float h) p) { float w = p.w * (anchorMax.x - anchorMin.x) + sizeDelta.x, h = p.h * (anchorMax.y - anchorMin.y) + sizeDelta.y; float ax = p.x + p.w * (anchorMin.x + (anchorMax.x - anchorMin.x) * pivot.x), ay = p.y + p.h * (anchorMin.y + (anchorMax.y - anchorMin.y) * pivot.y); return (ax + anchoredPosition.x - pivot.x * w, ay + anchoredPosition.y - pivot.y * h, w, h); }
        public override Vector3 localPosition { get => anchoredPosition; set => anchoredPosition = value; }
    }
    public static class RectTransformUtility { public static bool ScreenPointToLocalPointInRectangle(RectTransform r, Vector2 p, Camera c, out Vector2 at) { at = p; return true; } }
}
namespace UnityEngine.EventSystems
{
    public class PointerEventData { public enum InputButton { Left, Right } public InputButton button; public Vector2 scrollDelta; }
    public interface IPointerClickHandler { void OnPointerClick(PointerEventData e); } public interface IScrollHandler { void OnScroll(PointerEventData e); } public interface IPointerEnterHandler { void OnPointerEnter(PointerEventData e); } public interface IPointerExitHandler { void OnPointerExit(PointerEventData e); }
}
namespace UnityEngine.UI
{
    public interface ICanvasRaycastFilter { }
    public class VertexHelper { public List<(Vector2 At, Color Of)> verts = new(); public List<int> tris = new(); public int currentVertCount => verts.Count; public void Clear() { verts.Clear(); tris.Clear(); } public void AddVert(Vector3 p, Color c, Vector2 u) => verts.Add((p, c)); public void AddTriangle(int a, int b, int c) => tris.AddRange(new[] { a, b, c }); }
    public class Graphic : MonoBehaviour { public Color color = Color.white; public bool raycastTarget; public RectTransform rectTransform => (RectTransform)transform; public void SetVerticesDirty() { } protected virtual void OnPopulateMesh(VertexHelper m) { } public VertexHelper Mesh() { var m = new VertexHelper(); OnPopulateMesh(m); return m; } }
    public class MaskableGraphic : Graphic { }
    public class Image : MaskableGraphic { }
    public class Button : MonoBehaviour { }
}
namespace TMPro
{
    using UnityEngine;
    public class TMP_FontAsset : Object { } public enum TextAlignmentOptions { Left, Center, Right, Top } public enum TextWrappingModes { NoWrap, Normal } public enum TextOverflowModes { Overflow, Ellipsis }
    public class TextMeshProUGUI : UnityEngine.UI.MaskableGraphic { public string text = ""; public TMP_FontAsset font; public float fontSize; public TextAlignmentOptions alignment; public TextWrappingModes textWrappingMode; public TextOverflowModes overflowMode; }
}
namespace HarmonyLib { [AttributeUsage(AttributeTargets.All, AllowMultiple = true)] public class HarmonyPatch : Attribute { public HarmonyPatch(Type t, string n) { } } public class HarmonyPriority : Attribute { public HarmonyPriority(int i) { } } }
namespace NuclearOption.UIStyleSystem { using UnityEngine; public class Theme_ { public Color Warning = new(1, .7f, .24f), Alert = new(1, .35f, .3f), MapIconFriendly = new(.184f, .616f, .957f); } public class Group { public Theme_ ColorTheme = new(); } public static class ThemeManager { public static Group Active = new(); } }
