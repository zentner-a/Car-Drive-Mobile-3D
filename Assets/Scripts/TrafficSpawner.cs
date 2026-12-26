using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

public class TrafficSpawner : MonoBehaviour
{
	internal enum VehicleKind { None, Car, SmallTruck, Articulated, SoloTractor }

	[System.Serializable]
	internal struct TrafficMix
	{
		[Range(0, 100), InspectorName("Легковые")] public int cars;
		[Range(0, 100), InspectorName("Малые грузовики")] public int smallTrucks;
		[Range(0, 100), InspectorName("Все тягачи")] public int tractors;
		[Range(0, 100), InspectorName("Без прицепа, % тягачей")] public int soloPercent;

		internal VehicleKind Pick(bool hasCars, bool hasTrucks)
		{
			int carWeight = hasCars ? cars : 0;
			int total = carWeight + (hasTrucks ? smallTrucks + tractors : 0);
			if (total == 0) return VehicleKind.None;
			int roll = Random.Range(0, total);
			if (roll < carWeight) return VehicleKind.Car;
			if (roll < carWeight + smallTrucks) return VehicleKind.SmallTruck;
			return Random.Range(0, 100) < soloPercent ? VehicleKind.SoloTractor : VehicleKind.Articulated;
		}
	}

	[Header("Модели трафика")]
	[SerializeField] private TrafficCarCatalog trafficCatalog;
	[Header("Состав трафика (относительные веса)")]
	[SerializeField, InspectorName("День (06:00–22:00)")]
	private TrafficMix dayTraffic = new() { cars = 77, smallTrucks = 10, tractors = 13, soloPercent = 3 };
	[SerializeField, InspectorName("Ночь (22:00–06:00)")]
	private TrafficMix nightTraffic = new() { cars = 37, smallTrucks = 7, tractors = 56, soloPercent = 2 };
	private TruckFleet fleet;
	private readonly List<(CarHeadlightCatalogEntry entry, Bounds bounds)> cars = new();
	private readonly List<(CarHeadlightCatalogEntry entry, Bounds bounds)> trucks = new();
	private VehicleKind pendingKind;
	private bool pendingNight;

	[Header("Плотность трафика")]
	[SerializeField] [Tooltip("Базовый лимит машин. На процедурной дороге добавляется запас для дальнего спавна.")] private int maxTrafficCars = 9;
	[SerializeField] [Tooltip("Интервал между попытками появления машин в секундах.")] private float spawnInterval = 1.5f;

	[Header("Настройки")]
	[FormerlySerializedAs("spawnZ")]
	[SerializeField] [Tooltip("Ближайшая дистанция начального трафика и дистанция спавна на дороге из префабов.")]
	private float initialSpawnDistance = 90f;
	[SerializeField] private float removeZ = -40f;
	[SerializeField] private float minSpeed = 6f;
	[SerializeField] private float maxSpeed = 12f;

	[Header("Полоса движения (X)")]
	[Tooltip("0 — левая встречная, 1 — центр, 2 — правая")]
	[SerializeField] private float[] laneX = { -3.5f, 0f, 3.5f };

	[Header("Поворот машин трафика")]
	[Tooltip("Поворот по Y для каждой полосы (параллельно laneX). 0 — едет лицом вперёд, 180 — развернута навстречу.")]
	[SerializeField] private float[] laneYRotation = { 0f, 0f, 0f };

	private readonly List<TrafficCar> activeCars = new List<TrafficCar>();
	private const float ReferenceSpeed = 45f; // м/с, задаёт шаг заполнения независимо от модели игрока
	private const float KeepLeftChance = 0.05f;
	private DayNightCycle cycle;
	private RoadGenerator Road => playerController.VariableRoad;
	private float timer;
	private CarController playerController;
	private CarHeadlights playerHeadlights;
	private bool CanSpawn => playerController != null && trafficCatalog != null && (trafficCatalog.Models.Count > 0 ||
		(Road != null && trafficCatalog.Trucks.Count > 0));

	private void OnValidate() => pendingKind = VehicleKind.None;

	private void Awake()
	{
		cycle = FindAnyObjectByType<DayNightCycle>();
		var car = FindAnyObjectByType<CarController>();
		if (car != null)
		{
			playerController = car;
			playerHeadlights = car.GetComponent<CarHeadlights>();
		}
	}

	private int LanesAt(float z)
	{
		double distance = Road.DistanceAt(z);
		var section = Road.RunAt(distance).Sample(distance);
		int lanes = section.MaxLane;
		while (lanes > 1 && !section.FitsLane(lanes, 2.5f))
			lanes--;
		return lanes;
	}

	private float Density(int lanes)
	{
		float daylight = cycle == null ? 1f : Mathf.Lerp(1f, 0.5f, cycle.NightFactor);
		return (lanes == 1 ? 1f : 0.6f + 0.5f * (lanes - 1)) * daylight;
	}

	private void Start()
	{
		if (!CanSpawn || Road == null || playerHeadlights == null)
			return;

		fleet = new TruckFleet(trafficCatalog.Tractors, trafficCatalog.Trailers);
		CollectProfiles(trafficCatalog.Models, cars);
		CollectProfiles(trafficCatalog.Trucks, trucks);
		if (maxTrafficCars <= 0) return;
		float spacing = Mathf.Max(10f, ReferenceSpeed * spawnInterval);
		for (float z = initialSpawnDistance; z < RoadGenerator.StreamingDistance;)
		{
			Spawn(z);
			z += spacing / Density(LanesAt(playerController.transform.position.z + z));
		}
	}

	private void CollectProfiles(IReadOnlyList<GameObject> models, List<(CarHeadlightCatalogEntry, Bounds)> profiles)
	{
		foreach (var model in models)
		{
			var entry = playerHeadlights.PerformanceFor(model);
			if (entry != null && entry.maxSpeedKmh > 0f && CarHitbox.TryGetModelBounds(model.transform, out var bounds))
				profiles.Add((entry, bounds));
		}
	}

	private int TrafficLimit(float playerZ, out int perDirection)
	{
		// В окне симуляции могут одновременно находиться несколько разных дорог.
		const int samples = 8;
		float sum = 0f;
		float fourLaneDensity = 0f;
		for (int i = 0; i < samples; i++)
		{
			float z = playerZ + RoadGenerator.StreamingDistance * (i + 0.5f) / samples;
			int lanes = LanesAt(z);
			float density = Density(lanes);
			sum += density;
			if (lanes == 2) fourLaneDensity += density;
		}
		float spacing = Mathf.Max(10f, ReferenceSpeed * spawnInterval);
		float extra = (RoadGenerator.StreamingDistance - initialSpawnDistance) / spacing;
		perDirection = Mathf.CeilToInt((maxTrafficCars + extra) * sum / samples);
		// Дополнительные места доступны только при заполнении обоих направлений.
		return Mathf.CeilToInt((maxTrafficCars + extra) * (sum + 0.4f * fourLaneDensity) / samples);
	}

	private void Update()
	{
		if (!CanSpawn)
			return;

		float playerZ = playerController.transform.position.z;
		float distance = Road == null ? initialSpawnDistance : RoadGenerator.StreamingDistance;
		float density = Road == null ? 1f : Density(LanesAt(playerZ + distance));
		// На высокой скорости не оставляем длинные пустые участки между попытками.
		float pace = Road == null ? 1f : Mathf.Max(1f, Road.ScrollSpeed / ReferenceSpeed);
		timer += Time.deltaTime * density * pace;
		if (timer >= spawnInterval && maxTrafficCars > 0)
		{
			int perDirection = int.MaxValue;
			int limit = Road == null ? maxTrafficCars : TrafficLimit(playerZ, out perDirection);
			int before = activeCars.Count;
			if (before < limit)
				Spawn(distance, perDirection);
			timer = Road != null && activeCars.Count == before ? Mathf.Max(0f, spawnInterval - 0.35f) : 0f;
		}

		// При стоящем игроке попутные машины могут уехать за пределы дороги впереди.
		float removeAheadZ = playerController.VariableRoad != null
			? playerController.VariableRoad.TrafficDespawnAheadZ : float.PositiveInfinity;
		for (int i = activeCars.Count - 1; i >= 0; i--)
		{
			var traffic = activeCars[i];
			if (traffic == null || traffic.ShouldDespawn(removeZ, removeAheadZ))
			{
				if (traffic != null)
				{
					foreach (var other in activeCars)
						if (other != null) other.Forget(traffic);
					traffic.Despawn();
				}
				activeCars.RemoveAt(i);
			}
		}
	}

	private void Spawn(float spawnDistance, int perDirection = int.MaxValue)
	{
		if (Road != null)
		{
			SpawnOnVariableRoad(spawnDistance, perDirection);
			return;
		}

		var models = trafficCatalog.Models;
		GameObject prefab = models[Random.Range(0, models.Count)];
		if (prefab == null || !CarHitbox.TryGetModelBounds(prefab.transform, out Bounds modelBounds))
			return;

		float positionZ = playerController.transform.position.z + spawnDistance;
		float speed = Random.Range(minSpeed, maxSpeed);
		int firstLane = Random.Range(0, laneX.Length);
		for (int i = 0; i < laneX.Length; i++)
		{
			int lane = (firstLane + i) % laneX.Length;
			float yaw = laneYRotation != null && lane < laneYRotation.Length ? laneYRotation[lane] : 0f;
			Quaternion rotation = Quaternion.Euler(0f, yaw, 0f);
			var previous = FindFarthestCarInLane(lane);
			if (previous != null)
			{
				var modelToLane = Matrix4x4.TRS(Vector3.zero, rotation, prefab.transform.localScale);
				float spawnNearZ = positionZ + TrafficCar.GetZOffsets(modelBounds, modelToLane).x;
				if (!previous.HasSpawnGap(spawnNearZ, speed))
					continue;
			}

			SpawnInLane(prefab, lane, laneX[lane], positionZ, rotation, previous, speed);
			return;
		}
	}

	private static float SampleKmh(float roll)
	{
		if (roll < 0.01f) return Random.Range(60f, 75f);
		if (roll < 0.21f) return Random.Range(75f, 85f);
		if (roll < 0.43f) return Random.Range(85f, 95f);
		if (roll < 0.49f) return Random.Range(95f, 100f);
		if (roll < 0.91f) return Random.Range(100f, 110f);
		if (roll < 0.99f) return Random.Range(110f, 120f);
		if (roll < 0.999f) return Random.Range(120f, 130f);
		return Random.Range(130f, 200f);
	}

	private static float SampleTruckKmh(float roll)
	{
		if (roll < 0.005f) return Random.Range(40f, 45f);
		if (roll < 0.155f) return Random.Range(55f, 65f);
		if (roll < 0.655f) return Random.Range(75f, 85f);
		if (roll < 0.905f) return Random.Range(85f, 95f);
		if (roll < 0.999f) return Random.Range(100f, 110f);
		return 130f;
	}

	private void SpawnOnVariableRoad(float spawnDistance, int perDirection)
	{
		// Длинному составу сложнее найти место. При отказе сохраняем класс до следующей попытки.
		bool night = cycle != null && (cycle.TimeOfDay < 6f / 24f || cycle.TimeOfDay >= 22f / 24f);
		if (pendingKind == VehicleKind.None || pendingNight != night)
		{
			pendingNight = night;
			pendingKind = (night ? nightTraffic : dayTraffic).Pick(cars.Count > 0, trucks.Count > 0);
		}
		if (pendingKind == VehicleKind.None) return;

		bool isTruck = pendingKind != VehicleKind.Car;
		var profiles = isTruck ? trucks : cars;
		var (entry, modelBounds) = profiles[Random.Range(0, profiles.Count)];
		GameObject prefab = entry.model;
		float loadBraking = 0f;
		TruckPair pair = pendingKind switch
		{
			VehicleKind.Articulated => fleet.Pick(),
			VehicleKind.SoloTractor => fleet.PickSolo(),
			_ => null
		};
		if (pair != null)
		{
			modelBounds = pair.Bounds;
			// У тягача своя запись в каталоге; гружёная фура получает профиль по массе груза.
			var tractorEntry = playerHeadlights.PerformanceFor(pair.Tractor.Model);
			if (tractorEntry != null && tractorEntry.maxSpeedKmh > 0f)
			{
				if (pendingKind == VehicleKind.Articulated)
					entry = TruckLoadPerformance.Create(tractorEntry, out loadBraking);
				else
					entry = tractorEntry;
				prefab = pair.Tractor.Model;
			}
		}
		Vector3 scale = pair == null ? prefab.transform.localScale : Vector3.one;

		float z = playerController.transform.position.z + spawnDistance;
		int lanes = LanesAt(z);
		float bonus = lanes > 1 ? 20f : 0f;
		float baseKmh = isTruck ? SampleTruckKmh(Random.value) : SampleKmh(Random.value);
		float kmh = Mathf.Min(entry.maxSpeedKmh, baseKmh + bonus);
		float speed = kmh / 3.6f;
		float width = TrafficCar.RequiredWidth(modelBounds.size.x * Mathf.Abs(scale.x), pair != null);
		int sign = Random.value < 0.5f ? -1 : 1;
		bool keepLeft = !isTruck && Random.value < KeepLeftChance;

		int forwardCount = 0, oncomingCount = 0;
		if (activeCars.Count >= perDirection)
		{
			foreach (var car in activeCars)
			{
				if (car == null) continue;
				if (car.TravelsForward) forwardCount++;
				else oncomingCount++;
			}
		}
		for (int side = 0; side < 2; side++, sign = -sign)
		{
			if (sign < 0 ? oncomingCount >= perDirection : forwardCount >= perDirection)
				continue;
			var rotation = Quaternion.Euler(0f, sign < 0 ? 180f : 0f, 0f);
			var matrix = Matrix4x4.TRS(Vector3.zero, rotation, scale);
			Vector2 offsets = TrafficCar.GetZOffsets(modelBounds, matrix);
			Vector2 bounds = offsets + Vector2.one * z;
			float front = sign > 0 ? bounds.y : bounds.x;
			int chosen = 0;
			float chosenX = 0f;
			// Проверяем, что встречной машине хватит ширины внутренней полосы на всём пути.
			if (sign < 0)
			{
				float travel = (spawnDistance - removeZ + Mathf.Max(8f, offsets.y)) * speed / (speed + playerController.MinimumForwardSpeed);
				if (!Road.TryGetTrafficSpawn(z, -travel, -1, width, out _, offsets.x, offsets.y))
					continue;
			}
			float lookAhead = TrafficCar.RequiredGap(speed, 0f) + speed;
			for (int i = 0; i < lanes; i++)
			{
				int lane = sign * (keepLeft ? i + 1 : lanes - i);
				if (!Road.TryGetTrafficSpawn(z, sign * lookAhead, lane, width, out float x, offsets.x, offsets.y))
					continue;

				var playerBounds = playerController.WorldZBounds;
				if (bounds.x <= playerBounds.y && bounds.y >= playerBounds.x &&
					playerController.OverlapsX(x - width * 0.5f, x + width * 0.5f))
					continue;

				bool safe = true;
				bool catchingUp = false;
				foreach (var car in activeCars)
				{
					if (car == null) continue;
					if (!car.AllowsSpawn(lane, bounds, sign * speed))
					{
						safe = false;
						if (!isTruck) break;
					}
					if (car.Occupies(lane) && car.WouldCatch(front, speed))
						catchingUp = true;
				}
				// Грузовик занимает соседний ряд только для опережения или при сужении дороги.
				if (isTruck && !safe && !catchingUp) break;
				if (!safe) continue;
				// Если обгон невозможен, оставляем первую безопасную полосу.
				if (chosen == 0 || !catchingUp)
				{
					chosen = lane;
					chosenX = x;
				}
				if (keepLeft || !catchingUp) break;
			}
			if (chosen == 0) continue;
			SpawnInLane(prefab, chosen, chosenX, z, rotation, null, speed, entry, baseKmh, keepLeft, pair, loadBraking);
			pendingKind = VehicleKind.None;
			return;
		}
	}

	private TrafficCar FindFarthestCarInLane(int lane)
	{
		TrafficCar farthest = null;
		for (int i = 0; i < activeCars.Count; i++)
		{
			var traffic = activeCars[i];
			if (traffic != null && traffic.laneIndex == lane &&
				(farthest == null || traffic.transform.position.z > farthest.transform.position.z))
				farthest = traffic;
		}
		return farthest;
	}

	private void SpawnInLane(GameObject prefab, int lane, float x, float positionZ, Quaternion rotation,
		TrafficCar previous, float speed, CarHeadlightCatalogEntry entry = null, float baseKmh = 0f, bool keepLeft = false, TruckPair pair = null, float loadBraking = 0f)
	{
		Vector3 pos = new Vector3(x, 0f, positionZ);
		TrafficCar traffic;
		if (pair != null)
			traffic = ArticulatedTruck.Acquire(pair, pos, rotation, playerHeadlights, prefab);
		else
		{
			GameObject go = Instantiate(prefab, pos, rotation);
			if (!go.TryGetComponent(out traffic))
				traffic = go.AddComponent<TrafficCar>();
			VehicleAudio.AttachTraffic(traffic, prefab.name);
			if (playerHeadlights != null)
				playerHeadlights.CreateForTraffic(prefab, go);
		}
		traffic.laneIndex = lane;
		traffic.speed = speed;
		traffic.SetupMovement(playerController, Road, activeCars, entry, baseKmh, keepLeft, loadBraking);
		traffic.SetBodyColor(new Color(Random.value, Random.value, Random.value, 1f));
		if (traffic.TravelsForward)
		{
			if (previous != null)
				previous.Follow(traffic);
		}
		else
		{
			traffic.Follow(previous);
		}
		activeCars.Add(traffic);
	}
}
