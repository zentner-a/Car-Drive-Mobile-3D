using UnityEngine;
using UnityEngine.Rendering;

public sealed class CarBrakeLights : MonoBehaviour
{
	private const string BrakeMaterialName = "Brake_Lights";
	private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
	private static readonly Color BrakeEmission = new Color(4.4f, 0.24f, 0.045f);

	private TrafficCar car;
	private CarController player;
	private Material lamps;
	private MeshRenderer glow;
	private Mesh glowMesh;
	private Bounds lensBounds;
	private Color tailEmission;
	private bool braking;
	private bool isArticulatedPart;

	private void Awake()
	{
		car = GetComponent<TrafficCar>();
		if (car == null)
		{
			car = GetComponentInParent<TrafficCar>();
			isArticulatedPart = car != null;
		}
		player = GetComponent<CarController>();
		if (car == null && player == null)
		{
			enabled = false;
			return;
		}
		bool hasLensBounds = false;
		foreach (var renderer in GetComponentsInChildren<MeshRenderer>(true))
		{
			var mesh = renderer.GetComponent<MeshFilter>()?.sharedMesh;
			var materials = renderer.sharedMaterials;
			bool changed = false;
			for (int i = 0; i < materials.Length; i++)
			{
				var source = materials[i];
				if (source == null || source.name != BrakeMaterialName || !source.HasProperty(EmissionColor))
					continue;
				if (lamps == null)
				{
					lamps = new Material(source);
					tailEmission = source.GetColor(EmissionColor) * 0.2f;
					if (isArticulatedPart && Mathf.Max(tailEmission.r, tailEmission.g, tailEmission.b) <= 0f)
						tailEmission = new Color(0.4f, 0.02f, 0.005f);
					lamps.EnableKeyword("_EMISSION");
					ApplyBrightness();
				}
				materials[i] = lamps;
				changed = true;
				if (mesh != null && i < mesh.subMeshCount)
				{
					var localBounds = GetLocalLensBounds(renderer.transform, mesh.GetSubMesh(i).bounds);
					if (hasLensBounds)
						lensBounds.Encapsulate(localBounds);
					else
						lensBounds = localBounds;
					hasLensBounds = true;
				}
			}
			if (changed)
				renderer.sharedMaterials = materials;
		}
		enabled = lamps != null;
	}

	private Bounds GetLocalLensBounds(Transform lens, Bounds bounds)
	{
		Matrix4x4 toCar = transform.worldToLocalMatrix * lens.localToWorldMatrix;
		var result = new Bounds(toCar.MultiplyPoint3x4(bounds.center), Vector3.zero);
		for (int corner = 0; corner < 8; corner++)
		{
			Vector3 point = new Vector3(
				(corner & 1) == 0 ? bounds.min.x : bounds.max.x,
				(corner & 2) == 0 ? bounds.min.y : bounds.max.y,
				(corner & 4) == 0 ? bounds.min.z : bounds.max.z);
			result.Encapsulate(toCar.MultiplyPoint3x4(point));
		}
		return result;
	}

	private void CreateGlow(Bounds bounds)
	{
		var material = Resources.Load<Material>("TrafficBrakeGlow");
		if (material == null || bounds.size.x <= 0f)
			return;

		var vertices = new Vector3[8];
		float halfWidth = Mathf.Clamp(bounds.size.x * 0.35f, 0.36f, 0.6f);
		float halfHeight = Mathf.Clamp(bounds.size.y * 1.5f, 0.34f, 0.42f);
		for (int side = 0; side < 2; side++)
		{
			float x = bounds.center.x + (side * 2 - 1) * bounds.size.x * 0.36f;
			float y = bounds.center.y;
			float z = bounds.min.z - 0.04f;
			int first = side * 4;
			vertices[first] = new Vector3(x - halfWidth, y - halfHeight, z);
			vertices[first + 1] = new Vector3(x - halfWidth, y + halfHeight, z);
			vertices[first + 2] = new Vector3(x + halfWidth, y + halfHeight, z);
			vertices[first + 3] = new Vector3(x + halfWidth, y - halfHeight, z);
		}

		glowMesh = new Mesh { name = "Traffic brake glow" };
		glowMesh.vertices = vertices;
		glowMesh.uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right, Vector2.zero, Vector2.up, Vector2.one, Vector2.right };
		glowMesh.triangles = new[] { 0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7 };
		glowMesh.UploadMeshData(true);

		var glowObject = new GameObject("Brake glow", typeof(MeshFilter), typeof(MeshRenderer));
		glowObject.layer = gameObject.layer;
		glowObject.transform.SetParent(transform, false);
		glowObject.GetComponent<MeshFilter>().sharedMesh = glowMesh;
		glow = glowObject.GetComponent<MeshRenderer>();
		glow.sharedMaterial = material;
		glow.shadowCastingMode = ShadowCastingMode.Off;
		glow.receiveShadows = false;
		glow.enabled = false;
	}

	private void LateUpdate()
	{
		bool isBraking = car != null ? car.IsBraking : player != null && player.IsBraking;
		if (braking == isBraking)
			return;
		braking = isBraking;
		ApplyBrightness();
	}

	private void ApplyBrightness()
	{
		lamps.SetColor(EmissionColor, braking ? BrakeEmission : tailEmission);
		if (!isArticulatedPart && braking && glow == null && lensBounds.size.x > 0f)
			CreateGlow(lensBounds);
		if (glow != null)
			glow.enabled = braking;
	}

	private void OnDisable()
	{
		if (isArticulatedPart && lamps != null)
		{
			braking = false;
			ApplyBrightness();
		}
	}

	private void OnDestroy()
	{
		if (lamps != null)
			Destroy(lamps);
		if (glow != null)
			Destroy(glow.gameObject);
		if (glowMesh != null)
			Destroy(glowMesh);
	}
}
