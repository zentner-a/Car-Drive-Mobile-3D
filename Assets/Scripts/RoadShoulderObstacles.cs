using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

internal sealed class RoadShoulderObstacles : IDisposable
{
	private const int TilesBetweenObstacles = 3;
	private const float EdgeClearance = 0.15f;

	private struct Obstacle
	{
		public GameObject Visual;
		public float MinX, MaxX;
		public double Start, End;
	}

	private readonly int seed;
	private readonly float tileLength;
	private readonly TrafficCarCatalog cars;
	private readonly Material orange, white, dark;
	private readonly Mesh cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
	private readonly Dictionary<Transform, Obstacle> active = new();

	public RoadShoulderObstacles(int seed, float tileLength, TrafficCarCatalog cars, Shader shader)
	{
		this.seed = seed;
		this.tileLength = tileLength;
		this.cars = cars;
		orange = Material(shader, new Color(0.95f, 0.25f, 0.04f));
		white = Material(shader, new Color(0.95f, 0.95f, 0.9f));
		dark = Material(shader, new Color(0.16f, 0.16f, 0.16f));
	}

	private static Material Material(Shader shader, Color color)
	{
		var material = new Material(shader) { color = color };
		material.SetFloat("_Smoothness", 0.12f);
		return material;
	}

	public void AddTile(Transform tile, double tileStart, RoadRun run)
	{
		long tileIndex = (long)Math.Round(tileStart / tileLength);
		if (tileIndex < 0 || tileIndex % TilesBetweenObstacles != 0 ||
			(run.Layout.From.AsphaltShoulderWidth == 0f && run.Layout.To.AsphaltShoulderWidth == 0f))
			return;

		long eventIndex = tileIndex / TilesBetweenObstacles;
		int side = (eventIndex & 1) == 0 ? 1 : -1;
		bool brokenCar = (eventIndex & 2) == 0;
		double distance = tileStart + tileLength * 0.5f;
		GameObject model = null;
		Quaternion rotation = Quaternion.identity;
		Vector3 rotatedCenter = Vector3.zero;
		float halfWidth = 0.9f;
		float halfLength = 0.25f;
		float signOffset = 0f;

		if (brokenCar)
		{
			if (cars == null || cars.Models.Count == 0)
				return;
			var random = new System.Random(unchecked(seed ^ (int)tileIndex * 73856093));
			model = cars.Models[random.Next(cars.Models.Count)];
			if (model == null || !CarHitbox.TryGetModelBounds(model.transform, out Bounds modelBounds))
				return;
			rotation = Quaternion.Euler(0f, (side < 0 ? 180f : 0f) + (random.Next(2) == 0 ? -3f : 3f), 0f);
			Matrix4x4 matrix = Matrix4x4.TRS(Vector3.zero, rotation, model.transform.localScale);
			rotatedCenter = matrix.MultiplyPoint3x4(modelBounds.center);
			Vector3 extents = modelBounds.extents;
			halfWidth = Mathf.Abs(matrix.m00) * extents.x + Mathf.Abs(matrix.m01) * extents.y + Mathf.Abs(matrix.m02) * extents.z;
			halfLength = Mathf.Abs(matrix.m20) * extents.x + Mathf.Abs(matrix.m21) * extents.y + Mathf.Abs(matrix.m22) * extents.z;
			signOffset = -side * (halfLength + 2f);
		}

		float minOffset = Mathf.Min(-halfLength, signOffset - 0.2f);
		float maxOffset = Mathf.Max(halfLength, signOffset + 0.2f);
		if (minOffset < -tileLength * 0.5f || maxOffset > tileLength * 0.5f ||
			CrossesBarrier(run, side, distance + minOffset, distance + maxOffset))
			return;

		float inner = 0f;
		float outer = float.PositiveInfinity;
		int samples = Mathf.Max(1, Mathf.CeilToInt((maxOffset - minOffset) * 2f));
		for (int i = 0; i <= samples; i++)
		{
			RoadCrossSection section = run.Sample(distance + Mathf.Lerp(minOffset, maxOffset, i / (float)samples));
			inner = Mathf.Max(inner, section.DrivingHalfWidth + halfWidth + EdgeClearance);
			outer = Mathf.Min(outer, section.DrivingHalfWidth + section.AsphaltShoulderWidth - halfWidth - EdgeClearance);
		}
		if (inner > outer)
			return;

		float x = side * (inner + outer) * 0.5f;
		var visual = new GameObject(brokenCar ? "Broken down car" : "Shoulder roadblock");
		visual.transform.SetParent(tile, false);
		visual.transform.localPosition = new Vector3(x, 0f, tileLength * 0.5f);
		if (brokenCar)
		{
			GameObject instance = Object.Instantiate(model, visual.transform);
			instance.transform.localRotation = rotation;
			instance.transform.localPosition = new Vector3(-rotatedCenter.x, 0f, -rotatedCenter.z);
			WarningSign(visual.transform, signOffset);
		}
		else
		{
			Roadblock(visual.transform);
		}
		active.Add(tile, new Obstacle
		{
			Visual = visual,
			MinX = x - halfWidth,
			MaxX = x + halfWidth,
			Start = distance - halfLength,
			End = distance + halfLength
		});
	}

	private static bool CrossesBarrier(RoadRun run, int side, double start, double end)
	{
		float closing = run.Layout.ClosingBarrierOffset;
		float entry = run.Layout.MedianEntryOffset;
		return (closing >= 0f && start <= run.Start + closing + 1f && end >= run.Start + closing - 1f) ||
			(side < 0 && entry >= 0f && start <= run.Start + entry + 1f && end >= run.Start + entry - 1f);
	}

	private void Roadblock(Transform parent)
	{
		Box(parent, new Vector3(-0.65f, 0.38f, 0f), new Vector3(0.14f, 0.76f, 0.22f), dark);
		Box(parent, new Vector3(0.65f, 0.38f, 0f), new Vector3(0.14f, 0.76f, 0.22f), dark);
		Box(parent, new Vector3(-0.65f, 0.04f, 0f), new Vector3(0.28f, 0.08f, 0.5f), dark);
		Box(parent, new Vector3(0.65f, 0.04f, 0f), new Vector3(0.28f, 0.08f, 0.5f), dark);
		Box(parent, new Vector3(0f, 0.68f, 0f), new Vector3(1.8f, 0.33f, 0.18f), orange);
		for (int i = -1; i <= 1; i++)
			Box(parent, new Vector3(i * 0.52f, 0.68f, -0.1f), new Vector3(0.22f, 0.33f, 0.03f), white);
	}

	private void WarningSign(Transform parent, float z)
	{
		Box(parent, new Vector3(0f, 0.06f, z), new Vector3(0.62f, 0.12f, 0.3f), dark);
		Box(parent, new Vector3(0f, 0.16f, z), new Vector3(0.58f, 0.08f, 0.08f), orange);
		Box(parent, new Vector3(-0.15f, 0.39f, z), new Vector3(0.08f, 0.55f, 0.08f), orange, -30f);
		Box(parent, new Vector3(0.15f, 0.39f, z), new Vector3(0.08f, 0.55f, 0.08f), orange, 30f);
	}

	private void Box(Transform parent, Vector3 position, Vector3 size, Material material, float angle = 0f)
	{
		var box = new GameObject("Shoulder prop", typeof(MeshFilter), typeof(MeshRenderer));
		box.transform.SetParent(parent, false);
		box.transform.localPosition = position;
		box.transform.localRotation = Quaternion.Euler(0f, 0f, angle);
		box.transform.localScale = size;
		box.GetComponent<MeshFilter>().sharedMesh = cube;
		box.GetComponent<MeshRenderer>().sharedMaterial = material;
	}

	public bool Intersects(double rear, double front, float minX, float maxX)
	{
		foreach (Obstacle obstacle in active.Values)
			if (rear <= obstacle.End && front >= obstacle.Start && minX <= obstacle.MaxX && maxX >= obstacle.MinX)
				return true;
		return false;
	}

	public void RemoveTile(Transform tile)
	{
		if (!active.Remove(tile, out Obstacle obstacle))
			return;
		obstacle.Visual.SetActive(false);
		Object.Destroy(obstacle.Visual);
	}

	public void Dispose()
	{
		Object.Destroy(orange);
		Object.Destroy(white);
		Object.Destroy(dark);
	}
}
