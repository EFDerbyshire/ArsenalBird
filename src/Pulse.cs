using System.Linq;
using UnityEngine;

namespace ArsenalBirdTest;

// The pulse lasers, white balls under the wings: by themselves they shoot down missiles and bombs that come close. Each covers what is above or below it, and a missile takes several pulses,
// so a large salvo gets some through to the shield. They don't draw on the capacitor. The host does the harm; every machine draws the pulses, from what it sees itself.
internal sealed class Pulse : MonoBehaviour
{
	internal const float Reach = 4000f, Close = 1500f; // m; closer than this also what flies past
	internal const float Reload = 0.1f, Step = 0.05f; // s, for each laser and between two pulses of them all
	internal const int Needed = 6; // pulses for one missile
	private const float Shows = 0.12f; // s

	private sealed class Mount
	{
		internal Renderer Shown;
		internal float Ready, Until;
		internal Missile Prey;
		internal GlobalPosition End;
	}

	public Aircraft ship;
	public UnitPart[] on;
	public Vector3[] places;
	public bool[] above;
	public Renderer like; // the game's own beam
	public Color colour;
	public AudioSource sound;

	private Mount[] mounts;
	private float next;

	private void Awake() => mounts = places.Select(_ => new Mount()).ToArray();

	private void FixedUpdate()
	{
		var now = Time.timeSinceLevelLoad;
		if (!Plugin.PulseLasers.Value || !ship.networked || ship.disabled || now < next) return;
		next = now + Step;
		var aimed = UnitRegistry.allUnits.OfType<Missile>().Select(m => (missile: m, left: Left(m))).Where(m => m.left < float.MaxValue).OrderBy(m => m.left);
		foreach (var (missile, _) in aimed)
		{
			if (Choose(missile.transform.position, now) is not (>= 0 and var number)) continue;
			Fire(number, missile, now);
			return;
		}
	}

	/// <summary>Seconds until it is here, or MaxValue if it is none of theirs.</summary>
	private float Left(Missile missile)
	{
		if (missile == null || missile.disabled || missile.rb == null || missile.NetworkHQ == ship.NetworkHQ) return float.MaxValue;
		var away = missile.transform.position - transform.position;
		var distance = away.magnitude;
		if (distance > Reach) return float.MaxValue;
		var closing = Vector3.Dot(ship.rb.linearVelocity - missile.rb.linearVelocity, away / Mathf.Max(distance, 1f));
		return closing > 10f || distance < Close ? distance / Mathf.Max(closing, 50f) : float.MaxValue;
	}

	/// <summary>The nearest laser that is ready and can see it, or -1.</summary>
	private int Choose(Vector3 at, float now)
	{
		var there = transform.InverseTransformPoint(at);
		var (best, nearest) = (-1, float.MaxValue);
		for (var i = 0; i < places.Length; i++)
		{
			var away = there - places[i];
			if (now < mounts[i].Ready || (away.y > 0f) != above[i] || away.sqrMagnitude >= nearest || Ship.Gone(on[i])) continue;
			(best, nearest) = (i, away.sqrMagnitude);
		}
		return best >= 0 && Physics.Linecast(transform.TransformPoint(places[best]), at, PhysicsLayers.StaticsMask, QueryTriggerInteraction.Ignore) ? -1 : best;
	}

	private void Fire(int number, Missile missile, float now)
	{
		var mount = mounts[number];
		(mount.Ready, mount.Until, mount.Prey, mount.End) = (now + Reload, now + Shows, missile, missile.transform.position.ToGlobalPosition());
		if (sound.clip != null)
		{
			sound.transform.localPosition = places[number];
			sound.PlayOneShot(sound.clip);
		}
		if (!ship.IsServer) return;
		// The game gives every missile 100 points, and lets through what is above its armour divided by its tolerance.
		var armour = missile.GetArmorProperties();
		missile.TakeDamage(0f, 0f, 1f, armour.fireArmor + 100.5f / Needed * Mathf.Max(armour.fireTolerance, 0.1f), 0f, ship.persistentID);
	}

	private void LateUpdate()
	{
		if (mounts == null) return;
		for (var i = 0; i < mounts.Length; i++)
		{
			var mount = mounts[i];
			var shows = Time.timeSinceLevelLoad < mount.Until && !ship.disabled;
			if (!shows)
			{
				if (mount.Shown != null) mount.Shown.enabled = false;
				continue;
			}
			if (mount.Shown == null)
			{
				mount.Shown = Instantiate(like, transform);
				mount.Shown.name = "Pulse " + (i + 1);
				mount.Shown.transform.localPosition = places[i];
				mount.Shown.gameObject.SetActive(true);
				mount.Shown.material.SetColor("_Color", colour);
			}
			if (mount.Prey != null && !mount.Prey.disabled) mount.End = mount.Prey.transform.position.ToGlobalPosition();
			var end = mount.End.ToLocalPosition();
			mount.Shown.enabled = true;
			mount.Shown.material.SetVector("_WorldOffset", Datum.originPosition);
			mount.Shown.transform.LookAt(end);
			mount.Shown.transform.localScale = new Vector3(2f * like.transform.localScale.x, 2f * like.transform.localScale.x, Vector3.Distance(mount.Shown.transform.position, end));
		}
	}
}
