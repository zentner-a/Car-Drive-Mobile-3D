using UnityEngine;

internal static class CarHitbox
{
	public static void FitToModel(BoxCollider collider)
	{
		if (!TryGetModelBounds(collider.transform, out Bounds bounds))
			return;

		collider.center = bounds.center;
		collider.size = bounds.size;
	}

	public static bool TryGetModelBounds(Transform root, out Bounds bounds)
	{
		// Используем только геометрию модели, без источников света и частиц.
		var renderers = root.GetComponentsInChildren<MeshRenderer>();
		if (renderers.Length == 0)
		{
			bounds = default;
			return false;
		}

		Matrix4x4 worldToCollider = root.worldToLocalMatrix;
		var first = renderers[0];
		bounds = new Bounds(worldToCollider.MultiplyPoint3x4(first.transform.TransformPoint(first.localBounds.center)), Vector3.zero);
		foreach (var renderer in renderers)
		{
			Bounds meshBounds = renderer.localBounds;
			Vector3 min = meshBounds.min;
			Vector3 max = meshBounds.max;
			Matrix4x4 meshToCollider = worldToCollider * renderer.transform.localToWorldMatrix;
			for (int corner = 0; corner < 8; corner++)
			{
				Vector3 point = new Vector3(
					(corner & 1) == 0 ? min.x : max.x,
					(corner & 2) == 0 ? min.y : max.y,
					(corner & 4) == 0 ? min.z : max.z);
				bounds.Encapsulate(meshToCollider.MultiplyPoint3x4(point));
			}
		}

		return true;
	}
}
