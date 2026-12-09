using System;
using System.Collections.Generic;
using UnityEngine;

internal sealed class EnvironmentRoute
{
	internal enum Landscape { Meadow, Forest, Crops, Village, Town, Mountains }

	internal readonly struct Area
	{
		public readonly double Start, End;
		public readonly Landscape Kind;
		public readonly int Seed, Side, Variant;
		public readonly Branch? Turnoff;

		public Area(double start, double end, Landscape kind, int seed, int side, int variant, Branch? turnoff)
		{
			Start = start;
			End = end;
			Kind = kind;
			Seed = seed;
			Side = side;
			Variant = variant;
			Turnoff = turnoff;
		}
	}

	internal readonly struct Branch
	{
		public readonly double Distance;
		public readonly int Side, Bend;
		public readonly float OuterEdge;

		public Branch(double distance, int side, int bend, float outerEdge)
		{
			Distance = distance;
			Side = side;
			Bend = bend;
			OuterEdge = outerEdge;
		}

		public bool Reserves(double distance, float x, float margin) =>
			Side * x > OuterEdge - margin && Side * x < OuterEdge + 80f + margin &&
			Math.Abs(Distance - distance) < 27f + margin;
	}

	internal readonly struct Crossing
	{
		public readonly double Start, End;
		public readonly float OuterEdge;
		public readonly int Variant;

		public Crossing(double start, double end, float outerEdge, int variant)
		{
			Start = start;
			End = end;
			OuterEdge = outerEdge;
			Variant = variant;
		}
	}

	internal readonly struct Lighting
	{
		public readonly double Start, End;
		public readonly float Step, OuterEdge;
		public readonly bool Median;
		public readonly int TwilightGroup;

		public Lighting(double start, double end, float step, float outerEdge, bool median)
		{
			Start = start;
			End = end;
			Step = step;
			OuterEdge = outerEdge;
			Median = median;
			TwilightGroup = Mix(start.GetHashCode(), 0) & 3;
		}
	}

	private static readonly Landscape[] WeightedLandscapes =
	{
		Landscape.Meadow, Landscape.Meadow, Landscape.Forest, Landscape.Forest, Landscape.Forest,
		Landscape.Crops, Landscape.Crops, Landscape.Village, Landscape.Village, Landscape.Town, Landscape.Mountains
	};
	private readonly List<Area> areas = new();
	private readonly List<Crossing> crossings = new();
	private readonly List<Lighting> lighting = new();
	private readonly System.Random areaRandom, riverRandom, lightRandom;
	private readonly RoadRoute road;
	private readonly float tileLength, riverMinGap, riverMaxGap;
	private double nextArea = -100d;
	private double nextRoadRun;
	private double nextRiver;
	private Landscape previous;
	private bool first = true;

	public IReadOnlyList<Area> Areas => areas;
	public IReadOnlyList<Crossing> Crossings => crossings;
	public IReadOnlyList<Lighting> Lights => lighting;

	public EnvironmentRoute(RoadRoute road, int seed, float tileLength, float riverMinGap, float riverMaxGap)
	{
		this.road = road;
		this.tileLength = tileLength;
		this.riverMinGap = Mathf.Max(200f, riverMinGap);
		this.riverMaxGap = Mathf.Max(this.riverMinGap, riverMaxGap);
		areaRandom = new System.Random(Mix(seed, 1));
		riverRandom = new System.Random(Mix(seed, 2));
		lightRandom = new System.Random(Mix(seed, 3));
		nextRiver = 180d + riverRandom.NextDouble() * 760d;
	}

	public void PlanTo(double distance)
	{
		while (nextArea < distance)
		{
			Landscape kind;
			do
			{
				kind = WeightedLandscapes[areaRandom.Next(WeightedLandscapes.Length)];
			}
			while (first ? IsSettlement(kind) || kind == Landscape.Mountains
				: kind == previous || (IsSettlement(kind) && IsSettlement(previous)));

			(int minimum, int maximum) = kind switch
			{
				Landscape.Forest => (350, 901),
				Landscape.Village => (150, 351),
				Landscape.Town => (300, 701),
				Landscape.Mountains => (400, 1001),
				_ => (250, 701)
			};
			double end = nextArea + areaRandom.Next(minimum, maximum);
			PlanRoadTo(end);
			if (kind == Landscape.Village && IntersectsRiver(nextArea + 8d, end - 8d))
			{
				kind = previous == Landscape.Crops ? Landscape.Forest : Landscape.Crops;
				end = Math.Max(end, nextArea + (kind == Landscape.Forest ? 350d : 250d));
				PlanRoadTo(end);
			}
			int seed = areaRandom.Next();
			int side = areaRandom.Next(2) == 0 ? -1 : 1;
			int variant = areaRandom.Next(3);
			Branch? branch = PlanBranch(kind, nextArea, end, seed, side);
			areas.Add(new Area(nextArea, end, kind, seed, side, variant, branch));
			nextArea = end;
			previous = kind;
			first = false;
		}
	}

	public bool IsBridgeTile(double start)
	{
		foreach (Crossing crossing in crossings)
		{
			if (start >= crossing.Start && start < crossing.End)
				return true;
		}
		return false;
	}

	public bool Reserved(double distance, float x, float radius, Branch? branch)
	{
		if (IntersectsRiver(distance - radius, distance + radius))
			return true;
		if (branch.HasValue && branch.Value.Reserves(distance, x, radius))
			return true;
		foreach (Lighting interval in lighting)
		{
			if (!interval.Median && distance + radius >= interval.Start && distance - radius < interval.End &&
				Math.Abs(Math.Abs(x) - (interval.OuterEdge + 1.4f)) < radius + 1f)
				return true;
		}
		return false;
	}

	public void ForgetBefore(double distance)
	{
		areas.RemoveAll(area => area.End < distance);
		crossings.RemoveAll(crossing => crossing.End + 24d < distance);
		lighting.RemoveAll(interval => interval.End < distance);
	}

	private void PlanRoadTo(double distance)
	{
		while (nextRoadRun < distance)
		{
			RoadRun run = road.At(nextRoadRun);
			nextRoadRun = run.End;
			if (run.Layout.IsTransition)
				continue;

			float outerEdge = run.Sample(run.Start).OuterEdge;
			double bridgeStart = Math.Ceiling(Math.Max(nextRiver, run.Start + 46d) / tileLength) * tileLength;
			// Keep enough room for the widest crossing before its shared approaches.
			if (bridgeStart + 2d * tileLength <= run.End - 46d)
			{
				double end = bridgeStart + riverRandom.Next(1, 3) * tileLength;
				crossings.Add(new Crossing(bridgeStart, end, outerEdge, riverRandom.Next()));
				nextRiver = end + riverMinGap + riverRandom.NextDouble() * (riverMaxGap - riverMinGap);
			}

			RoadProfile profile = run.Layout.From;
			if (profile.LanesPerSide < 2 || run.Layout.Length < 206f || lightRandom.NextDouble() >= 0.72d)
				continue;

			int available = (int)run.Layout.Length - 96;
			int length = lightRandom.Next(110, Math.Min(235, available) + 1);
			double start = run.Start + lightRandom.Next(48, (int)run.Layout.Length - length - 47);
			bool median = profile.Divided && road.At(start).Sample(start).MedianHalfWidth >= 0.35f &&
				lightRandom.NextDouble() < 0.65d;
			if (!IntersectsRiver(start, start + length))
				lighting.Add(new Lighting(start, start + length, lightRandom.Next(28, 42), outerEdge, median));
		}
	}

	private Branch? PlanBranch(Landscape kind, double start, double end, int seed, int side)
	{
		if (kind != Landscape.Village && kind != Landscape.Crops && kind != Landscape.Forest)
			return null;
		var random = new System.Random(Mix(seed, 13));
		if (random.NextDouble() >= (kind == Landscape.Village ? 0.72d : 0.44d))
			return null;

		// Village turnoffs stay near the ends of the street to leave room for a row of homes.
		double firstOption = Math.Max(38d, start + 31d);
		double lastOption = end - 31d;
		if (kind == Landscape.Village)
			side = -side;
		double searchEnd = kind == Landscape.Village ? Math.Min(lastOption, firstOption + 52d) : lastOption;
		if (searchEnd < firstOption)
			return null;

		double candidate = firstOption + random.NextDouble() * (searchEnd - firstOption);
		for (int i = 0; i < 8; i++)
		{
			double z = i == 0 ? candidate : firstOption + (searchEnd - firstOption) * (i - 1) / 6d;
			RoadRun run = road.At(z);
			if (run.Layout.IsTransition || z - 27d < run.Start || z + 27d > run.End ||
				IntersectsRiver(z - 27d, z + 27d))
				continue;

			bool hasLamp = false;
			foreach (Lighting interval in lighting)
				hasLamp |= !interval.Median && z - 28d < interval.End && z + 28d > interval.Start;
			if (!hasLamp)
				return new Branch(z, side, random.Next(2) == 0 ? -1 : 1, run.Sample(z).OuterEdge);
		}
		return null;
	}

	private bool IntersectsRiver(double start, double end)
	{
		foreach (Crossing crossing in crossings)
		{
			if (end > crossing.Start - 24d && start < crossing.End + 24d)
				return true;
		}
		return false;
	}

	private static bool IsSettlement(Landscape kind) => kind == Landscape.Village || kind == Landscape.Town;

	internal static int Mix(int seed, int salt)
	{
		unchecked
		{
			uint hash = (uint)seed ^ ((uint)salt + 1u) * 0x9e3779b9u;
			hash ^= hash >> 16;
			hash *= 0x7feb352du;
			hash ^= hash >> 15;
			hash *= 0x846ca68bu;
			return (int)(hash ^ (hash >> 16));
		}
	}
}
