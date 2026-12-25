using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

/// <summary>Однокадровая витрина модели. Исходные материалы автомобиля не изменяются.</summary>
public sealed class ShowroomPreview : MonoBehaviour
{
	public RawImage target;
	public AspectRatioFitter fit;
	public Shader surface;

	private const int PreviewLayer = 31;
	private const int Width = 960;
	private const int Height = 480;
	private static readonly Vector3 PreviewPosition = new Vector3(10000f, 10000f, 10000f);
	private static readonly Vector3 ViewDirection = new Vector3(-0.82f, 0.22f, 0.54f).normalized;
	private static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
	private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
	private static readonly int MainTex = Shader.PropertyToID("_MainTex");
	private static readonly int ColorId = Shader.PropertyToID("_Color");
	private static readonly int EmissionMap = Shader.PropertyToID("_EmissionMap");
	private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
	private readonly List<Material> materials = new List<Material>();
	private GameObject instance;
	private GameObject cameraObject;
	private Camera previewCamera;
	private RenderTexture output;
	private GameObject shownModel;
	private Color? shownPaint;
	private HeadlightType shownLights;
	private BeamTint shownTint;

	public void Show(GarageCar car, Color? paint, HeadlightType lights, BeamTint tint)
	{
		var model = car.Model;
		if (model == shownModel && paint == shownPaint && lights == shownLights && tint == shownTint && output != null && output.IsCreated())
			return;
		Clear();
		if (target == null) return;
		if (model == null || surface == null || !surface.isSupported)
		{
			target.texture = car.Preview;
			return;
		}

		instance = Instantiate(model);
		instance.name = "Showroom model";
		instance.transform.SetPositionAndRotation(PreviewPosition, Quaternion.identity);
		SetLayer(instance.transform);

		foreach (var light in instance.GetComponentsInChildren<Light>(true))
			light.enabled = false;

		// ForceLOD alone does not make renderer.enabled reflect the selected level.
		foreach (var group in instance.GetComponentsInChildren<LODGroup>(true))
		{
			var levels = group.GetLODs();
			var first = new HashSet<Renderer>();
			if (levels.Length > 0)
				foreach (var renderer in levels[0].renderers)
					if (renderer != null) first.Add(renderer);
			for (int i = 1; i < levels.Length; i++)
				foreach (var renderer in levels[i].renderers)
					if (renderer != null && !first.Contains(renderer)) renderer.enabled = false;
			group.ForceLOD(0);
		}

		var renderers = instance.GetComponentsInChildren<MeshRenderer>(true);
		bool hasBounds = false;
		Bounds bounds = default;
		foreach (var renderer in renderers)
		{
			if (!renderer.enabled || !renderer.gameObject.activeInHierarchy)
				continue;
			if (!hasBounds)
			{
				bounds = renderer.bounds;
				hasBounds = true;
			}
			else
				bounds.Encapsulate(renderer.bounds);
			ReplaceMaterials(renderer, paint, lights, tint);
		}
		if (!hasBounds)
		{
			Clear();
			return;
		}

		output = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32)
		{
			name = "Showroom preview",
			antiAliasing = 2,
			useMipMap = false
		};
		output.Create();
		cameraObject = new GameObject("Showroom camera");
		previewCamera = cameraObject.AddComponent<Camera>();
		previewCamera.enabled = false;
		previewCamera.orthographic = true;
		previewCamera.clearFlags = CameraClearFlags.SolidColor;
		previewCamera.backgroundColor = Color.clear;
		previewCamera.cullingMask = 1 << PreviewLayer;
		previewCamera.nearClipPlane = 0.01f;
		previewCamera.farClipPlane = Mathf.Max(100f, bounds.size.magnitude * 8f);
		previewCamera.allowHDR = false;
		previewCamera.allowMSAA = true;
		previewCamera.targetTexture = output;
		var cameraData = previewCamera.GetUniversalAdditionalCameraData();
		cameraData.renderPostProcessing = false;
		cameraData.renderShadows = false;
		cameraObject.transform.SetPositionAndRotation(
			bounds.center + ViewDirection * Mathf.Max(10f, bounds.size.magnitude * 2f),
			Quaternion.LookRotation(-ViewDirection, Vector3.up));

		Frame(bounds);
		previewCamera.Render();
		shownModel = model;
		shownPaint = paint;
		shownLights = lights;
		shownTint = tint;
		instance.SetActive(false);
		target.texture = output;
		if (fit != null)
			fit.aspectRatio = (float)Width / Height;
	}

	private void Frame(Bounds bounds)
	{
		var cameraTransform = previewCamera.transform;
		float minX = float.PositiveInfinity, minY = float.PositiveInfinity;
		float maxX = float.NegativeInfinity, maxY = float.NegativeInfinity;
		for (int i = 0; i < 8; i++)
		{
			var corner = bounds.center + Vector3.Scale(bounds.extents, new Vector3(
				(i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
			var local = cameraTransform.InverseTransformPoint(corner);
			minX = Mathf.Min(minX, local.x);
			maxX = Mathf.Max(maxX, local.x);
			minY = Mathf.Min(minY, local.y);
			maxY = Mathf.Max(maxY, local.y);
		}
		cameraTransform.position += cameraTransform.right * ((minX + maxX) * 0.5f)
			+ cameraTransform.up * ((minY + maxY) * 0.5f);
		float aspect = (float)Width / Height;
		previewCamera.orthographicSize = Mathf.Max((maxY - minY) * 0.5f, (maxX - minX) * 0.5f / aspect) * 1.04f;
	}

	private void ReplaceMaterials(MeshRenderer renderer, Color? paint, HeadlightType lights, BeamTint tint)
	{
		var source = renderer.sharedMaterials;
		var replacement = new Material[source.Length];
		for (int i = 0; i < source.Length; i++)
		{
			var original = source[i];
			if (original == null)
				continue;
			var material = new Material(surface) { name = original.name + " (showroom)" };
			Texture texture = original.HasProperty(BaseMap) ? original.GetTexture(BaseMap) : null;
			if (texture == null && original.HasProperty(MainTex)) texture = original.GetTexture(MainTex);
			if (texture != null) material.SetTexture(BaseMap, texture);
			if (original.HasProperty(BaseMap))
			{
				material.SetTextureScale(BaseMap, original.GetTextureScale(BaseMap));
				material.SetTextureOffset(BaseMap, original.GetTextureOffset(BaseMap));
			}
			else if (original.HasProperty(MainTex))
			{
				material.SetTextureScale(BaseMap, original.GetTextureScale(MainTex));
				material.SetTextureOffset(BaseMap, original.GetTextureOffset(MainTex));
			}
			Color color = original.HasProperty(BaseColor) ? original.GetColor(BaseColor)
				: original.HasProperty(ColorId) ? original.GetColor(ColorId) : Color.white;
			if (paint.HasValue && original.name == "BodyPaint")
				color = paint.Value;
			material.SetColor(BaseColor, color);

			if (original.name == "HeadlightLens" || original.name == "Details")
			{
				Texture mask = original.HasProperty(EmissionMap) ? original.GetTexture(EmissionMap) : null;
				if (mask != null || original.name == "HeadlightLens")
				{
					material.SetTexture(EmissionMap, mask != null ? mask : Texture2D.whiteTexture);
					material.SetColor(EmissionColor, CarHeadlights.BeamColor(lights, tint) * .7f);
				}
			}
			replacement[i] = material;
			materials.Add(material);
		}
		renderer.sharedMaterials = replacement;
	}

	private static void SetLayer(Transform node)
	{
		node.gameObject.layer = PreviewLayer;
		foreach (Transform child in node)
			SetLayer(child);
	}

	public void Clear()
	{
		if (target != null && target.texture == output)
			target.texture = null;
		if (previewCamera != null)
			previewCamera.targetTexture = null;
		// Destroy is deferred until the end of the frame. Hide the old model
		// immediately so a second Show in the same frame cannot render both.
		if (instance != null)
		{
			instance.SetActive(false);
			Destroy(instance);
		}
		if (cameraObject != null) Destroy(cameraObject);
		foreach (var material in materials)
			if (material != null) Destroy(material);
		materials.Clear();
		if (output != null)
		{
			output.Release();
			Destroy(output);
		}
		instance = null;
		shownModel = null;
		cameraObject = null;
		previewCamera = null;
		output = null;
	}

	private void OnDestroy() => Clear();
}
