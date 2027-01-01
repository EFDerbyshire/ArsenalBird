// Stands in for src/Ship.cs in the checks: her size and what follows from it. Keep in step with it.
using UnityEngine;
namespace ArsenalBirdTest { static partial class Ship { public const float Span = 1097.28f, Scale = Span / 600f, Mass = 8e6f * Scale * Scale; public static readonly Vector3 Inertia = new Vector3(9e9f, 9e10f, 8e10f) * (Scale * Scale * Scale * Scale); } }
