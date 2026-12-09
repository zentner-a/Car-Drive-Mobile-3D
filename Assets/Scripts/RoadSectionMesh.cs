using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

internal static class RoadSectionMesh
{
	private const int GroundSubmesh = 0;
	private const int AsphaltSubmesh = 1;
	private const int GravelSubmesh = 2;
	private const int MarkingSubmesh = 3;
	private const int BarrierSubmesh = 4;
	private const float SampleSpacing = 1.5f;
	internal const float GroundExtent = 40f;
	private const float BarrierHeight = 0.7f;
	private const float MarkingWidth = 0.12f;
	private const float MarkingHeight = 0.018f;
	private const float BarrierHeightOffset = 0.01f;
	private const float DashLength = 3f;
	private const float DashGap = 2f;
	private const float DoubleLineOffset = 0.15f;

	internal static Mesh Build(RoadLayout layout, float offset, float length, bool bridge = false)
	{
		var vertices = new List<Vector3>();
		var uvs = new List<Vector2>();
		var triangles = new List<int>[5];
		for (int i = 0; i < triangles.Length; i++)
			triangles[i] = new List<int>();

		int sampleCount = Mathf.Max(1, Mathf.CeilToInt(length / SampleSpacing));
		float[] distances = new float[sampleCount + 1];
		RoadCrossSection[] sections = new RoadCrossSection[sampleCount + 1];
		for (int i = 0; i <= sampleCount; i++)
		{
			distances[i] = length * i / sampleCount;
			sections[i] = layout.Sample(offset + distances[i]);
		}

		for (int i = 0; i < sampleCount; i++)
		{
			float z0 = distances[i];
			float z1 = distances[i + 1];
			float globalZ0 = offset + z0;
			float globalZ1 = offset + z1;
			RoadCrossSection start = sections[i];
			RoadCrossSection end = sections[i + 1];

			if (!bridge)
				AddGround(vertices, uvs, triangles[GroundSubmesh], start, end, z0, z1, globalZ0, globalZ1);
			AddRoadSurface(vertices, uvs, triangles[AsphaltSubmesh], start, end, z0, z1, globalZ0, globalZ1);
			AddGravel(vertices, uvs, triangles[GravelSubmesh], start, end, z0, z1, globalZ0, globalZ1);
			AddMarkings(vertices, uvs, triangles[MarkingSubmesh], start, end, z0, z1, globalZ0, globalZ1,
				layout, offset + (z0 + z1) * 0.5f);
		}

		float medianStart = layout.From.Divided ? offset : Mathf.Max(offset, layout.MedianEntryOffset);
		float medianEnd = layout.To.Divided ? offset + length : Mathf.Min(offset + length, layout.MedianExitOffset);
		if ((layout.From.Divided || layout.To.Divided) && medianStart < medianEnd)
			AddBeam(vertices, uvs, triangles[BarrierSubmesh], 0f, RoadLayout.MedianBarrierHalfWidth * 2f,
				BarrierHeightOffset, BarrierHeight, medianStart - offset, medianEnd - offset, medianStart, medianEnd);
		if (layout.ClosingBarrierOffset >= offset && layout.ClosingBarrierOffset < offset + length)
			AddClosingBarriers(vertices, uvs, triangles[BarrierSubmesh], layout, offset, length);
		if (layout.MedianEntryOffset >= offset && layout.MedianEntryOffset < offset + length)
			AddMedianEntryBarrier(vertices, uvs, triangles[BarrierSubmesh], layout, offset, length);
		if (layout.Narrows && !layout.SwapsOuterLaneAndShoulder)
			AddNarrowingMarkings(vertices, uvs, triangles[MarkingSubmesh], layout, offset, length);

		var mesh = new Mesh { name = "Road Section" };
		if (vertices.Count > 65535)
			mesh.indexFormat = IndexFormat.UInt32;
		mesh.SetVertices(vertices);
		mesh.SetUVs(0, uvs);
		mesh.subMeshCount = triangles.Length;
		for (int i = 0; i < triangles.Length; i++)
			mesh.SetTriangles(triangles[i], i, false);
		mesh.RecalculateNormals();
		mesh.RecalculateBounds();
		return mesh;
	}

	private static void AddGround(List<Vector3> vertices, List<Vector2> uvs, List<int> triangles,
		RoadCrossSection start, RoadCrossSection end, float z0, float z1, float globalZ0, float globalZ1)
	{
		float startEdge = start.DrivingHalfWidth + start.AsphaltShoulderWidth + start.GravelWidth;
		float endEdge = end.DrivingHalfWidth + end.AsphaltShoulderWidth + end.GravelWidth;
		float leftStart = -Mathf.Max(GroundExtent, startEdge + 1f);
		float leftEnd = -Mathf.Max(GroundExtent, endEdge + 1f);
		float rightStart = Mathf.Max(GroundExtent, startEdge + 1f);
		float rightEnd = Mathf.Max(GroundExtent, endEdge + 1f);
		AddQuad(vertices, uvs, triangles,
			new Vector3(leftStart, -0.05f, z0), new Vector3(leftEnd, -0.05f, z1),
			new Vector3(-endEdge, -0.05f, z1), new Vector3(-startEdge, -0.05f, z0), globalZ0, globalZ1);
		AddQuad(vertices, uvs, triangles,
			new Vector3(startEdge, -0.05f, z0), new Vector3(endEdge, -0.05f, z1),
			new Vector3(rightEnd, -0.05f, z1), new Vector3(rightStart, -0.05f, z0), globalZ0, globalZ1);
	}

	private static void AddRoadSurface(List<Vector3> vertices, List<Vector2> uvs, List<int> triangles,
		RoadCrossSection start, RoadCrossSection end, float z0, float z1, float globalZ0, float globalZ1)
	{
		float startEdge = start.DrivingHalfWidth + start.AsphaltShoulderWidth;
		float endEdge = end.DrivingHalfWidth + end.AsphaltShoulderWidth;
		AddQuad(vertices, uvs, triangles,
			new Vector3(-startEdge, 0f, z0), new Vector3(-endEdge, 0f, z1),
			new Vector3(endEdge, 0f, z1), new Vector3(startEdge, 0f, z0), globalZ0, globalZ1);
	}

	private static void AddGravel(List<Vector3> vertices, List<Vector2> uvs, List<int> triangles,
		RoadCrossSection start, RoadCrossSection end, float z0, float z1, float globalZ0, float globalZ1)
	{
		if (start.GravelWidth <= 0f && end.GravelWidth <= 0f)
			return;

		float startRoadEdge = start.DrivingHalfWidth + start.AsphaltShoulderWidth;
		float endRoadEdge = end.DrivingHalfWidth + end.AsphaltShoulderWidth;
		AddQuad(vertices, uvs, triangles,
			new Vector3(-(startRoadEdge + start.GravelWidth), 0.005f, z0),
			new Vector3(-(endRoadEdge + end.GravelWidth), 0.005f, z1),
			new Vector3(-endRoadEdge, 0.005f, z1), new Vector3(-startRoadEdge, 0.005f, z0), globalZ0, globalZ1);
		AddQuad(vertices, uvs, triangles,
			new Vector3(startRoadEdge, 0.005f, z0), new Vector3(endRoadEdge, 0.005f, z1),
			new Vector3(endRoadEdge + end.GravelWidth, 0.005f, z1),
			new Vector3(startRoadEdge + start.GravelWidth, 0.005f, z0), globalZ0, globalZ1);
	}

	private static void AddMarkings(List<Vector3> vertices, List<Vector2> uvs, List<int> triangles,
		RoadCrossSection start, RoadCrossSection end, float z0, float z1, float globalZ0, float globalZ1,
		RoadLayout layout, float localMiddle)
	{
		float startOuter = start.DrivingHalfWidth;
		float endOuter = end.DrivingHalfWidth;
		AddLongitudinalMarking(vertices, uvs, triangles, -startOuter, -endOuter, z0, z1, globalZ0, globalZ1, false);
		AddLongitudinalMarking(vertices, uvs, triangles, startOuter, endOuter, z0, z1, globalZ0, globalZ1, false);

		float startMedian = start.MedianHalfWidth;
		float endMedian = end.MedianHalfWidth;
		int maxLanes = Mathf.Max(layout.From.LanesPerSide, layout.To.LanesPerSide);
		for (int lane = 1; lane < maxLanes; lane++)
		{
			float lineStart = startMedian + lane * RoadLayout.LaneWidth;
			float lineEnd = endMedian + lane * RoadLayout.LaneWidth;
			if (lineStart < start.DrivingHalfWidth - 0.25f && lineEnd < end.DrivingHalfWidth - 0.25f)
			{
				AddLongitudinalMarking(vertices, uvs, triangles, -lineStart, -lineEnd, z0, z1, globalZ0, globalZ1, true);
				AddLongitudinalMarking(vertices, uvs, triangles, lineStart, lineEnd, z0, z1, globalZ0, globalZ1, true);
			}
		}

		if (start.HasMedianBarrier || end.HasMedianBarrier)
		{
			AddLongitudinalMarking(vertices, uvs, triangles, -startMedian, -endMedian, z0, z1, globalZ0, globalZ1, false);
			AddLongitudinalMarking(vertices, uvs, triangles, startMedian, endMedian, z0, z1, globalZ0, globalZ1, false);
		}
		else if (HasDoubleCenterLine(layout, localMiddle))
		{
			float leftStart = -Mathf.Max(start.MedianHalfWidth, DoubleLineOffset);
			float leftEnd = -Mathf.Max(end.MedianHalfWidth, DoubleLineOffset);
			float rightStart = Mathf.Max(start.MedianHalfWidth, DoubleLineOffset);
			float rightEnd = Mathf.Max(end.MedianHalfWidth, DoubleLineOffset);
			AddLongitudinalMarking(vertices, uvs, triangles, leftStart, leftEnd,
				z0, z1, globalZ0, globalZ1, false);
			AddLongitudinalMarking(vertices, uvs, triangles, rightStart, rightEnd,
				z0, z1, globalZ0, globalZ1, false);
		}
		else
		{
			AddLongitudinalMarking(vertices, uvs, triangles, 0f, 0f, z0, z1, globalZ0, globalZ1, true);
		}
	}

	private static bool HasDoubleCenterLine(RoadLayout layout, float distance)
	{
		if (!layout.IsTransition)
			return layout.From.LanesPerSide > 1;

		bool fromTwoLane = layout.From.LanesPerSide == 1;
		bool toTwoLane = layout.To.LanesPerSide == 1;
		if (fromTwoLane || toTwoLane)
			return fromTwoLane ? distance >= layout.Length * 0.5f : distance < layout.Length * 0.5f;

		return true;
	}

	private static void AddNarrowingMarkings(List<Vector3> vertices, List<Vector2> uvs, List<int> triangles,
		RoadLayout layout, float offset, float length)
	{
		const float stripeSpacing = 5f;
		float closing = layout.ClosingOffset;
		for (float stripe = Mathf.Max(0f, closing - 25f); stripe + 3f < closing; stripe += stripeSpacing)
		{
			float start = Mathf.Max(offset, stripe);
			float end = Mathf.Min(offset + length, stripe + 3f);
			if (start >= end)
				continue;

			float inner = layout.To.LanesPerSide * RoadLayout.LaneWidth + 0.35f;
			float x0 = layout.Sample(start).MedianHalfWidth + inner + (stripe + 3f - start) * 0.58f;
			float x1 = layout.Sample(end).MedianHalfWidth + inner + (stripe + 3f - end) * 0.58f;
			AddLongitudinalMarking(vertices, uvs, triangles, x0, x1, start - offset, end - offset, start, end, false);
			AddLongitudinalMarking(vertices, uvs, triangles, -x0, -x1, start - offset, end - offset, start, end, false);
		}
	}

	private static void AddLongitudinalMarking(List<Vector3> vertices, List<Vector2> uvs, List<int> triangles,
		float startX, float endX, float z0, float z1, float globalZ0, float globalZ1, bool dashed)
	{
		if (!dashed)
		{
			AddMarkingStrip(vertices, uvs, triangles, startX, endX, z0, z1, globalZ0, globalZ1);
			return;
		}

		const float cycle = DashLength + DashGap;
		for (float dash = Mathf.Floor(globalZ0 / cycle) * cycle; dash < globalZ1; dash += cycle)
		{
			float start = Mathf.Max(dash, globalZ0);
			float end = Mathf.Min(dash + DashLength, globalZ1);
			if (end <= start)
				continue;
			float a = (start - globalZ0) / (globalZ1 - globalZ0);
			float b = (end - globalZ0) / (globalZ1 - globalZ0);
			AddMarkingStrip(vertices, uvs, triangles, Mathf.Lerp(startX, endX, a), Mathf.Lerp(startX, endX, b),
				Mathf.Lerp(z0, z1, a), Mathf.Lerp(z0, z1, b), start, end);
		}
	}

	private static void AddMarkingStrip(List<Vector3> vertices, List<Vector2> uvs, List<int> triangles,
		float startX, float endX, float z0, float z1, float globalZ0, float globalZ1)
	{
		float halfWidth = MarkingWidth * 0.5f;
		AddQuad(vertices, uvs, triangles,
			new Vector3(startX - halfWidth, MarkingHeight, z0),
			new Vector3(endX - halfWidth, MarkingHeight, z1),
			new Vector3(endX + halfWidth, MarkingHeight, z1),
			new Vector3(startX + halfWidth, MarkingHeight, z0), globalZ0, globalZ1);
	}

	private static void AddClosingBarriers(List<Vector3> vertices, List<Vector2> uvs, List<int> triangles,
		RoadLayout layout, float offset, float length)
	{
		float z = Mathf.Clamp(layout.ClosingBarrierOffset - offset, 0f, length);
		RoadCrossSection section = layout.Sample(layout.ClosingBarrierOffset);
		float closingLaneEdge = section.MedianHalfWidth + layout.To.LanesPerSide * RoadLayout.LaneWidth;
		float roadEdge = section.DrivingHalfWidth + section.AsphaltShoulderWidth + section.GravelWidth;
		float extent = Mathf.Max(closingLaneEdge, roadEdge);
		if (extent <= closingLaneEdge)
			extent = section.DrivingHalfWidth;
		AddBeam(vertices, uvs, triangles, -(closingLaneEdge + extent) * 0.5f, extent - closingLaneEdge,
			BarrierHeightOffset, BarrierHeight, z - 0.08f, z + 0.08f, layout.ClosingBarrierOffset - 0.08f, layout.ClosingBarrierOffset + 0.08f);
		AddBeam(vertices, uvs, triangles, (closingLaneEdge + extent) * 0.5f, extent - closingLaneEdge,
			BarrierHeightOffset, BarrierHeight, z - 0.08f, z + 0.08f, layout.ClosingBarrierOffset - 0.08f, layout.ClosingBarrierOffset + 0.08f);
	}

	private static void AddMedianEntryBarrier(List<Vector3> vertices, List<Vector2> uvs, List<int> triangles,
		RoadLayout layout, float offset, float length)
	{
		float z = Mathf.Clamp(layout.MedianEntryOffset - offset, 0f, length);
		RoadCrossSection section = layout.Sample(layout.MedianEntryOffset);
		float medianEdge = RoadLayout.MedianBarrierHalfWidth;
		float outerEdge = section.OuterEdge;
		if (outerEdge <= medianEdge)
			return;

		AddBeam(vertices, uvs, triangles, -(medianEdge + outerEdge) * 0.5f, outerEdge - medianEdge,
			BarrierHeightOffset, BarrierHeight, z - 0.08f, z + 0.08f,
			layout.MedianEntryOffset - 0.08f, layout.MedianEntryOffset + 0.08f);
	}

	private static void AddBeam(List<Vector3> vertices, List<Vector2> uvs, List<int> triangles,
		float centerX, float width, float bottom, float top, float z0, float z1, float uvZ0, float uvZ1)
	{
		if (width <= 0f)
			return;

		float left = centerX - width * 0.5f;
		float right = centerX + width * 0.5f;
		AddQuad(vertices, uvs, triangles,
			new Vector3(left, top, z0), new Vector3(left, top, z1),
			new Vector3(right, top, z1), new Vector3(right, top, z0), uvZ0, uvZ1);
		AddQuad(vertices, uvs, triangles,
			new Vector3(left, bottom, z0), new Vector3(right, bottom, z0),
			new Vector3(right, bottom, z1), new Vector3(left, bottom, z1), uvZ0, uvZ1);
		AddQuad(vertices, uvs, triangles,
			new Vector3(left, bottom, z0), new Vector3(left, bottom, z1),
			new Vector3(left, top, z1), new Vector3(left, top, z0), uvZ0, uvZ1);
		AddQuad(vertices, uvs, triangles,
			new Vector3(right, bottom, z0), new Vector3(right, top, z0),
			new Vector3(right, top, z1), new Vector3(right, bottom, z1), uvZ0, uvZ1);
		AddQuad(vertices, uvs, triangles,
			new Vector3(left, bottom, z0), new Vector3(left, top, z0),
			new Vector3(right, top, z0), new Vector3(right, bottom, z0), uvZ0, uvZ1);
		AddQuad(vertices, uvs, triangles,
			new Vector3(left, bottom, z1), new Vector3(right, bottom, z1),
			new Vector3(right, top, z1), new Vector3(left, top, z1), uvZ0, uvZ1);
	}

	private static void AddQuad(List<Vector3> vertices, List<Vector2> uvs, List<int> triangles,
		Vector3 a, Vector3 b, Vector3 c, Vector3 d, float globalZ0, float globalZ1)
	{
		int first = vertices.Count;
		vertices.Add(a);
		vertices.Add(b);
		vertices.Add(c);
		vertices.Add(d);
		uvs.Add(new Vector2(a.x, globalZ0));
		uvs.Add(new Vector2(b.x, globalZ1));
		uvs.Add(new Vector2(c.x, globalZ1));
		uvs.Add(new Vector2(d.x, globalZ0));
		triangles.Add(first);
		triangles.Add(first + 1);
		triangles.Add(first + 2);
		triangles.Add(first);
		triangles.Add(first + 2);
		triangles.Add(first + 3);
	}
}
