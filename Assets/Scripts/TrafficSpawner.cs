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
	private int trafficLimit;
	private float timer;
	private CarController playerController;
	private CarHeadlights playerHeadlights;
	private bool CanSpawn => playerController != null && trafficCatalog != null && trafficCatalog.Models.Count > 0;

	private void Awake()
	{
		var car = FindObjectOfType<CarController>();
		if (car != null)
		{
			playerController = car;
			playerHeadlights = car.GetComponent<CarHeadlights>();
		}
	}

	private void Start()
	{
		trafficLimit = maxTrafficCars;
		if (!CanSpawn || playerController.VariableRoad == null || maxTrafficCars <= 0)
			return;

		float firstDistance = Mathf.Min(initialSpawnDistance, RoadGenerator.StreamingDistance);
		float spacing = playerController.ForwardSpeed * spawnInterval;
		int extraCars = spacing > 0f ? Mathf.CeilToInt((RoadGenerator.StreamingDistance - firstDistance) / spacing) : 0;
		trafficLimit += extraCars;

		// Fill the road before the first cars from the horizon reach the player.
		int initialAttempts = extraCars + 1;
		for (int i = 0; i < initialAttempts; i++)
			Spawn(Mathf.Lerp(firstDistance, RoadGenerator.StreamingDistance, i / (float)initialAttempts));
	}

	private void Update()
	{
		if (!CanSpawn)
			return;

		timer += Time.deltaTime;
		if (timer >= spawnInterval && activeCars.Count < trafficLimit)
		{
			Spawn(playerController.VariableRoad == null ? initialSpawnDistance : RoadGenerator.StreamingDistance);
			timer = 0f;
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

	private void Spawn(float spawnDistance)
	{
		var models = trafficCatalog.Models;
		GameObject prefab = models[Random.Range(0, models.Count)];
		if (prefab == null || !CarHitbox.TryGetModelBounds(prefab.transform, out Bounds modelBounds))
			return;

		if (playerController.VariableRoad != null)
		{
			SpawnOnVariableRoad(prefab, modelBounds, spawnDistance);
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

	private void SpawnOnVariableRoad(GameObject prefab, Bounds modelBounds, float spawnDistance)
	{
		const int MaximumLanesPerDirection = RoadLayout.MaxLanesPerSide;
		float positionZ = playerController.transform.position.z + spawnDistance;
		float playerMinimumSpeed = Mathf.Max(0.1f, playerController.MinimumForwardSpeed);
		float requiredWidth = modelBounds.size.x * Mathf.Abs(prefab.transform.localScale.x) + 0.25f;
		int firstLane = Random.Range(0, MaximumLanesPerDirection * 2);

		for (int i = 0; i < MaximumLanesPerDirection * 2; i++)
		{
			int laneOrder = (firstLane + i) % (MaximumLanesPerDirection * 2);
			bool oncoming = laneOrder < MaximumLanesPerDirection;
			int lane = oncoming ? -(laneOrder + 1) : laneOrder - MaximumLanesPerDirection + 1;
			float randomSpeed = Random.Range(minSpeed, maxSpeed);
			float speed = oncoming ? randomSpeed : Mathf.Min(randomSpeed, playerMinimumSpeed * 0.6f);
			float relativeSpeed = playerMinimumSpeed + (oncoming ? speed : -speed);
			float travelDistance = (spawnDistance - removeZ + 8f) * speed / relativeSpeed + 4f;
			travelDistance = oncoming ? -travelDistance : travelDistance;

			if (!playerController.VariableRoad.TryGetTrafficSpawn(
				positionZ, travelDistance, lane, requiredWidth, out float laneX))
				continue;

			var previous = FindFarthestCarInLane(lane);
			Quaternion rotation = Quaternion.Euler(0f, oncoming ? 180f : 0f, 0f);
			if (previous != null)
			{
				var modelToLane = Matrix4x4.TRS(Vector3.zero, rotation, prefab.transform.localScale);
				float spawnNearZ = positionZ + TrafficCar.GetZOffsets(modelBounds, modelToLane).x;
				if (!previous.HasSpawnGap(spawnNearZ, speed))
					continue;
			}

			SpawnInLane(prefab, lane, laneX, positionZ, rotation, previous, speed);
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
		TrafficCar previous, float speed)
	{
		Vector3 pos = new Vector3(x, 0f, positionZ);
		GameObject go = Instantiate(prefab, pos, rotation);
		var traffic = go.GetComponent<TrafficCar>();
		if (traffic == null)
			traffic = go.AddComponent<TrafficCar>();
		traffic.laneIndex = lane;
		traffic.speed = speed;
		traffic.SetupMovement(playerController, playerController.VariableRoad);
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
