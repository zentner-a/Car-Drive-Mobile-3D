using UnityEngine;

internal static class EnvironmentRoadside
{
	internal const float LampHeight = 8f;
	internal const float LampReach = 2.2f;

	private static readonly Color32 Water = new Color32(54, 105, 117, 0);
	private static readonly Color32 Bank = new Color32(110, 104, 77, 0);
	private static readonly Color32 Concrete = new Color32(139, 140, 130, 0);
	private static readonly Color32 Steel = new Color32(156, 161, 156, 0);
	private static readonly Color32 Dirt = new Color32(142, 117, 82, 0);
	private static readonly Color32 Track = new Color32(164, 139, 102, 0);

	internal static void River(EnvironmentMesh mesh, float start, float end, float outerEdge,
		float halfWorldWidth, int variant)
	{
		float bankWidth = (end - start) <= 25f ? 2.5f : 6f;
		float waterStart = start + bankWidth;
		float waterEnd = end - bankWidth;
		const float groundHeight = -0.05f;
		const float waterHeight = -2.2f;

		mesh.Quad(new Vector3(-halfWorldWidth, groundHeight, start),
			new Vector3(-halfWorldWidth, waterHeight, waterStart),
			new Vector3(halfWorldWidth, waterHeight, waterStart),
			new Vector3(halfWorldWidth, groundHeight, start), Bank);
		mesh.Quad(new Vector3(-halfWorldWidth, waterHeight, waterStart),
			new Vector3(-halfWorldWidth, waterHeight, waterEnd),
			new Vector3(halfWorldWidth, waterHeight, waterEnd),
			new Vector3(halfWorldWidth, waterHeight, waterStart), Water);
		var ripples = new System.Random(variant);
		for (int i = 0; i < 62; i++)
		{
			float x = Mathf.Lerp(-halfWorldWidth + 8f, halfWorldWidth - 8f, (float)ripples.NextDouble());
			float z = Mathf.Lerp(waterStart + 1f, waterEnd - 1f, (float)ripples.NextDouble());
			float rippleLength = Mathf.Lerp(1.5f, 8f, (float)ripples.NextDouble());
			const float surface = waterHeight + 0.016f;
			var colour = i % 3 == 0 ? new Color32(77, 129, 140, 0) : new Color32(61, 116, 127, 0);
			mesh.Quad(new Vector3(x, surface, z), new Vector3(x + rippleLength * 0.3f, surface, z + 0.24f),
				new Vector3(x + rippleLength, surface, z), new Vector3(x + rippleLength * 0.6f, surface, z - 0.19f), colour);
		}
		mesh.Quad(new Vector3(-halfWorldWidth, waterHeight, waterEnd),
			new Vector3(-halfWorldWidth, groundHeight, end),
			new Vector3(halfWorldWidth, groundHeight, end),
			new Vector3(halfWorldWidth, waterHeight, waterEnd), Bank);

		float middle = (start + end) * 0.5f;
		float length = end - start;
		mesh.Box(new Vector3(0f, -0.43f, middle), new Vector3(outerEdge * 2f + 0.6f, 0.74f, length), Concrete);
		for (int side = -1; side <= 1; side += 2)
		{
			float x = side * (outerEdge + 0.23f);
			mesh.Box(new Vector3(x, 0.78f, middle), new Vector3(0.16f, 0.18f, length), Steel);
			mesh.Box(new Vector3(x, 0.36f, middle), new Vector3(0.12f, 0.12f, length), Steel);
			int posts = Mathf.Max(1, Mathf.CeilToInt(length / 4f));
			for (int i = 0; i <= posts; i++)
			{
				float z = Mathf.Lerp(start, end, (float)i / posts);
				mesh.Box(new Vector3(x, 0.43f, z), new Vector3(0.14f, 0.86f, 0.14f), Steel);
			}
		}
	}

	internal static void Branch(EnvironmentMesh mesh, float z, float outerEdge, int side, int bend)
	{
		float x0 = side * outerEdge;
		float x1 = side * (outerEdge + 20f);
		float x2 = side * (outerEdge + 75f);
		float z1 = z + bend * 7f;
		float z2 = z + bend * 22f;
		AddRoadStrip(mesh, x0, z, x1, z1, 4.5f, -0.035f, Dirt);
		AddRoadStrip(mesh, x1, z1, x2, z2, 4.5f, -0.035f, Dirt);
		for (int track = -1; track <= 1; track += 2)
		{
			float offset = track * 1.15f;
			AddRoadStrip(mesh, x0, z + offset, x1, z1 + offset, 0.35f, -0.025f, Track);
			AddRoadStrip(mesh, x1, z1 + offset, x2, z2 + offset, 0.35f, -0.025f, Track);
		}
	}

	private static void AddRoadStrip(EnvironmentMesh mesh, float x0, float z0, float x1, float z1,
		float width, float height, Color32 color)
	{
		float halfWidth = width * 0.5f;
		float leftX = Mathf.Min(x0, x1);
		float rightX = Mathf.Max(x0, x1);
		float leftZ = x0 <= x1 ? z0 : z1;
		float rightZ = x0 <= x1 ? z1 : z0;
		mesh.Quad(new Vector3(leftX, height, leftZ - halfWidth),
			new Vector3(leftX, height, leftZ + halfWidth),
			new Vector3(rightX, height, rightZ + halfWidth),
			new Vector3(rightX, height, rightZ - halfWidth), color);
	}

	internal static void Lamp(EnvironmentMesh mesh, float z, float outerEdge, bool median, int twilightGroup)
	{
		if (median)
		{
			AddLampPole(mesh, 0f, z, 0.7f);
			AddLampArm(mesh, 0f, z, -1, twilightGroup);
			AddLampArm(mesh, 0f, z, 1, twilightGroup);
			return;
		}

		for (int side = -1; side <= 1; side += 2)
		{
			float x = side * (outerEdge + 1.4f);
			AddLampPole(mesh, x, z, 0f);
			AddLampArm(mesh, x, z, -side, twilightGroup);
		}
	}

	private static void AddLampPole(EnvironmentMesh mesh, float x, float z, float bottom)
	{
		mesh.Box(new Vector3(x, (LampHeight + bottom) * 0.5f, z),
			new Vector3(0.22f, LampHeight - bottom, 0.22f), Steel);
	}

	private static void AddLampArm(EnvironmentMesh mesh, float x, float z, int direction, int twilightGroup)
	{
		mesh.Box(new Vector3(x + direction * LampReach * 0.5f, LampHeight - 0.1f, z),
			new Vector3(LampReach, 0.16f, 0.16f), Steel);
		float headX = x + direction * LampReach;
		mesh.Box(new Vector3(headX, LampHeight - 0.13f, z), new Vector3(0.7f, 0.2f, 0.38f), Steel);
		var glow = new Color32(255, 220, 159, (byte)(240 + 5 * twilightGroup));
		mesh.Box(new Vector3(headX, LampHeight - 0.25f, z), new Vector3(0.58f, 0.04f, 0.3f), glow);
	}
}
