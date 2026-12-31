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
	private (GarageCar car, GameObject model, Color? paint, HeadlightType lights, BeamTint tint) shown, outgoing;
	private (GarageCar car, Color? paint, HeadlightType lights, BeamTint tint, int direction) pending;
	private RawImage outgoingImage;
	private RawImage incomingImage;
	private RenderTexture outgoingOutput;
	private float transitionStart, transitionDuration;
	private Vector2 incomingStart, outgoingStart;
	private float incomingAlpha, outgoingAlpha, outgoingEndX;
	private const float TransitionDuration = 0.24f;
	private const float SettleDuration = 0.06f;

	public void Show(GarageCar car, Color? paint, HeadlightType lights, BeamTint tint, int direction = 0)
	{
		var model = car.Model;
		var requested = (car, model, paint, lights, tint);
		if (shown.Equals(requested) && (output == null || output.IsCreated()))
		{
			pending = default;
			return;
		}
		if (target == null) return;
		bool returning = outgoingImage != null && outgoing.Equals(requested)
			&& (outgoingOutput == null || outgoingOutput.IsCreated());
		if (incomingImage != null && !returning)
		{
			// Never replace a visible texture. Later requests share the same deadline.
			pending = (car, paint, lights, tint, direction);
			if (transitionDuration - (Time.unscaledTime - transitionStart) > SettleDuration)
			{
				CapturePose();
				transitionStart = Time.unscaledTime;
				transitionDuration = SettleDuration;
			}
			return;
		}

		pending = default;
		ReleaseScene();
		if (returning)
		{
			// Keep the draw order and the exact pose of both visible layers on reversal.
			(incomingImage, outgoingImage) = (outgoingImage, incomingImage);
			(output, outgoingOutput) = (outgoingOutput, output);
			(shown, outgoing) = (outgoing, shown);
			target.texture = incomingImage.texture;
		}
		else
		{
			if (target.texture != null)
			{
				outgoingImage = CreateTransitionImage("Showroom outgoing", target.texture);
				outgoingOutput = output;
				output = null;
				outgoing = shown;
			}
			ReleaseOutput(ref output);
			RenderPreview(car, model, paint, lights, tint);
			shown = requested;
			incomingImage = CreateTransitionImage("Showroom incoming", target.texture);
		}
		BeginTransition(outgoing.car != null && outgoing.car != car ? direction : 0, returning);
	}

	private void RenderPreview(GarageCar car, GameObject model, Color? paint, HeadlightType lights, BeamTint tint)
	{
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
			ReleaseScene();
			target.texture = car.Preview;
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
		instance.SetActive(false);
		target.texture = output;
		if (fit != null)
			fit.aspectRatio = (float)Width / Height;
	}

	private RawImage CreateTransitionImage(string name, Texture texture)
	{
		var node = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
		var rect = (RectTransform)node.transform;
		rect.SetParent(target.transform, false);
		rect.anchorMin = Vector2.zero;
		rect.anchorMax = Vector2.one;
		rect.offsetMin = Vector2.zero;
		rect.offsetMax = Vector2.zero;
		var image = node.GetComponent<RawImage>();
		image.texture = texture;
		image.color = target.color;
		image.raycastTarget = false;
		return image;
	}

	private void CapturePose()
	{
		incomingStart = incomingImage.rectTransform.anchoredPosition;
		incomingAlpha = incomingImage.color.a;
		if (outgoingImage != null)
		{
			outgoingStart = outgoingImage.rectTransform.anchoredPosition;
			outgoingAlpha = outgoingImage.color.a;
		}
	}

	private void BeginTransition(int direction, bool returning)
	{
		float distance = target.rectTransform.rect.width * 0.12f * Mathf.Clamp(direction, -1, 1);
		CapturePose();
		outgoingEndX = direction == 0 ? outgoingStart.x : -distance;
		if (!returning)
		{
			incomingStart = new Vector2(distance, 0f);
			incomingAlpha = 0f;
		}
		target.canvasRenderer.SetAlpha(0f);
		transitionStart = Time.unscaledTime;
		transitionDuration = TransitionDuration;
		UpdateTransition(0f);
	}

	private void Update()
	{
		if (incomingImage == null) return;
		float progress = Mathf.Clamp01((Time.unscaledTime - transitionStart) / transitionDuration);
		UpdateTransition(progress);
		if (progress < 1f) return;
		var next = pending;
		FinishTransition();
		if (next.car != null) Show(next.car, next.paint, next.lights, next.tint, next.direction);
	}

	private void UpdateTransition(float progress)
	{
		float eased = 1f - (1f - progress) * (1f - progress);
		if (outgoingImage != null)
		{
			outgoingImage.rectTransform.anchoredPosition = Vector2.Lerp(outgoingStart, new Vector2(outgoingEndX, 0f), eased);
			var color = target.color;
			color.a = outgoingAlpha * (1f - eased);
			outgoingImage.color = color;
		}
		incomingImage.rectTransform.anchoredPosition = incomingStart * (1f - eased);
		var incomingColor = target.color;
		incomingColor.a = Mathf.Lerp(incomingAlpha, incomingColor.a, eased);
		incomingImage.color = incomingColor;
	}

	private void FinishTransition()
	{
		pending = default;
		if (outgoingImage != null) { outgoingImage.gameObject.SetActive(false); Destroy(outgoingImage.gameObject); }
		if (incomingImage != null) { incomingImage.gameObject.SetActive(false); Destroy(incomingImage.gameObject); }
		outgoingImage = null;
		incomingImage = null;
		if (target != null) target.canvasRenderer.SetAlpha(1f);
		outgoing = default;
		ReleaseOutput(ref outgoingOutput);
	}

	private static void ReleaseOutput(ref RenderTexture texture)
	{
		if (texture == null) return;
		texture.Release();
		Destroy(texture);
		texture = null;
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
		FinishTransition();
		if (target != null) target.texture = null;
		ReleaseScene();
		ReleaseOutput(ref output);
		shown = default;
	}

	private void ReleaseScene()
	{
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
		instance = null;
		cameraObject = null;
		previewCamera = null;
	}

	private void OnDisable() => FinishTransition();
	private void OnDestroy() => Clear();
}
