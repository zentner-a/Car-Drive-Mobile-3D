using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

internal sealed class RoadEnvironment : IDisposable
{
	private const float ChunkLength = 100f;
	private const float VisibleBehind = 140f;
	private const float DetailAhead = 340f;
	private static readonly int NightFactorId = Shader.PropertyToID("_NightFactor");
	private static readonly int LampFadesId = Shader.PropertyToID("_LampFades");
	private static readonly int AmbientId = Shader.PropertyToID("_EnvironmentAmbient");
	private static readonly int DetailId = Shader.PropertyToID("_DetailFade");

	private sealed class Chunk
	{
		public readonly Transform Transform;
		public readonly Mesh Mesh;
		public double Start;

		public Chunk(Transform parent, Material material, string name)
		{
			var obj = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
			Transform = obj.transform;
			Transform.SetParent(parent, false);
			Mesh = new Mesh { name = name };
			obj.GetComponent<MeshFilter>().sharedMesh = Mesh;
			MeshRenderer renderer = obj.GetComponent<MeshRenderer>();
			renderer.sharedMaterial = material;
			renderer.shadowCastingMode = ShadowCastingMode.Off;
			renderer.lightProbeUsage = LightProbeUsage.Off;
			renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
			renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
		}
	}

	private readonly Transform root;
	private readonly DayNightCycle cycle;
	private readonly CarHeadlights playerHeadlights;
	private readonly EnvironmentRoute route;
	private readonly EnvironmentLandscape landscape;
	private readonly Material surface, detailSurface;
	private readonly EnvironmentMesh geometry = new();
	private readonly Queue<Chunk> scenery = new(), details = new();
	private readonly Stack<Chunk> sceneryPool = new(), detailPool = new();
	private readonly List<Light> lamps = new();
	private double nextScenery = -ChunkLength;
	private double nextDetail = -ChunkLength;
	private double lastDistance;
	private float playerZ;

	public RoadEnvironment(Transform parent, RoadRoute road, int seed, float tileLength, Shader shader,
		DayNightCycle cycle, CarHeadlights playerHeadlights, float minimumRiverGap, float maximumRiverGap)
	{
		root = new GameObject("Procedural roadside environment").transform;
		root.SetParent(parent, false);
		this.cycle = cycle;
		this.playerHeadlights = playerHeadlights;
		route = new EnvironmentRoute(road, seed, tileLength, minimumRiverGap, maximumRiverGap);
		landscape = new EnvironmentLandscape(road, route, tileLength);
		surface = new Material(shader) { name = "Scenery vertex colours" };
		detailSurface = new Material(shader) { name = "Grass and crops vertex colours" };
		detailSurface.SetFloat(DetailId, 1f);
	}

	public bool IsBridgeTile(double start) => route.IsBridgeTile(start);

	public void Draw(double distance, float originZ)
	{
		lastDistance = distance;
		playerZ = originZ;
		double start = distance - VisibleBehind;
		double end = distance + RoadGenerator.StreamingDistance;
		route.PlanTo(end + ChunkLength);
		Stream(scenery, sceneryPool, start, end, ref nextScenery, false);
		if (Stream(details, detailPool, start, distance + DetailAhead, ref nextDetail, true))
			route.ForgetBefore(start - ChunkLength);
	}

	public void UpdateLighting()
	{
		float night = cycle == null ? 0f : cycle.NightFactor;
		float headlightThreshold = playerHeadlights == null ? 0f : playerHeadlights.NightAngleThreshold;
		Vector4 lampFades = cycle == null ? Vector4.zero : LampFades(cycle.SunElevation - headlightThreshold);
		Color ambient = RenderSettings.ambientLight;
		surface.SetFloat(NightFactorId, night);
		surface.SetVector(LampFadesId, lampFades);
		detailSurface.SetFloat(NightFactorId, night);
		surface.SetColor(AmbientId, ambient);
		detailSurface.SetColor(AmbientId, ambient);
		UpdateLamps(lampFades);
	}

	private static Vector4 LampFades(float relativeElevation) => new Vector4(
		LampFade(relativeElevation, 1.2f), LampFade(relativeElevation, 0.4f),
		LampFade(relativeElevation, -0.4f), LampFade(relativeElevation, -1.2f));

	private static float LampFade(float relativeElevation, float offset) =>
		Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(offset + 0.5f, offset - 0.5f, relativeElevation));

	private bool Stream(Queue<Chunk> active, Stack<Chunk> pool, double start, double end, ref double next, bool detail)
	{
		while (active.Count > 0 && active.Peek().Start + ChunkLength < start)
		{
			Chunk old = active.Dequeue();
			old.Transform.gameObject.SetActive(false);
			pool.Push(old);
		}

		bool added = next < end;
		// Catch up without building geometry outside the active window after a skipped interval.
		if (next + ChunkLength < start)
			next = Math.Floor(start / ChunkLength) * ChunkLength;
		while (next < end)
		{
			geometry.Clear();
			landscape.Build(geometry, next, next + ChunkLength, detail);
			if (!geometry.IsEmpty)
			{
				Chunk chunk = pool.Count != 0 ? pool.Pop()
					: new Chunk(root, detail ? detailSurface : surface, detail ? "Roadside detail" : "Landscape section");
				chunk.Start = next;
				geometry.Build(chunk.Mesh);
				Place(chunk);
				chunk.Transform.gameObject.SetActive(true);
				active.Enqueue(chunk);
			}
			next += ChunkLength;
		}
		foreach (Chunk chunk in active)
			Place(chunk);
		return added;
	}

	private void Place(Chunk chunk) =>
		chunk.Transform.position = new Vector3(0f, 0f, playerZ + (float)(chunk.Start - lastDistance));

	private void UpdateLamps(Vector4 lampFades)
	{
		int used = 0;
		if (lampFades != Vector4.zero)
		{
			const float lampsBehind = 51f;
			const float lampsAhead = RoadGenerator.StreamingDistance;
			double start = lastDistance - lampsBehind;
			double end = lastDistance + lampsAhead;
			foreach (EnvironmentRoute.Lighting interval in route.Lights)
			{
				float brightness = lampFades[interval.TwilightGroup];
				if (interval.Start >= end || interval.End <= start || brightness <= 0f)
					continue;

				double first = interval.Start + Math.Ceiling(Math.Max(0d, start - interval.Start) / interval.Step) * interval.Step;
				double limit = Math.Min(interval.End, end);
				for (double z = first; z < limit; z += interval.Step)
				{
					float offset = (float)(z - lastDistance);
					float fade = offset < 0f ? Mathf.InverseLerp(-lampsBehind, -32f, offset)
						: Mathf.InverseLerp(lampsAhead, Mathf.Max(0f, lampsAhead - ChunkLength), offset);
					used = PlaceLampPair(used, interval, playerZ + offset, brightness * Mathf.SmoothStep(0f, 1f, fade));
				}
			}
		}
		for (int i = used; i < lamps.Count; i++)
			lamps[i].enabled = false;
	}

	private int PlaceLampPair(int index, EnvironmentRoute.Lighting interval, float z, float brightness)
	{
		for (int side = -1; side <= 1; side += 2)
		{
			if (index == lamps.Count)
				lamps.Add(CreateLight());
			Light light = lamps[index++];
			float x = side * (interval.Median ? EnvironmentRoadside.LampReach
				: interval.OuterEdge + 1.4f - EnvironmentRoadside.LampReach);
			var target = new Vector3(side * interval.OuterEdge * 0.53f, 0f, z);
			var position = new Vector3(x, EnvironmentRoadside.LampHeight - 0.25f, z);
			light.transform.SetPositionAndRotation(position, Quaternion.LookRotation(target - position, Vector3.forward));
			light.intensity = 7f * brightness;
			light.enabled = true;
		}
		return index;
	}

	private Light CreateLight()
	{
		var obj = new GameObject("Road lamp beam", typeof(Light));
		obj.transform.SetParent(root, false);
		Light light = obj.GetComponent<Light>();
		light.type = LightType.Spot;
		light.shadows = LightShadows.None;
		light.range = 34f;
		light.spotAngle = 132f;
		light.innerSpotAngle = 86f;
		light.color = new Color(1f, 0.79f, 0.53f);
		return light;
	}

	public void Dispose()
	{
		foreach (Chunk chunk in scenery)
			Object.Destroy(chunk.Mesh);
		foreach (Chunk chunk in details)
			Object.Destroy(chunk.Mesh);
		foreach (Chunk chunk in sceneryPool)
			Object.Destroy(chunk.Mesh);
		foreach (Chunk chunk in detailPool)
			Object.Destroy(chunk.Mesh);
		Object.Destroy(surface);
		Object.Destroy(detailSurface);
		if (root != null)
			Object.Destroy(root.gameObject);
	}
}
