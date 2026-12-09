using UnityEngine;

internal static class EnvironmentScenery
{
	private static readonly Color32 Trunk = new Color32(94, 69, 47, 0);
	private static readonly Color32 BirchTrunk = new Color32(193, 190, 169, 0);
	private static readonly Color32 WindowFrame = new Color32(220, 217, 191, 0);

	internal static void Tree(EnvironmentMesh mesh, Vector3 position, float height, bool pine, int variant)
	{
		float trunkHeight = pine ? height * 0.7f : height * 0.55f;
		float trunkWidth = height * 0.045f;
		Color32 trunk = !pine && (variant & 1) == 0 ? BirchTrunk : Trunk;
		mesh.Box(position + Vector3.up * trunkHeight * 0.5f,
			new Vector3(trunkWidth, trunkHeight, trunkWidth), trunk, variant * 37f);
		if (pine)
		{
			Color32 green = new Color32((byte)(40 + (variant & 7)), (byte)(80 + (variant & 15)), 51, 0);
			for (int layer = 0; layer < 3; layer++)
			{
				float bottom = height * (0.30f + layer * 0.17f);
				float radius = height * (0.24f - layer * 0.035f);
				Pyramid(mesh, position + Vector3.up * bottom, radius, height * 0.37f, green);
			}
		}
		else
		{
			Color32 green = new Color32((byte)(68 + (variant & 15)), (byte)(117 + (variant & 15)), 58, 0);
			Vector3 middle = position + Vector3.up * (height * 0.72f);
			Vector3 top = position + Vector3.up * height;
			Vector3 bottom = position + Vector3.up * (height * 0.43f);
			float radius = height * 0.23f;
			float angleOffset = (variant & 15) * 0.11f;
			for (int face = 0; face < 6; face++)
			{
				float angle = angleOffset + face * Mathf.PI / 3f;
				float nextAngle = angleOffset + (face + 1) * Mathf.PI / 3f;
				Vector3 a = middle + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
				Vector3 b = middle + new Vector3(Mathf.Cos(nextAngle) * radius, 0f, Mathf.Sin(nextAngle) * radius);
				mesh.Triangle(a, top, b, green);
				mesh.Triangle(b, bottom, a, green);
			}
		}
	}

	internal static void Grass(EnvironmentMesh mesh, Vector3 position, float size, int variant)
	{
		Color32 color = new Color32((byte)(104 + (variant & 15)), (byte)(138 + (variant & 15)), 65, 0);
		CrossedBlades(mesh, position, size * 0.35f, size, color);
	}

	internal static void Crop(EnvironmentMesh mesh, Vector3 position, int culture, int variant)
	{
		float height = culture == 0 ? 1.7f : culture == 1 ? 2.1f : 0.95f;
		height *= 0.9f + (variant & 7) * 0.025f;
		Color32 foliage = culture == 2 ? new Color32(167, 153, 74, 0) : new Color32(83, 130, 49, 0);
		CrossedBlades(mesh, position, culture == 2 ? 0.18f : 0.29f, height, foliage);
		if (culture == 0)
		{
			Vector3 head = position + Vector3.up * (height * 0.92f);
			mesh.Box(head, new Vector3(0.34f, 0.34f, 0.10f), new Color32(224, 180, 38, 0), variant * 29f);
			mesh.Box(head + new Vector3(0f, 0f, -0.06f), new Vector3(0.15f, 0.15f, 0.025f), new Color32(93, 66, 33, 0), variant * 29f);
		}
		else if (culture == 1)
		{
			mesh.Box(position + Vector3.up * (height * 0.8f), new Vector3(0.09f, 0.35f, 0.09f), new Color32(198, 184, 95, 0));
		}
	}

	internal static void House(EnvironmentMesh mesh, Vector3 position, int side, int variant)
	{
		float frontSign = side < 0 ? 1f : -1f;
		float width = 7.4f;
		float depth = 8f;
		float wallHeight = 3.6f;
		Color32 wall = (variant & 1) == 0 ? new Color32(145, 104, 72, 0) : new Color32(128, 104, 81, 0);
		Color32 roof = (variant & 2) == 0 ? new Color32(97, 83, 71, 0) : new Color32(91, 112, 111, 0);
		mesh.Box(position + Vector3.up * 0.18f, new Vector3(width + 0.3f, 0.36f, depth + 0.3f), new Color32(113, 110, 99, 0));
		mesh.Box(position + Vector3.up * (wallHeight * 0.5f + 0.36f), new Vector3(width, wallHeight, depth), wall);
		float eave = wallHeight + 0.36f;
		float ridge = eave + 2f;
		Vector3 leftNear = position + new Vector3(-width * 0.56f, eave, -depth * 0.54f);
		Vector3 rightNear = position + new Vector3(width * 0.56f, eave, -depth * 0.54f);
		Vector3 leftFar = position + new Vector3(-width * 0.56f, eave, depth * 0.54f);
		Vector3 rightFar = position + new Vector3(width * 0.56f, eave, depth * 0.54f);
		Vector3 peakNear = position + new Vector3(0f, ridge, -depth * 0.54f);
		Vector3 peakFar = position + new Vector3(0f, ridge, depth * 0.54f);
		mesh.Quad(leftNear, leftFar, peakFar, peakNear, roof);
		mesh.Quad(peakNear, peakFar, rightFar, rightNear, roof);
		mesh.Triangle(leftNear, peakNear, rightNear, wall);
		mesh.Triangle(rightFar, peakFar, leftFar, wall);

		float faceX = position.x + frontSign * (width * 0.5f + 0.035f);
		for (int window = -1; window <= 1; window++)
		{
			float z = position.z + window * 2.15f;
			mesh.Box(new Vector3(faceX, 2.25f + position.y, z), new Vector3(0.12f, 1.55f, 1.35f), WindowFrame);
			byte emission = ((variant + window + 4) % 4 == 0) ? (byte)0 : (byte)230;
			mesh.Box(new Vector3(faceX + frontSign * 0.075f, 2.25f + position.y, z),
				new Vector3(0.035f, 1.18f, 0.98f), new Color32(100, 110, 105, emission));
			mesh.Box(new Vector3(faceX + frontSign * 0.10f, 2.25f + position.y, z),
				new Vector3(0.035f, 1.2f, 0.07f), WindowFrame);
		}
		float fenceX = position.x + frontSign * (width * 0.5f + 2.3f);
		for (int post = -2; post <= 2; post++)
			mesh.Box(new Vector3(fenceX, position.y + 0.65f, position.z + post * 2.5f), new Vector3(0.15f, 1.3f, 0.15f), Trunk);
		mesh.Box(new Vector3(fenceX, position.y + 0.9f, position.z), new Vector3(0.12f, 0.14f, 10.1f), Trunk);
		mesh.Box(new Vector3(fenceX, position.y + 0.4f, position.z), new Vector3(0.12f, 0.14f, 10.1f), Trunk);
	}

	internal static void Apartment(EnvironmentMesh mesh, Vector3 position, float width, float depth, int floors, int variant)
	{
		float height = floors * 2.9f;
		Color32 wall = (variant & 1) == 0 ? new Color32(161, 159, 145, 0) : new Color32(179, 169, 151, 0);
		mesh.Box(position + Vector3.up * height * 0.5f, new Vector3(width, height, depth), wall);
		mesh.Box(position + Vector3.up * (height + 0.15f), new Vector3(width + 0.3f, 0.3f, depth + 0.3f), new Color32(107, 105, 99, 0));
		int columns = Mathf.Max(1, Mathf.FloorToInt(depth / 3f));
		float faceSign = position.x < 0f ? 1f : -1f;
		float x = position.x + faceSign * (width * 0.5f + 0.015f);
		for (int floor = 0; floor < floors; floor++)
		{
			for (int column = 0; column < columns; column++)
			{
				float z = position.z - depth * 0.5f + depth * (column + 0.5f) / columns;
				float y = position.y + floor * 2.9f + 1.5f;
				byte emission = ((floor * 13 + column * 7 + variant) & 3) == 0 ? (byte)0 : (byte)200;
				Color32 window = new Color32(95, 106, 108, emission);
				Vector3 bottomNear = new Vector3(x, y - 0.65f, z - 0.55f);
				Vector3 topNear = new Vector3(x, y + 0.65f, z - 0.55f);
				Vector3 topFar = new Vector3(x, y + 0.65f, z + 0.55f);
				Vector3 bottomFar = new Vector3(x, y - 0.65f, z + 0.55f);
				if (faceSign > 0f)
					mesh.Quad(bottomNear, topNear, topFar, bottomFar, window);
				else
					mesh.Quad(bottomFar, topFar, topNear, bottomNear, window);
			}
		}

		// The near end remains visible while approaching the city along +Z.
		float nearZ = position.z - depth * 0.5f;
		int frontColumns = Mathf.Max(1, Mathf.FloorToInt(width / 3f));
		Color32 panel = new Color32(129, 129, 122, 0);
		for (int floor = 0; floor < floors; floor++)
		{
			float baseY = position.y + floor * 2.9f;
			mesh.Quad(new Vector3(position.x - width * 0.5f, baseY + 0.13f, nearZ - 0.01f),
				new Vector3(position.x - width * 0.5f, baseY + 0.22f, nearZ - 0.01f),
				new Vector3(position.x + width * 0.5f, baseY + 0.22f, nearZ - 0.01f),
				new Vector3(position.x + width * 0.5f, baseY + 0.13f, nearZ - 0.01f), panel);
			for (int column = 0; column < frontColumns; column++)
			{
				float centerX = position.x - width * 0.5f + width * (column + 0.5f) / frontColumns;
				byte emission = ((floor * 11 + column * 5 + variant + 1) & 3) == 0 ? (byte)0 : (byte)200;
				Color32 window = new Color32(95, 106, 108, emission);
				mesh.Quad(new Vector3(centerX - 0.55f, baseY + 0.85f, nearZ - 0.02f),
					new Vector3(centerX - 0.55f, baseY + 2.15f, nearZ - 0.02f),
					new Vector3(centerX + 0.55f, baseY + 2.15f, nearZ - 0.02f),
					new Vector3(centerX + 0.55f, baseY + 0.85f, nearZ - 0.02f), window);
			}
		}
	}

	internal static void Mountain(EnvironmentMesh mesh, Vector3 position, float width, float depth, float height, int variant)
	{
		float[] heights = { 0.12f, 0.60f + (variant & 3) * 0.035f, 0.42f, 1f,
			0.38f, 0.60f + ((variant >> 2) & 3) * 0.045f, 0.15f };
		var points = new Vector3[heights.Length, 5];
		float ridgeOffset = ((variant & 7) - 3.5f) * depth * 0.012f;
		for (int i = 0; i < heights.Length; i++)
		{
			float x = position.x + width * (i / (heights.Length - 1f) - 0.5f);
			float ridgeY = position.y + height * heights[i];
			points[i, 0] = new Vector3(x, position.y, position.z - depth * 0.5f);
			points[i, 1] = new Vector3(x, position.y + height * heights[i] * 0.36f, position.z - depth * 0.24f);
			points[i, 2] = new Vector3(x, ridgeY, position.z + ridgeOffset);
			points[i, 3] = new Vector3(x, position.y + height * heights[i] * 0.28f, position.z + depth * 0.26f);
			points[i, 4] = new Vector3(x, position.y, position.z + depth * 0.5f);
		}

		for (int i = 0; i < heights.Length - 1; i++)
		{
			byte shade = (byte)((variant + i * 3) & 7);
			Color32 grass = new Color32((byte)(91 + shade), (byte)(122 + shade), (byte)(75 + shade), 0);
			Color32 rock = new Color32((byte)(104 + shade), (byte)(119 + shade), (byte)(116 + shade), 0);
			mesh.Quad(points[i, 0], points[i, 1], points[i + 1, 1], points[i + 1, 0], grass);
			mesh.Quad(points[i, 1], points[i, 2], points[i + 1, 2], points[i + 1, 1], rock);
			mesh.Quad(points[i, 2], points[i, 3], points[i + 1, 3], points[i + 1, 2], rock);
			mesh.Quad(points[i, 3], points[i, 4], points[i + 1, 4], points[i + 1, 3], grass);
		}
		Color32 end = new Color32(99, 115, 98, 0);
		mesh.Triangle(points[0, 4], points[0, 2], points[0, 0], end);
		int last = heights.Length - 1;
		mesh.Triangle(points[last, 0], points[last, 2], points[last, 4], end);
	}

	private static void Pyramid(EnvironmentMesh mesh, Vector3 baseCenter, float radius, float height, Color32 color)
	{
		Vector3 a = baseCenter + new Vector3(-radius, 0f, -radius);
		Vector3 b = baseCenter + new Vector3(radius, 0f, -radius);
		Vector3 c = baseCenter + new Vector3(radius, 0f, radius);
		Vector3 d = baseCenter + new Vector3(-radius, 0f, radius);
		Vector3 top = baseCenter + Vector3.up * height;
		mesh.Triangle(a, top, b, color);
		mesh.Triangle(b, top, c, color);
		mesh.Triangle(c, top, d, color);
		mesh.Triangle(d, top, a, color);
	}

	private static void CrossedBlades(EnvironmentMesh mesh, Vector3 position, float halfWidth, float height, Color32 color)
	{
		Vector3 left = position + Vector3.left * halfWidth;
		Vector3 right = position + Vector3.right * halfWidth;
		Vector3 back = position + Vector3.back * halfWidth;
		Vector3 forward = position + Vector3.forward * halfWidth;
		Vector3 top = Vector3.up * height;
		mesh.Quad(left, left + top, right + top, right, color);
		mesh.Quad(right, right + top, left + top, left, color);
		mesh.Quad(back, back + top, forward + top, forward, color);
		mesh.Quad(forward, forward + top, back + top, back, color);
	}
}
