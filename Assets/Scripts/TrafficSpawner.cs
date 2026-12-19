using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

public class TrafficSpawner : MonoBehaviour
{
	[Header("Модели трафика")]
	[SerializeField] private TrafficCarCatalog trafficCatalog;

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
		if (!CanSpawn || Road == null || maxTrafficCars <= 0)
			return;

		float spacing = Mathf.Max(10f, ReferenceSpeed * spawnInterval);
		for (float z = initialSpawnDistance; z < RoadGenerator.StreamingDistance;)
		{
			Spawn(z);
			z += spacing / Density(LanesAt(playerController.transform.position.z + z));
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
			if (traffic == null || traffic.transform.position.z < removeZ || traffic.transform.position.z > removeAheadZ)
			{
				if (traffic != null)
					Destroy(traffic.gameObject);
				activeCars.RemoveAt(i);
			}
		}
	}

	private void Spawn(float spawnDistance, int perDirection = int.MaxValue)
	{
		var models = trafficCatalog.Models;
		var trucks = trafficCatalog.Trucks;
		int index = Random.Range(0, models.Count + (Road != null ? trucks.Count : 0));
		bool isTruck = index >= models.Count;
		GameObject prefab = isTruck ? trucks[index - models.Count] : models[index];
		if (prefab == null || !CarHitbox.TryGetModelBounds(prefab.transform, out Bounds modelBounds))
			return;

		if (playerController.VariableRoad != null)
		{
			SpawnOnVariableRoad(prefab, modelBounds, spawnDistance, perDirection, isTruck);
			return;
		}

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

	private void SpawnOnVariableRoad(GameObject prefab, Bounds modelBounds, float spawnDistance, int perDirection, bool isTruck)
	{
		var entry = playerHeadlights != null ? playerHeadlights.PerformanceFor(prefab) : null;
		if (entry == null || entry.maxSpeedKmh <= 0f)
			return;

		float z = playerController.transform.position.z + spawnDistance;
		int lanes = LanesAt(z);
		float bonus = lanes > 1 ? 20f : 0f;
		float baseKmh = isTruck ? SampleTruckKmh(Random.value) : SampleKmh(Random.value);
		float kmh = Mathf.Min(entry.maxSpeedKmh, baseKmh + bonus);
		float speed = kmh / 3.6f;
		float width = modelBounds.size.x * Mathf.Abs(prefab.transform.localScale.x) + 0.25f;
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
			var matrix = Matrix4x4.TRS(Vector3.zero, rotation, prefab.transform.localScale);
			Vector2 bounds = TrafficCar.GetZOffsets(modelBounds, matrix) + Vector2.one * z;
			int chosen = 0;
			float chosenX = 0f;
			// Проверяем, что встречной машине хватит ширины внутренней полосы на всём пути.
			if (sign < 0)
			{
				float travel = (spawnDistance - removeZ + 8f) * speed / (speed + playerController.MinimumForwardSpeed);
				if (!Road.TryGetTrafficSpawn(z, -travel, -1, width, out _))
					continue;
			}
			float lookAhead = TrafficCar.RequiredGap(speed, 0f) + speed;
			for (int i = 0; i < lanes; i++)
			{
				int lane = sign * (keepLeft ? i + 1 : lanes - i);
				if (!Road.TryGetTrafficSpawn(z, sign * lookAhead, lane, width, out float x))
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
					if (car.Occupies(lane) && car.WouldCatch(z, speed))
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
			SpawnInLane(prefab, chosen, chosenX, z, rotation, null, speed, entry, baseKmh, keepLeft);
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
		TrafficCar previous, float speed, CarHeadlightCatalogEntry entry = null, float baseKmh = 0f, bool keepLeft = false)
	{
		Vector3 pos = new Vector3(x, 0f, positionZ);
		GameObject go = Instantiate(prefab, pos, rotation);
		var traffic = go.GetComponent<TrafficCar>();
		if (traffic == null)
			traffic = go.AddComponent<TrafficCar>();
		traffic.laneIndex = lane;
		traffic.speed = speed;
		traffic.SetupMovement(playerController, Road, activeCars, entry, baseKmh, keepLeft);
		traffic.SetBodyColor(new Color(Random.value, Random.value, Random.value, 1f));
		if (playerHeadlights != null)
			playerHeadlights.CreateForTraffic(prefab, go);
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
