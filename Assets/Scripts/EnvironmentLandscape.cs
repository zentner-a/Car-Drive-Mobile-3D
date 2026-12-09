using System;
using UnityEngine;

internal sealed class EnvironmentLandscape
{
	internal const float HalfWidth = 455f;
	internal const float Ground = -0.05f;
	private static readonly Color32 Pasture = new Color32(90, 108, 57, 0);
	private static readonly Color32 Soil = new Color32(133, 109, 66, 0);
	private static readonly Color32[] CropRows =
	{
		new Color32(122, 130, 54, 0), new Color32(97, 123, 51, 0), new Color32(173, 149, 65, 0)
	};
	private readonly RoadRoute road;
	private readonly EnvironmentRoute route;
	private readonly float tileLength;

	public EnvironmentLandscape(RoadRoute road, EnvironmentRoute route, float tileLength)
	{
		this.road = road;
		this.route = route;
		this.tileLength = tileLength;
	}

	public void Build(EnvironmentMesh mesh, double start, double end, bool details)
	{
		if (!details)
		{
			for (double z = start; z < end; z += tileLength)
			{
				if (route.IsBridgeTile(z))
					continue;
				Strip(mesh, -HalfWidth, -RoadSectionMesh.GroundExtent, (float)(z - start), (float)(z - start + tileLength), Ground, Pasture);
				Strip(mesh, RoadSectionMesh.GroundExtent, HalfWidth, (float)(z - start), (float)(z - start + tileLength), Ground, Pasture);
			}
		}

		foreach (EnvironmentRoute.Area area in route.Areas)
		{
			if (area.End <= start || area.Start >= end)
				continue;
			DrawArea(mesh, area, start, end, details);
			if (!details && area.Turnoff is EnvironmentRoute.Branch turnoff && turnoff.Distance >= start && turnoff.Distance < end)
				EnvironmentRoadside.Branch(mesh, (float)(turnoff.Distance - start), turnoff.OuterEdge, turnoff.Side, turnoff.Bend);
		}

		if (!details)
		{
			foreach (EnvironmentRoute.Crossing crossing in route.Crossings)
			{
				if (crossing.Start >= start && crossing.Start < end)
					EnvironmentRoadside.River(mesh, (float)(crossing.Start - start), (float)(crossing.End - start),
						crossing.OuterEdge, HalfWidth, crossing.Variant);
			}
			foreach (EnvironmentRoute.Lighting interval in route.Lights)
			{
				for (double z = interval.Start; z < interval.End; z += interval.Step)
				{
					if (z >= start && z < end)
						EnvironmentRoadside.Lamp(mesh, (float)(z - start), interval.OuterEdge, interval.Median, interval.TwilightGroup);
				}
			}
		}
	}

	private void DrawArea(EnvironmentMesh mesh, EnvironmentRoute.Area area, double start, double end, bool details)
	{
		switch (area.Kind)
		{
			case EnvironmentRoute.Landscape.Forest when !details:
				Trees(mesh, area, start, end, true);
				break;
			case EnvironmentRoute.Landscape.Crops:
				Field(mesh, area, start, end, details);
				break;
			case EnvironmentRoute.Landscape.Village when !details:
				Village(mesh, area, start, end);
				break;
			case EnvironmentRoute.Landscape.Town when !details:
				Town(mesh, area, start, end);
				break;
			case EnvironmentRoute.Landscape.Mountains when !details:
				Mountains(mesh, area, start, end);
				break;
			case EnvironmentRoute.Landscape.Meadow when !details:
				Trees(mesh, area, start, end, false);
				break;
		}

		if (details)
		{
			Grass(mesh, area, start, end);
			return;
		}
		if ((area.Kind == EnvironmentRoute.Landscape.Crops || area.Kind == EnvironmentRoute.Landscape.Meadow) &&
			(area.Seed & 3) < 2)
			Windbreak(mesh, area, start, end);
	}

	private void Trees(EnvironmentMesh mesh, EnvironmentRoute.Area area, double start, double end, bool forest)
	{
		float step = forest ? 9f : 28f;
		for (int i = FirstRow(area, start, step); area.Start + i * step < end + step; i++)
		{
			double row = area.Start + i * step;
			int count = forest ? 12 : 2;
			for (int column = 0; column < count; column++)
			{
				var random = RandomAt(area, i, column);
				double z = row + random.NextDouble() * step;
				double toEdge = Math.Min(z - area.Start, area.End - z);
				if (z < start || z >= end || toEdge < 7d)
					continue;
				float density = Mathf.Lerp(0.30f, 0.96f, Mathf.Clamp01((float)toEdge / 57f));
				if (random.NextDouble() > (forest ? density : 0.61f))
					continue;
				float x = EdgeAt(z) + (forest ? 8f + (column / 2) * 13f : 18f) + Range(random, 0f, 12f);
				x *= (column & 1) == 0 ? -1f : 1f;
				float height = forest ? Range(random, 6f, 14f) : Range(random, 1.4f, 4.7f);
				if (route.Reserved(z, x, 4f, area.Turnoff))
					continue;
				bool pine = forest && random.Next(5) < (area.Variant == 0 ? 5 : area.Variant == 1 ? 0 : 3);
				EnvironmentScenery.Tree(mesh, Point(x, z, start), height, pine, random.Next(2048));
			}
		}
	}

	private void Grass(EnvironmentMesh mesh, EnvironmentRoute.Area area, double start, double end)
	{
		const float step = 3.8f;
		for (int i = FirstRow(area, start, step); area.Start + i * step < end + step; i++)
		{
			double row = area.Start + i * step;
			for (int clump = 0; clump < 6; clump++)
			{
				var random = RandomAt(area, i, 16 + clump);
				double z = row + random.NextDouble() * step;
				if (z < start || z >= end || z >= area.End)
					continue;
				float x = EdgeAt(z) + 0.8f + Range(random, 0f, 27f);
				x *= clump < 3 ? -1f : 1f;
				if (area.Kind == EnvironmentRoute.Landscape.Crops && area.Side * x >= 21f)
					continue;
				float density = 0.57f + 0.33f * Mathf.Sin(i * 0.41f + x * 0.19f);
				if (random.NextDouble() < density && !route.Reserved(z, x, 0.7f, area.Turnoff) &&
					(area.Kind != EnvironmentRoute.Landscape.Village || Mathf.Abs(x) < EdgeAt(z) + 7f))
				{
					EnvironmentScenery.Grass(mesh, Point(x, z, start), Range(random, 0.35f, 0.9f), random.Next(2048));
				}
			}
		}
	}

	private void Field(EnvironmentMesh mesh, EnvironmentRoute.Area area, double start, double end, bool details)
	{
		const float inner = 21f;
		const int rows = 13;
		const float rowWidth = 3.4f;
		const double step = 3.1d;
		double first = area.Start + 12d;
		double last = area.End - 12d;
		if (!details)
		{
			for (double tile = start; tile < end; tile += tileLength)
			{
				double a = Math.Max(tile, first);
				double b = Math.Min(tile + tileLength, last);
				if (a >= b || route.IsBridgeTile(tile))
					continue;
				Strip(mesh, area.Side * inner, area.Side * (inner + rows * rowWidth),
					(float)(a - start), (float)(b - start), -0.045f, Soil);
				for (int row = 0; row < rows; row++)
				{
					float x = area.Side * (inner + (row + 0.5f) * rowWidth);
					Strip(mesh, x - 0.70f, x + 0.70f, (float)(a - start), (float)(b - start), -0.043f, CropRows[area.Variant]);
				}
			}
			return;
		}

		int firstIndex = Math.Max(0, (int)Math.Floor((start - first) / step) - 1);
		double limit = Math.Min(end, last);
		for (int i = firstIndex; first + i * step < limit; i++)
		{
			double z = first + i * step;
			if (z < start)
				continue;
			for (int row = 0; row < rows; row++)
			{
				float x = area.Side * (inner + (row + 0.5f) * rowWidth);
				if (!route.Reserved(z, x, 0.7f, area.Turnoff))
					EnvironmentScenery.Crop(mesh, Point(x, z, start), area.Variant, EnvironmentRoute.Mix(area.Seed, i * rows + row));
			}
		}
	}

	private void Windbreak(EnvironmentMesh mesh, EnvironmentRoute.Area area, double start, double end)
	{
		const float step = 8f;
		for (int i = FirstRow(area, start, step); area.Start + i * step < end; i++)
		{
			double z = area.Start + i * step;
			if (z < start || z < area.Start + 28d || z >= area.End - 28d)
				continue;
			float x = area.Side * (area.Kind == EnvironmentRoute.Landscape.Crops ? 69f : 39f);
			if (!route.Reserved(z, x, 3f, area.Turnoff))
				EnvironmentScenery.Tree(mesh, Point(x, z, start), 6.6f, false, EnvironmentRoute.Mix(area.Seed, i));
		}
	}

	private void Village(EnvironmentMesh mesh, EnvironmentRoute.Area area, double start, double end)
	{
		const float step = 19f;
		for (int i = FirstRow(area, start, step); area.Start + i * step < end + step; i++)
		{
			double row = area.Start + i * step;
			var random = RandomAt(area, i, 0);
			double z = row + Range(random, 0f, 3f);
			if (z < start || z >= end || z < area.Start + 17d || z >= area.End - 14d)
				continue;
			HouseAt(mesh, area, start, z, area.Side, random);
			if (area.Variant != 0 && (i % 3) != 0)
				HouseAt(mesh, area, start, z, -area.Side, random);
		}
	}

	private void HouseAt(EnvironmentMesh mesh, EnvironmentRoute.Area area, double start, double z,
		int side, System.Random random)
	{
		float edge = Mathf.Max(EdgeAt(z), EdgeAt(z - 6d), EdgeAt(z + 6d));
		float x = side * (edge + Range(random, 12.5f, 18f));
		if (!route.Reserved(z, x, 7f, area.Turnoff))
		{
			EnvironmentScenery.House(mesh, Point(x, z, start), side, random.Next(2048));
			float gardenX = x + 8f * side;
			Strip(mesh, gardenX - 3f, gardenX + 3f, (float)(z - start - 4d), (float)(z - start + 4d),
				-0.035f, Soil);
		}
	}

	private void Town(EnvironmentMesh mesh, EnvironmentRoute.Area area, double start, double end)
	{
		const float step = 79f;
		for (int i = FirstRow(area, start, step); area.Start + i * step < end + step; i++)
		{
			double row = area.Start + i * step;
			for (int block = 0; block < 5; block++)
			{
				var random = RandomAt(area, i, block);
				double z = row + (block % 2) * 34d + Range(random, 11f, 21f);
				if (z < start || z >= end || z < area.Start + 25d || z >= area.End - 28d)
					continue;
				float x = area.Side * (182f + area.Variant * 8f + (block / 2) * 36f + Range(random, -4f, 4f));
				if (!route.Reserved(z, x, 16f, null))
					EnvironmentScenery.Apartment(mesh, Point(x, z, start), Range(random, 13f, 23f), Range(random, 17f, 29f),
						random.Next(4, 13), random.Next(2048));
			}
		}
	}

	private void Mountains(EnvironmentMesh mesh, EnvironmentRoute.Area area, double start, double end)
	{
		const float step = 90f;
		for (int i = FirstRow(area, start, step); area.Start + i * step < end + step; i++)
		{
			double row = area.Start + i * step;
			var random = new System.Random(EnvironmentRoute.Mix(area.Seed, i));
			double z = row + 9d;
			double room = Math.Min(z - area.Start, area.End - z);
			if (z < start || z >= end || room < 68d)
				continue;
			float depth = Math.Min((float)room * 2f, Range(random, 155f, 231f));
			float x = area.Side * Range(random, 151f, 220f);
			if (!route.Reserved(z, x, depth * 0.5f, null))
				EnvironmentScenery.Mountain(mesh, Point(x, z, start), Range(random, 144f, 217f), depth,
					Range(random, 30f, 79f), random.Next(2048));
		}
	}

	private float EdgeAt(double distance) => road.At(distance).Sample(distance).OuterEdge;

	private static int FirstRow(EnvironmentRoute.Area area, double start, float step) =>
		Math.Max(0, (int)Math.Floor((start - area.Start) / step) - 1);

	private static Vector3 Point(float x, double distance, double start) => new Vector3(x, Ground, (float)(distance - start));

	private static float Range(System.Random random, float min, float max) =>
		min + (float)random.NextDouble() * (max - min);

	private static System.Random RandomAt(EnvironmentRoute.Area area, int row, int column) =>
		new System.Random(EnvironmentRoute.Mix(area.Seed, row * 32 + column));

	private static void Strip(EnvironmentMesh mesh, float x0, float x1, float z0, float z1, float y, Color32 color)
	{
		float left = Mathf.Min(x0, x1);
		float right = Mathf.Max(x0, x1);
		mesh.Quad(new Vector3(left, y, z0), new Vector3(left, y, z1),
			new Vector3(right, y, z1), new Vector3(right, y, z0), color);
	}
}
