using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

[DefaultExecutionOrder(-100)]
public class RoadGenerator : MonoBehaviour
{
	[Header("References")]
	[SerializeField] private Transform car;

	[Header("Prefab mode")]
	[SerializeField] private GameObject roadSegmentPrefab;
	[SerializeField] private float segmentLength = 8f;
	[SerializeField] private int segmentsAhead = 10;
	[SerializeField] private float removeBehindDistance = 20f;

	[Header("Variable width")]
	[SerializeField] private bool variableWidth;
	[SerializeField] private int routeSeed;
	[SerializeField] private float minimumStraightLength = 350f;
	[SerializeField] private float maximumStraightLength = 650f;
	[SerializeField] private float transitionLength = 100f;
	[SerializeField] private Shader surfaceShader;
	[SerializeField] private Material fieldMaterial;
	[SerializeField] private Material asphaltMaterial;
	[SerializeField] private Material gravelMaterial;
	[SerializeField] private Material markingsMaterial;
	[SerializeField] private Material barrierMaterial;
	[SerializeField] private TrafficCarCatalog shoulderCarCatalog;

	[Header("Environment")]
	[SerializeField] private Shader environmentShader;
	[SerializeField] private DayNightCycle dayNightCycle;
	[SerializeField] [Min(200f)] private float minimumRiverGap = 1250f;
	[SerializeField] [Min(200f)] private float maximumRiverGap = 2450f;

	internal const float StreamingDistance = 825f;
	private const float TileLength = 25f;
	private const float VisibleBehind = 50f;
	private readonly Queue<(MeshFilter Filter, double Distance)> tiles = new();
	private readonly Stack<MeshFilter> tilePool = new();
	private readonly Dictionary<(int From, int To, int Tile, bool Bridge), Mesh> meshes = new();
	private readonly List<Material> generatedMaterials = new();
	private RoadRoute route;
	private RoadEnvironment scenery;
	private RoadShoulderObstacles shoulderObstacles;
	private Material[] surfaceMaterials;
	private float playerZ;
	private double nextTileDistance;

	internal double PlayerDistance { get; private set; }
	internal double PreviousPlayerDistance { get; private set; }
	internal float ScrollSpeed { get; private set; }
	internal float TrafficDespawnAheadZ => playerZ + StreamingDistance + TileLength;

	private readonly List<GameObject> activeSegments = new List<GameObject>();
	private CarController carController;

	private void Awake()
	{
		if (variableWidth)
			return;

		if (roadSegmentPrefab == null || car == null || segmentLength <= 0f ||
			float.IsNaN(segmentLength) || float.IsInfinity(segmentLength) || segmentsAhead <= 0)
		{
			Debug.LogError("[RoadGenerator] Assign the segment and car, a finite positive length, and a positive segment count.", this);
			enabled = false;
			return;
		}

		carController = car.GetComponent<CarController>();

		// Машина стоит на месте, поэтому все сегменты спавним относительно её фиксированной позиции.
		// Мировые координаты не улетают в бесконечность даже на очень поздних стадиях.
		float carZ = car.position.z;
		
		// Сначала спавним сегмент ПОД машиной (чтобы не проваливалась)
		SpawnSegment(carZ);
		
		// Затем segmentsAhead сегментов впереди
		float z = carZ + segmentLength;
		for (int i = 0; i < segmentsAhead; i++)
		{
			SpawnSegment(z);
			z += segmentLength;
		}
	}

	private void Start()
	{
		if (!variableWidth)
			return;

		if (car == null || !car.TryGetComponent(out carController) || surfaceShader == null)
		{
			Debug.LogError("[RoadGenerator] Variable width requires a player and a surface shader.", this);
			enabled = false;
			return;
		}

		playerZ = car.position.z;
		int seed = routeSeed == 0 ? System.Environment.TickCount : routeSeed;
		route = new RoadRoute(seed, TileLength,
			minimumStraightLength, maximumStraightLength, transitionLength);
		surfaceMaterials = new[]
		{
			Surface(fieldMaterial, new Color(0.34f, 0.42f, 0.23f)),
			Surface(asphaltMaterial, new Color(0.25f, 0.26f, 0.27f)),
			Surface(gravelMaterial, new Color(0.58f, 0.46f, 0.32f)),
			Surface(markingsMaterial, new Color(0.96f, 0.95f, 0.88f)),
			Surface(barrierMaterial, new Color(0.66f, 0.71f, 0.73f))
		};
		shoulderObstacles = new RoadShoulderObstacles(seed, TileLength, shoulderCarCatalog, surfaceShader);
		if (environmentShader != null)
		{
			scenery = new RoadEnvironment(transform, route, seed, TileLength, environmentShader, dayNightCycle,
				car.GetComponent<CarHeadlights>(), minimumRiverGap, maximumRiverGap);
		}
		nextTileDistance = -VisibleBehind;
		carController.BindRoad(this);
		DrawRoad(0d);
	}

	private Material Surface(Material assigned, Color color)
	{
		if (assigned != null)
			return assigned;
		var material = new Material(surfaceShader) { color = color };
		material.SetFloat("_Smoothness", 0.12f);
		generatedMaterials.Add(material);
		return material;
	}

	private void FixedUpdate()
	{
		if (route == null)
			return;
		PreviousPlayerDistance = PlayerDistance;
		ScrollSpeed = carController.ForwardSpeed;
		PlayerDistance += ScrollSpeed * Time.fixedDeltaTime;
	}

	private void Update()
	{
		if (route != null)
		{
			if (Time.fixedDeltaTime > 0f)
			{
				float interpolation = Mathf.Clamp01((Time.time - Time.fixedTime) / Time.fixedDeltaTime);
				DrawRoad(PreviousPlayerDistance + (PlayerDistance - PreviousPlayerDistance) * interpolation);
			}
			return;
		}

		if (car == null)
			return;

		float carZ = car.position.z;
		float scrollSpeed = carController != null ? carController.ForwardSpeed : 0f;
		float moveDelta = scrollSpeed * Time.deltaTime;

		// Двигаем всю дорогу навстречу машине (назад по Z). Сама машина стоит неподвижно.
		for (int i = activeSegments.Count - 1; i >= 0; i--)
		{
			var segment = activeSegments[i];
			if (segment == null)
			{
				activeSegments.RemoveAt(i);
				continue;
			}
			Vector3 pos = segment.transform.position;
			pos.z -= moveDelta;
			segment.transform.position = pos;
		}

		// Поддерживаем segmentsAhead сегментов впереди машины.
		float targetZ = carZ + segmentLength * segmentsAhead;
		float furthest = activeSegments.Count > 0 ? GetFurthestSegmentZ() : carZ;
		while (furthest < targetZ)
		{
			SpawnSegment(furthest + segmentLength);
			furthest += segmentLength;
		}

		RemoveOldSegment(carZ);
	}

	private void LateUpdate() => scenery?.UpdateLighting();

	internal double DistanceAt(float worldZ) => PlayerDistance + (worldZ - playerZ);
	internal RoadRun RunAt(double distance) => route.At(distance);
	internal bool HitsShoulderObstacle(double rear, double front, float minX, float maxX) =>
		shoulderObstacles != null && shoulderObstacles.Intersects(rear, front, minX, maxX);

	internal bool TryGetTrafficSpawn(float worldZ, float travelDistance, int lane, float requiredWidth, out float x,
		float minZ = -5f, float maxZ = 5f)
	{
		double distance = DistanceAt(worldZ);
		x = route.At(distance).Sample(distance).LaneX(lane);
		return route.FitsTrafficLane(distance + Mathf.Min(0f, travelDistance) + Mathf.Min(-5f, minZ),
			distance + Mathf.Max(0f, travelDistance) + Mathf.Max(5f, maxZ), lane, requiredWidth);
	}

	private void DrawRoad(double distance)
	{
		scenery?.Draw(distance, playerZ);
		while (tiles.Count > 0 && tiles.Peek().Distance + TileLength < distance - VisibleBehind)
		{
			MeshFilter filter = tiles.Dequeue().Filter;
			shoulderObstacles.RemoveTile(filter.transform);
			filter.gameObject.SetActive(false);
			tilePool.Push(filter);
		}

		while (nextTileDistance < distance + StreamingDistance)
		{
			RoadRun run = route.At(nextTileDistance);
			RoadLayout layout = run.Layout;
			float offset = layout.IsTransition ? (float)(nextTileDistance - run.Start) : 0f;
			bool bridge = scenery != null && scenery.IsBridgeTile(nextTileDistance);
			var key = (layout.From.Key, layout.To.Key, Mathf.RoundToInt(offset / TileLength), bridge);
			if (!meshes.TryGetValue(key, out Mesh mesh))
			{
				mesh = RoadSectionMesh.Build(layout, offset, TileLength, bridge);
				meshes.Add(key, mesh);
			}

			MeshFilter filter = tilePool.Count > 0 ? tilePool.Pop() : CreateTile();
			filter.sharedMesh = mesh;
			filter.transform.position = new Vector3(0f, 0f, playerZ + (float)(nextTileDistance - distance));
			shoulderObstacles.AddTile(filter.transform, nextTileDistance, run);
			filter.gameObject.SetActive(true);
			tiles.Enqueue((filter, nextTileDistance));
			nextTileDistance += TileLength;
		}

		foreach (var tile in tiles)
			tile.Filter.transform.position = new Vector3(0f, 0f, playerZ + (float)(tile.Distance - distance));

		route.ForgetBefore(distance - VisibleBehind - TileLength * 2f);
	}

	private MeshFilter CreateTile()
	{
		var tile = new GameObject("Road section", typeof(MeshFilter), typeof(MeshRenderer));
		tile.transform.SetParent(transform, false);
		var renderer = tile.GetComponent<MeshRenderer>();
		renderer.sharedMaterials = surfaceMaterials;
		renderer.shadowCastingMode = ShadowCastingMode.Off;
		return tile.GetComponent<MeshFilter>();
	}

	private void OnDestroy()
	{
		scenery?.Dispose();
		shoulderObstacles?.Dispose();
		foreach (Mesh mesh in meshes.Values)
			Destroy(mesh);
		foreach (Material material in generatedMaterials)
			Destroy(material);
	}

	private float GetFurthestSegmentZ()
	{
		float furthest = float.MinValue;
		foreach (var segment in activeSegments)
		{
			if (segment != null && segment.transform.position.z > furthest)
				furthest = segment.transform.position.z;
		}
		return furthest;
	}

	private void SpawnSegment(float z)
	{
		Vector3 position = new Vector3(0f, 0f, z);
		GameObject segment = Instantiate(roadSegmentPrefab, position, Quaternion.identity);
		segment.transform.SetParent(transform, worldPositionStays: true);
		segment.name = "RoadSegment_" + z;
		activeSegments.Add(segment);
	}

	private void RemoveOldSegment(float carZ)
	{
		for (int i = activeSegments.Count - 1; i >= 0; i--)
		{
			var segment = activeSegments[i];
			if (segment == null)
			{
				activeSegments.RemoveAt(i);
				continue;
			}
			if (segment.transform.position.z < carZ - removeBehindDistance)
			{
				activeSegments.RemoveAt(i);
				Destroy(segment);
			}
		}
	}
}
