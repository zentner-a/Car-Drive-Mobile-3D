using UnityEngine;

internal static class CarHitbox
{
	public static void FitToModel(BoxCollider collider)
	{
		// Используем только геометрию модели, без источников света и частиц.
		var renderers = collider.GetComponentsInChildren<MeshRenderer>();
		if (renderers.Length == 0)
			return;

		Matrix4x4 worldToCollider = collider.transform.worldToLocalMatrix;
		var first = renderers[0];
		var bounds = new Bounds(worldToCollider.MultiplyPoint3x4(first.transform.TransformPoint(first.localBounds.center)), Vector3.zero);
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

		collider.center = bounds.center;
		collider.size = bounds.size;
	}
}
