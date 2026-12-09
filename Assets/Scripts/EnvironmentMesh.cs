using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// A single material can render an entire scenery section. Alpha carries window emission.
internal sealed class EnvironmentMesh
{
	private readonly List<Vector3> vertices = new List<Vector3>();
	private readonly List<Vector3> normals = new List<Vector3>();
	private readonly List<Color32> colors = new List<Color32>();
	private readonly List<int> indices = new List<int>();

	internal bool IsEmpty => vertices.Count == 0;

	internal void Clear()
	{
		vertices.Clear();
		normals.Clear();
		colors.Clear();
		indices.Clear();
	}

	internal void Triangle(Vector3 a, Vector3 b, Vector3 c, Color32 color)
	{
		Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
		int first = vertices.Count;
		vertices.Add(a);
		vertices.Add(b);
		vertices.Add(c);
		for (int i = 0; i < 3; i++)
		{
			normals.Add(normal);
			colors.Add(color);
			indices.Add(first + i);
		}
	}

	internal void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color32 color)
	{
		Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
		int first = vertices.Count;
		vertices.Add(a);
		vertices.Add(b);
		vertices.Add(c);
		vertices.Add(d);
		for (int i = 0; i < 4; i++)
		{
			normals.Add(normal);
			colors.Add(color);
		}
		indices.Add(first);
		indices.Add(first + 1);
		indices.Add(first + 2);
		indices.Add(first);
		indices.Add(first + 2);
		indices.Add(first + 3);
	}

	internal void Box(Vector3 center, Vector3 size, Color32 color, float yaw = 0f)
	{
		float angle = yaw * Mathf.Deg2Rad;
		float sin = Mathf.Sin(angle);
		float cos = Mathf.Cos(angle);
		Vector3 right = new Vector3(cos, 0f, -sin) * (size.x * 0.5f);
		Vector3 up = Vector3.up * (size.y * 0.5f);
		Vector3 forward = new Vector3(sin, 0f, cos) * (size.z * 0.5f);
		Vector3 lbf = center - right - up - forward;
		Vector3 rbf = center + right - up - forward;
		Vector3 lbn = center - right - up + forward;
		Vector3 rbn = center + right - up + forward;
		Vector3 ltf = lbf + up * 2f;
		Vector3 rtf = rbf + up * 2f;
		Vector3 ltn = lbn + up * 2f;
		Vector3 rtn = rbn + up * 2f;
		Quad(ltf, ltn, rtn, rtf, color);
		Quad(lbf, ltf, rtf, rbf, color);
		Quad(rbn, rtn, ltn, lbn, color);
		Quad(lbn, ltn, ltf, lbf, color);
		Quad(rbf, rtf, rtn, rbn, color);
		Quad(lbn, lbf, rbf, rbn, color);
	}

	internal void Build(Mesh mesh)
	{
		mesh.Clear();
		mesh.indexFormat = vertices.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
		mesh.SetVertices(vertices);
		mesh.SetNormals(normals);
		mesh.SetColors(colors);
		mesh.SetTriangles(indices, 0, false);
		mesh.RecalculateBounds();
	}
}
