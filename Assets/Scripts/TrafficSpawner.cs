using System.Collections.Generic;
using UnityEngine;

public class TrafficSpawner : MonoBehaviour
{
	[Header("Модели трафика")]
	[SerializeField] private TrafficCarCatalog trafficCatalog;

	[Header("Настройки")]
	[SerializeField] private int maxTrafficCars = 4;
	[SerializeField] private float spawnZ = 90f;
	[SerializeField] private float removeZ = -40f;
	[SerializeField] private float minSpeed = 6f;
	[SerializeField] private float maxSpeed = 12f;
	[SerializeField] private float spawnInterval = 2.5f;

	[Header("Полоса движения (X)")]
	[Tooltip("0 — левая встречная, 1 — центр, 2 — правая")]
	[SerializeField] private float[] laneX = { -3.5f, 0f, 3.5f };

	[Header("Поворот машин трафика")]
	[Tooltip("Поворот по Y для каждой полосы (параллельно laneX). 0 — едет лицом вперёд, 180 — развернута навстречу.")]
	[SerializeField] private float[] laneYRotation = { 0f, 0f, 0f };

	private readonly List<TrafficCar> activeCars = new List<TrafficCar>();
	private float timer;
	private Transform player;
	private CarHeadlights playerHeadlights;

	private void Awake()
	{
		var car = FindObjectOfType<CarController>();
		if (car != null)
		{
			player = car.transform;
			playerHeadlights = car.GetComponent<CarHeadlights>();
		}
	}

	private void Update()
	{
		if (player == null || trafficCatalog == null || trafficCatalog.Models.Count == 0)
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

		float positionZ = player.position.z + spawnZ;
		int firstLane = Random.Range(0, laneX.Length);
		for (int i = 0; i < laneX.Length; i++)
		{
			int lane = (firstLane + i) % laneX.Length;
			float yaw = laneYRotation != null && lane < laneYRotation.Length ? laneYRotation[lane] : 0f;
			Quaternion rotation = Quaternion.Euler(0f, yaw, 0f);
			var leader = FindLastCarInLane(lane);
			if (leader != null)
			{
				var modelToLane = Matrix4x4.TRS(Vector3.zero, rotation, prefab.transform.localScale);
				float spawnFrontZ = positionZ + TrafficCar.GetZOffsets(modelBounds, modelToLane).x;
				if (!leader.HasSpawnGap(spawnFrontZ))
					continue;
			}

			SpawnInLane(prefab, lane, positionZ, rotation, leader);
			return;
		}
	}

	private TrafficCar FindLastCarInLane(int lane)
	{
		for (int i = activeCars.Count - 1; i >= 0; i--)
		{
			var traffic = activeCars[i];
			if (traffic != null && traffic.laneIndex == lane)
				return traffic;
		}
		return null;
	}

	private void SpawnInLane(GameObject prefab, int lane, float positionZ, Quaternion rotation, TrafficCar leader)
	{
		Vector3 pos = new Vector3(laneX[lane], 0f, positionZ);
		GameObject go = Instantiate(prefab, pos, rotation);
		var traffic = go.GetComponent<TrafficCar>();
		if (traffic == null)
			traffic = go.AddComponent<TrafficCar>();
		traffic.speed = Random.Range(minSpeed, maxSpeed);
		traffic.SetBodyColor(new Color(Random.value, Random.value, Random.value, 1f));
		if (playerHeadlights != null)
			playerHeadlights.CreateForTraffic(prefab, go);
		traffic.laneIndex = lane;
		traffic.Follow(leader);
		activeCars.Add(traffic);
	}
}
