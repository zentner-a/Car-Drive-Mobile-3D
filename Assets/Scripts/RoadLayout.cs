using System;
using System.Collections.Generic;
using UnityEngine;

internal readonly struct RoadProfile
{
	public int LanesPerSide { get; }
	public bool Divided { get; }
	public int Key => LanesPerSide * 2 + (Divided ? 1 : 0);
	public float GravelWidth => LanesPerSide == 1 ? RoadLayout.LaneWidth : 0f;
	public float AsphaltShoulderWidth => Divided ? RoadLayout.LaneWidth : 0f;
	public bool HasShoulder => GravelWidth + AsphaltShoulderWidth > 0f;

	public RoadProfile(int lanesPerSide, bool divided)
	{
		LanesPerSide = lanesPerSide;
		Divided = divided;
	}
}

internal readonly struct RoadCrossSection
{
	public float MedianHalfWidth { get; }
	public float DrivingHalfWidth { get; }
	public float GravelWidth { get; }
	public float AsphaltShoulderWidth { get; }
	public bool HasMedianBarrier { get; }
	public int MaxLane { get; }
	public float OuterEdge => DrivingHalfWidth + GravelWidth + AsphaltShoulderWidth;
	private readonly int sharedOuterLane;

	public RoadCrossSection(float median, float driving, float gravel, float asphalt, bool barrier, int maxLane, int sharedOuterLane)
	{
		MedianHalfWidth = median;
		DrivingHalfWidth = driving;
		GravelWidth = gravel;
		AsphaltShoulderWidth = asphalt;
		HasMedianBarrier = barrier;
		MaxLane = maxLane;
		this.sharedOuterLane = sharedOuterLane;
	}

	public float LaneX(int lane)
	{
		int number = Mathf.Abs(lane);
		float center = number == RoadLayout.Shoulder
			? (DrivingHalfWidth + OuterEdge) * 0.5f
			: MedianHalfWidth + (number - 0.5f) * RoadLayout.LaneWidth;
		return lane > 0 ? center : -center;
	}

	public bool FitsLane(int lane, float width)
	{
		int number = Mathf.Abs(lane);
		if (number == RoadLayout.Shoulder)
			return GravelWidth + AsphaltShoulderWidth >= width;
		return number > 0 && number <= MaxLane && Mathf.Abs(LaneX(lane)) + width * 0.5f <= DrivingHalfWidth + 0.001f;
	}

	private bool SharesOuterTrack(int slot)
	{
		int number = Mathf.Abs(slot);
		return sharedOuterLane != 0 && (number == sharedOuterLane || number == RoadLayout.Shoulder);
	}

	public float PlayerSlotX(int slot) => SharesOuterTrack(slot)
		? LaneX(slot > 0 ? sharedOuterLane : -sharedOuterLane)
		: LaneX(slot);

	public int ResolvePlayerSlot(int slot)
	{
		if (!SharesOuterTrack(slot))
			return slot;

		// A lane can change surface while keeping the same steering target.
		int track = DrivingHalfWidth >= Mathf.Abs(PlayerSlotX(slot)) ? sharedOuterLane : RoadLayout.Shoulder;
		return slot > 0 ? track : -track;
	}

	public bool FitsPlayerSlot(int slot, float width) => SharesOuterTrack(slot)
		? ResolvePlayerSlot(slot) == slot && width <= RoadLayout.LaneWidth
		: FitsLane(slot, width);

	public bool IsGravel(float x)
	{
		float distance = Mathf.Abs(x);
		return GravelWidth > 0f && distance > DrivingHalfWidth + AsphaltShoulderWidth && distance <= OuterEdge;
	}
}

internal readonly struct RoadLayout
{
	public const float LaneWidth = 3.2f;
	public const int MaxLanesPerSide = 4;
	public const int Shoulder = MaxLanesPerSide + 1;
	public const float MedianBarrierHalfWidth = 0.22f;
	private const float MedianClearance = 0.46f;
	private const float ClosingProgress = 0.4f;
	private const float MedianEntryProgress = 0.55f;
	private const float MedianExitProgress = 0.45f;

	public RoadProfile From { get; }
	public RoadProfile To { get; }
	public float Length { get; }
	public bool IsTransition => From.Key != To.Key;
	public bool Narrows => From.LanesPerSide > To.LanesPerSide;
	public bool SwapsOuterLaneAndShoulder =>
		Mathf.Abs(From.LanesPerSide - To.LanesPerSide) == 1 &&
		(Narrows ? To.HasShoulder && !From.HasShoulder : From.HasShoulder && !To.HasShoulder);
	public float ClosingOffset => Narrows ? Length * ClosingProgress : -1f;
	public float ClosingBarrierOffset => Narrows && !To.HasShoulder ? ClosingOffset : -1f;
	public float MedianEntryOffset => !From.Divided && To.Divided ? Length * MedianEntryProgress : -1f;
	public float MedianExitOffset => From.Divided && !To.Divided ? Length * MedianExitProgress : -1f;

	public RoadLayout(RoadProfile from, RoadProfile to, float length)
	{
		From = from;
		To = to;
		Length = length;
	}

	public RoadCrossSection Sample(float localDistance)
	{
		float progress = Mathf.Clamp01(localDistance / Length);
		float median = Mathf.SmoothStep(From.Divided ? MedianClearance : 0f, To.Divided ? MedianClearance : 0f, progress);
		bool swapsOuterTrack = SwapsOuterLaneAndShoulder;
		bool tapers = Narrows && !swapsOuterTrack;
		float widthProgress = tapers ? Mathf.InverseLerp(0.2f, 1f, progress) : progress;
		float driving = median + Mathf.SmoothStep(From.LanesPerSide, To.LanesPerSide, widthProgress) * LaneWidth;
		float shoulderProgress = tapers ? Mathf.Clamp01(progress / ClosingProgress) : progress;
		float gravel = Mathf.SmoothStep(From.GravelWidth, To.GravelWidth, shoulderProgress);
		float asphalt = Mathf.SmoothStep(From.AsphaltShoulderWidth, To.AsphaltShoulderWidth, shoulderProgress);
		bool barrier = From.Divided ? To.Divided || localDistance < MedianExitOffset : To.Divided && localDistance >= MedianEntryOffset;
		int widest = Mathf.Max(From.LanesPerSide, To.LanesPerSide);
		int maxLane = Narrows && localDistance >= ClosingOffset ? To.LanesPerSide : widest;
		return new RoadCrossSection(median, driving, gravel, asphalt, barrier, maxLane, swapsOuterTrack ? widest : 0);
	}
}

internal readonly struct RoadRun
{
	public double Start { get; }
	public double End => Start + Layout.Length;
	public RoadLayout Layout { get; }

	public RoadRun(double start, RoadLayout layout)
	{
		Start = start;
		Layout = layout;
	}

	public RoadCrossSection Sample(double distance) => Layout.Sample((float)(distance - Start));
}

internal sealed class RoadRoute
{
	private static readonly RoadProfile[] Profiles =
	{
		new RoadProfile(1, false),
		new RoadProfile(2, false), new RoadProfile(2, true),
		new RoadProfile(3, false), new RoadProfile(3, true),
		new RoadProfile(4, false), new RoadProfile(4, true)
	};

	private readonly List<RoadRun> runs = new List<RoadRun>();
	private readonly System.Random random;
	private readonly float tileLength;
	private readonly int minTiles;
	private readonly int maxTiles;
	private readonly float transitionLength;
	private readonly RoadRun startRun;

	public RoadRoute(int seed, float tileLength, float minimum, float maximum, float transition)
	{
		random = new System.Random(seed);
		this.tileLength = tileLength;
		minTiles = Mathf.Max(1, Mathf.CeilToInt(minimum / tileLength));
		maxTiles = Mathf.Max(minTiles, Mathf.FloorToInt(maximum / tileLength));
		transitionLength = Mathf.Max(1, Mathf.CeilToInt(transition / tileLength)) * tileLength;
		RoadProfile first = Profiles[0];
		startRun = new RoadRun(0d, new RoadLayout(first, first, PickStraightLength()));
		runs.Add(startRun);
	}

	private float PickStraightLength() => random.Next(minTiles, maxTiles + 1) * tileLength;

	private RoadProfile PickNext(RoadProfile current)
	{
		int count = 0;
		RoadProfile next = current;
		foreach (RoadProfile candidate in Profiles)
		{
			if (Mathf.Abs(current.LanesPerSide - candidate.LanesPerSide) == 1 && random.Next(++count) == 0)
				next = candidate;
		}
		return next;
	}

	public void PlanTo(double distance)
	{
		RoadRun last = runs[runs.Count - 1];
		while (distance >= last.End)
		{
			RoadProfile from = last.Layout.To;
			RoadProfile to = PickNext(from);
			RoadRun transition = new RoadRun(last.End, new RoadLayout(from, to, transitionLength));
			runs.Add(transition);
			last = new RoadRun(transition.End, new RoadLayout(to, to, PickStraightLength()));
			runs.Add(last);
		}
	}

	public void ForgetBefore(double distance)
	{
		while (runs.Count > 1 && runs[0].End < distance)
			runs.RemoveAt(0);
	}

	public RoadRun At(double distance)
	{
		if (distance < 0d)
			return startRun;
		PlanTo(distance);
		foreach (RoadRun run in runs)
		{
			if (distance < run.End)
				return run;
		}
		throw new InvalidOperationException("Road route does not cover the requested distance.");
	}

	public bool FitsTrafficLane(double start, double finish, int lane, float width)
	{
		double min = Math.Min(start, finish);
		double max = Math.Max(start, finish);
		if (min < 0d && !startRun.Sample(min).FitsLane(lane, width))
			return false;
		PlanTo(max);
		foreach (RoadRun run in runs)
		{
			if (run.End < min)
				continue;
			if (run.Start > max)
				break;
			if (!run.Sample(Math.Max(min, run.Start)).FitsLane(lane, width) ||
				!run.Sample(Math.Min(max, run.End)).FitsLane(lane, width))
				return false;

			// Traffic cannot pass through the gate across the former oncoming entrance.
			double gate = run.Start + run.Layout.MedianEntryOffset;
			if (lane < 0 && run.Layout.MedianEntryOffset >= 0f && min <= gate + 1d && max >= gate - 1d)
				return false;
		}
		return true;
	}
}
