using System.Collections.Generic;
using UnityEngine;

public class TrafficSpawner : MonoBehaviour
{
	[Header("Модели трафика")]
	[SerializeField] private TrafficCarCatalog trafficCatalog;

	[Header("Плотность трафика")]
	[SerializeField] [Tooltip("Максимальное число машин трафика в сцене.")] private int maxTrafficCars = 9;
	[SerializeField] [Tooltip("Интервал между попытками появления машин в секундах.")] private float spawnInterval = 1.5f;

	[Header("Настройки")]
	[SerializeField] private float spawnZ = 90f;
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
	private float timer;
	private CarController playerController;
	private CarHeadlights playerHeadlights;

	private void Awake()
	{
		var car = FindObjectOfType<CarController>();
		if (car != null)
		{
			playerController = car;
			playerHeadlights = car.GetComponent<CarHeadlights>();
		}
	}

	private void Update()
	{
		if (playerController == null || trafficCatalog == null || trafficCatalog.Models.Count == 0)
			return;

		timer += Time.deltaTime;
		if (timer >= spawnInterval && activeCars.Count < maxTrafficCars)
		{
			Spawn();
			timer = 0f;
		}

		for (int i = activeCars.Count - 1; i >= 0; i--)
		{
			if (activeCars[i] == null || activeCars[i].transform.position.z < removeZ)
			{
				if (activeCars[i] != null)
					Destroy(activeCars[i].gameObject);
				activeCars.RemoveAt(i);
			}
		}
	}

	private void Spawn()
	{
		var models = trafficCatalog.Models;
		GameObject prefab = models[Random.Range(0, models.Count)];
		if (prefab == null || !CarHitbox.TryGetModelBounds(prefab.transform, out Bounds modelBounds))
			return;

		float positionZ = playerController.transform.position.z + spawnZ;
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

			SpawnInLane(prefab, lane, positionZ, rotation, previous, speed);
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

	private void SpawnInLane(GameObject prefab, int lane, float positionZ, Quaternion rotation, TrafficCar previous, float speed)
	{
		Vector3 pos = new Vector3(laneX[lane], 0f, positionZ);
		GameObject go = Instantiate(prefab, pos, rotation);
		var traffic = go.GetComponent<TrafficCar>();
		if (traffic == null)
			traffic = go.AddComponent<TrafficCar>();
		traffic.speed = speed;
		traffic.SetupMovement(playerController);
		traffic.SetBodyColor(new Color(Random.value, Random.value, Random.value, 1f));
		if (playerHeadlights != null)
			playerHeadlights.CreateForTraffic(prefab, go);
		traffic.laneIndex = lane;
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
