using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

public class CarHeadlights : MonoBehaviour
{
	[Header("Фары машины")]
	[SerializeField] private Light[] headlights;
	[SerializeField] private CarHeadlightCatalog catalog;
	[SerializeField] private GameObject model;
	[SerializeField] private Texture2D reflectorCookie;
	[SerializeField] private Texture2D projectorCookie;

	[Header("Солнце (направленный свет)")]
	[SerializeField] private Light sunLight;

	[Header("Пороги")]
	[SerializeField] [Tooltip("Высота Солнца над горизонтом, ниже которой включаются фары, в градусах.")] private float nightAngleThreshold = 0f;

	private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
	private static readonly int EmissionMap = Shader.PropertyToID("_EmissionMap");
	private readonly Dictionary<Material, Material> lenses = new Dictionary<Material, Material>();
	private Color lensColor;
	private bool isOn;
	private CarSetup? playerProfile;

	internal float NightAngleThreshold => nightAngleThreshold;

	internal CarHeadlightCatalogEntry PerformanceFor(GameObject model) => catalog != null ? catalog.GetEntry(model) : null;

	private void Awake()
	{
		// У машины игрока модель подгружается PlayerCarLoader'ом в рантайме,
		// поэтому источники собираем самостоятельно. Приоритет — у встроенных
		// в FBX источников света (как было в исходной сцене с zhiguli).
		// Если в модели своих источников нет (mustang, urus), создаём споты
		// на якорях headlight_l/headlight_r — как для трафика.
		if ((headlights == null || headlights.Length == 0) && GetComponent<CarController>() != null)
		{
			var embedded = GetComponentsInChildren<Light>(true);
			headlights = embedded != null && embedded.Length > 0
				? embedded
				: new[] { GetOrCreateAnchorLight("headlight_l"), GetOrCreateAnchorLight("headlight_r") };
		}

		if (headlights == null || headlights.Length == 0)
			return;

		// Если солнце не назначено в инспекторе, ищем направленный свет на сцене
		if (sunLight == null)
		{
			var lights = FindObjectsByType<Light>();
			foreach (var l in lights)
			{
				if (l.type == LightType.Directional)
				{
					sunLight = l;
					break;
				}
			}
		}

		if (playerProfile.HasValue)
			ApplyProfile(playerProfile.Value.Lights, playerProfile.Value.Tint);
		else if (catalog != null)
			ApplyProfile(catalog.GetHeadlightType(model));
		UpdateLighting(force: true);
	}

	/// <summary>
	/// Связывает фары с исходной моделью-источником (ассетом префаба),
	/// чтобы каталог мог подобрать тип оптики. Вызывает PlayerCarLoader.
	/// </summary>
	internal void BindModel(GameObject sourceModel, CarSetup? profile)
	{
		model = sourceModel;
		playerProfile = profile;
	}

	internal void CreateForTraffic(GameObject trafficModel, GameObject instance)
	{
		HeadlightType type = catalog != null ? catalog.GetHeadlightType(trafficModel) : HeadlightType.None;
		if (type == HeadlightType.None)
			return;

		var lights = instance.AddComponent<CarHeadlights>();
		lights.sunLight = sunLight;
		lights.nightAngleThreshold = nightAngleThreshold;
		lights.reflectorCookie = reflectorCookie;
		lights.projectorCookie = projectorCookie;
		lights.headlights = new[] { lights.CreateSpot("headlight_l"), lights.CreateSpot("headlight_r") };
		lights.ApplyProfile(type);
		lights.UpdateLighting(force: true);
	}

	private Light GetOrCreateAnchorLight(string anchorName)
	{
		foreach (var anchor in GetComponentsInChildren<Transform>(true))
		{
			if (anchor.name != anchorName)
				continue;
			var lamp = anchor.GetComponent<Light>();
			if (lamp == null)
			{
				lamp = anchor.gameObject.AddComponent<Light>();
				lamp.enabled = false;
			}
			return lamp;
		}
		return null;
	}

	private Light CreateSpot(string anchorName)
	{
		foreach (var anchor in GetComponentsInChildren<Transform>(true))
		{
			if (anchor.name != anchorName)
				continue;
			var lamp = anchor.gameObject.AddComponent<Light>();
			lamp.enabled = false;
			return lamp;
		}
		return null;
	}

	internal static int RangeFor(HeadlightType type) => type == HeadlightType.LedProjector ? 40 : 32;

	internal static Color BeamColor(HeadlightType type, BeamTint tint) => tint switch
	{
		BeamTint.Amber => new Color(1f, .73f, .38f),
		BeamTint.White => Color.white,
		BeamTint.Ice => new Color(.58f, .79f, 1f),
		_ => type == HeadlightType.LedProjector ? new Color(.79f, .88f, 1f) : new Color(1f, .88f, .70f)
	};

	private void ApplyProfile(HeadlightType type, BeamTint tint = BeamTint.Factory)
	{
		if (type == HeadlightType.None)
			return;

		bool led = type == HeadlightType.LedProjector;
		Color lightColor = BeamColor(type, tint);
		lensColor = lightColor * (led ? 3.69f : 1.8f);
		foreach (var lamp in headlights)
		{
			if (lamp == null)
				continue;
			lamp.type = LightType.Spot;
			float offsetX = transform.InverseTransformPoint(lamp.transform.position).x;
			float yaw = Mathf.Sign(offsetX) * 2.5f;
			lamp.transform.rotation = transform.rotation * Quaternion.Euler(0.69f, yaw, 0f);
			lamp.shadows = LightShadows.Hard;
			lamp.GetUniversalAdditionalLightData().additionalLightsShadowResolutionTier =
				UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierMedium;
			lamp.useColorTemperature = false;
			lamp.color = lightColor;
			lamp.cookie = led ? projectorCookie : reflectorCookie;
			lamp.spotAngle = 90f;
			lamp.innerSpotAngle = 60f;
			lamp.range = RangeFor(type);
			lamp.intensity = led ? 780f : 520f;
		}

		foreach (var renderer in GetComponentsInChildren<MeshRenderer>(true))
		{
			var materials = renderer.sharedMaterials;
			bool changed = false;
			for (int i = 0; i < materials.Length; i++)
			{
				var source = materials[i];
				if (source == null || !source.HasProperty(EmissionColor))
					continue;
				bool hasMask = source.name == "Details" && source.HasProperty(EmissionMap) && source.GetTexture(EmissionMap) != null;
				if (source.name != "HeadlightLens" && !hasMask)
					continue;
				if (!lenses.TryGetValue(source, out var lens))
				{
					lens = new Material(source);
					lenses.Add(source, lens);
				}
				materials[i] = lens;
				changed = true;
			}
			if (changed)
				renderer.sharedMaterials = materials;
		}
	}

	private void OnEnable() => UpdateLighting(force: true);

	private void LateUpdate() => UpdateLighting();

	private void UpdateLighting(bool force = false)
	{
		if (headlights == null)
			return;

		bool isNight = sunLight != null && -sunLight.transform.forward.y < Mathf.Sin(nightAngleThreshold * Mathf.Deg2Rad);
		if (!force && isNight == isOn)
			return;

		isOn = isNight;
		foreach (var lens in lenses.Values)
		{
			lens.SetColor(EmissionColor, isOn ? lensColor : Color.black);
			if (isOn)
				lens.EnableKeyword("_EMISSION");
			else
				lens.DisableKeyword("_EMISSION");
		}
		SetSpotLights(isOn);
	}

	private void SetSpotLights(bool on)
	{
		foreach (var h in headlights)
		{
			if (h != null)
				h.enabled = on;
		}
	}

	private void OnDestroy()
	{
		foreach (var lens in lenses.Values)
			Destroy(lens);
	}
}
