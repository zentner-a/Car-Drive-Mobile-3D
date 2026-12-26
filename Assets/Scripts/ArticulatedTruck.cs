using System.Collections.Generic;
using UnityEngine;

// Разрешённые сцепки строятся один раз. Выбор тягача не зависит от числа подходящих прицепов.
internal sealed class TruckFleet
{
	private readonly List<List<TruckPair>> groups = new();
	private readonly List<TruckPair> solo = new();

	internal TruckFleet(IReadOnlyList<GameObject> tractors, IReadOnlyList<GameObject> trailers)
	{
		var available = new List<TruckPart>();
		foreach (var model in trailers)
			if (TruckPart.TryRead(model, false, out var trailer))
				available.Add(trailer);

		foreach (var model in tractors)
		{
			if (!TruckPart.TryRead(model, true, out var tractor)) continue;
			if (tractor.Bounds.size.x <= RoadLayout.LaneWidth)
				solo.Add(new TruckPair(tractor, null));
			var pairs = new List<TruckPair>();
			foreach (var trailer in available)
			{
				if (Mathf.Abs(tractor.Socket.y - trailer.Socket.y) > 0.01f ||
					Quaternion.Angle(tractor.Orientation, trailer.Orientation) > 0.1f) continue;
				var pair = new TruckPair(tractor, trailer);
				if (pair.Bounds.size.x <= RoadLayout.LaneWidth) pairs.Add(pair);
			}
			if (pairs.Count > 0) groups.Add(pairs);
		}
	}

	internal TruckPair Pick()
	{
		if (groups.Count == 0) return null;
		var pairs = groups[Random.Range(0, groups.Count)];
		return pairs[Random.Range(0, pairs.Count)];
	}

	internal TruckPair PickSolo() => solo.Count == 0 ? null : solo[Random.Range(0, solo.Count)];
}

internal sealed class TruckPart
{
	internal GameObject Model;
	internal Bounds Bounds;
	internal Vector3 Socket;
	internal Quaternion Orientation;
	internal float Wheelbase;

	internal static bool TryRead(GameObject model, bool tractor, out TruckPart part)
	{
		part = null;
		if (model == null || model.transform.localScale != Vector3.one ||
			!CarHitbox.TryGetModelBounds(model.transform, out var bounds)) return false;

		var root = model.transform;
		var nodes = model.GetComponentsInChildren<Transform>(true);
		Transform Find(string name) => System.Array.Find(nodes, node => node.name == name);
		var joint = Find(tractor ? "fifth_wheel" : "kingpin");
		var axle = Find("axle_center");
		if (joint == null || (tractor ? Find("headlight_l") == null || Find("headlight_r") == null : axle == null))
			return false;

		Vector3 socket = root.InverseTransformPoint(joint.position);
		float wheelbase = tractor ? 0f : socket.z - root.InverseTransformPoint(axle.position).z;
		if (!tractor && wheelbase <= 0f) return false;
		var renderers = model.GetComponentsInChildren<MeshRenderer>();
		for (int i = 0; i < 3; i++)
			if (RenderersAt(renderers, i).Length == 0) return false;

		part = new TruckPart
		{
			Model = model, Bounds = bounds, Socket = socket, Wheelbase = wheelbase,
			Orientation = Quaternion.Inverse(root.rotation) * joint.rotation
		};
		return true;
	}

	internal static MeshRenderer[] RenderersAt(MeshRenderer[] renderers, int level)
	{
		string suffix = "_LOD" + level;
		return System.Array.FindAll(renderers, r => r.name.EndsWith(suffix, System.StringComparison.OrdinalIgnoreCase));
	}
}

internal sealed class TruckPair
{
	internal readonly TruckPart Tractor;
	internal readonly TruckPart Trailer;
	internal readonly Quaternion Alignment;
	internal readonly Bounds Bounds;
	internal readonly float RearSwing;
	internal readonly Stack<TrafficCar> Pool = new();

	internal TruckPair(TruckPart tractor, TruckPart trailer)
	{
		Tractor = tractor;
		Trailer = trailer;
		if (trailer == null)
		{
			Alignment = Quaternion.identity;
			Bounds = tractor.Bounds;
			RearSwing = 0f;
			return;
		}
		Alignment = tractor.Orientation * Quaternion.Inverse(trailer.Orientation);
		Bounds = Project(Alignment);
		// При повороте дальний угол может выступить за прямой задний брус.
		float rear = tractor.Socket.z - Bounds.min.z;
		float side = Mathf.Abs(Bounds.center.x - tractor.Socket.x) + Bounds.extents.x;
		RearSwing = Mathf.Sqrt(rear * rear + side * side) - rear;
	}

	internal Bounds Project(Quaternion rotation)
	{
		var bounds = Tractor.Bounds;
		var center = Tractor.Socket + rotation * (Trailer.Bounds.center - Trailer.Socket);
		Vector3 size = Trailer.Bounds.size;
		Vector3 x = rotation * Vector3.right * size.x;
		Vector3 y = rotation * Vector3.up * size.y;
		Vector3 z = rotation * Vector3.forward * size.z;
		static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));
		bounds.Encapsulate(new Bounds(center, Abs(x) + Abs(y) + Abs(z)));
		return bounds;
	}
}

internal sealed class ArticulatedTruck : MonoBehaviour
{
	private const float MaxYaw = 8f;
	private Transform trailer;
	private float yaw;
	private LODGroup lod;
	internal TruckPair Pair { get; private set; }
	internal Bounds LocalBounds { get; private set; }
	internal BoxCollider TrailerCollider { get; private set; }

	internal static TrafficCar Acquire(TruckPair pair, Vector3 position, Quaternion rotation,
		CarHeadlights headlights, GameObject profile)
	{
		if (pair.Pool.TryPop(out var reused))
		{
			reused.ResetForSpawn(position, rotation);
			return reused;
		}

		var root = new GameObject(pair.Trailer == null ? "Traffic tractor" : "Traffic truck");
		root.transform.SetPositionAndRotation(position, rotation);
		var truck = root.AddComponent<ArticulatedTruck>();
		truck.Pair = pair;
		var tractor = Instantiate(pair.Tractor.Model, root.transform, false);
		tractor.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
		if (pair.Trailer != null)
			truck.trailer = Instantiate(pair.Trailer.Model, root.transform, false).transform;
		truck.SetYaw(0f);
		if (truck.trailer != null)
		{
			truck.TrailerCollider = truck.trailer.gameObject.AddComponent<BoxCollider>();
			truck.TrailerCollider.isTrigger = true;
			truck.TrailerCollider.center = pair.Trailer.Bounds.center;
			truck.TrailerCollider.size = pair.Trailer.Bounds.size;
		}
		truck.CreateLods();

		var car = root.AddComponent<TrafficCar>();
		VehicleAudio.AttachTraffic(car, pair.Tractor.Model.name, truck.trailer);
		tractor.AddComponent<CarBrakeLights>();
		if (truck.trailer != null)
			truck.trailer.gameObject.AddComponent<CarBrakeLights>();
		headlights.CreateForTraffic(profile, tractor);
		return car;
	}

	private void CreateLods()
	{
		foreach (var nested in GetComponentsInChildren<LODGroup>(true))
		{
			nested.enabled = false;
			Destroy(nested);
		}
		var renderers = GetComponentsInChildren<MeshRenderer>(true);
		var levels = new LOD[3];
		float[] thresholds = { 0.05f, 0.025f, 0.01f };
		for (int i = 0; i < levels.Length; i++)
			levels[i] = new LOD(thresholds[i], TruckPart.RenderersAt(renderers, i));
		lod = gameObject.AddComponent<LODGroup>();
		lod.SetLODs(levels);
		lod.localReferencePoint = Pair.Bounds.center;
		// Для камеры вдоль дороги видимый размер задаёт высота, а не полная длина.
		lod.size = Pair.Bounds.size.y;
	}

	internal void ResetPose()
	{
		SetYaw(0f);
		if (TrailerCollider != null) TrailerCollider.enabled = true;
		lod.ForceLOD(-1);
	}

	internal void Advance(float lateral, float travel)
	{
		if (trailer == null || travel <= 0f) return;
		// Новый вектор от прежней тележки к шкворню в системе тягача.
		float length = Pair.Trailer.Wheelbase;
		float angle = yaw * Mathf.Deg2Rad;
		float next = Mathf.Atan2(length * Mathf.Sin(angle) + lateral,
			length * Mathf.Cos(angle) + travel) * Mathf.Rad2Deg;
		next = Mathf.Clamp(next, -MaxYaw, MaxYaw);
		if (Mathf.Abs(next) < 0.001f) next = 0f;
		if (next != yaw) SetYaw(next);
	}

	private void SetYaw(float angle)
	{
		yaw = angle;
		if (trailer == null)
		{
			LocalBounds = Pair.Bounds;
			return;
		}
		var rotation = Quaternion.AngleAxis(yaw, Vector3.up) * Pair.Alignment;
		trailer.SetLocalPositionAndRotation(Pair.Tractor.Socket - rotation * Pair.Trailer.Socket, rotation);
		LocalBounds = Pair.Project(rotation);
	}
}
