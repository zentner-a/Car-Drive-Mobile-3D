using UnityEngine;

public class DayNightCycle : MonoBehaviour
{
	[Header("Sun")]
	[SerializeField] private Transform sunTransform;
	[SerializeField] private Light sunLight;

	[Header("Cycle speed")]
	[SerializeField] [Tooltip("Длительность полного цикла суток в секундах. Чем меньше — тем быстрее смена дня и ночи.")] private float cycleDuration = 240f;

	[Header("Colors")]
	[SerializeField] private Color noonColor = Color.white;
	[SerializeField] private Color sunriseSunsetColor = new Color(1f, 0.55f, 0.3f);
	[SerializeField] private Color nightColor = new Color(0.15f, 0.2f, 0.35f);

	[Header("Ambient & Fog")]
	[SerializeField] private Color noonAmbient = new Color(0.4f, 0.4f, 0.4f);
	[SerializeField] private Color nightAmbient = new Color(0.005f, 0.006f, 0.009f);
	[SerializeField] private bool updateFogColor = true;

	[Header("Intensity")]
	[SerializeField] private float noonIntensity = 1f;
	[SerializeField] [Range(0f, 1f)] private float nightIntensity = 0f;

	[Range(0f, 1f)]
	[SerializeField] private float timeOfDay = 0.5f;
	private static readonly Vector3 SunriseDirection = new Vector3(0.8f, 0f, 0.6f);
	private static readonly Vector3 NoonDirection = Quaternion.AngleAxis(20f, SunriseDirection) * Vector3.up;
	private static readonly Vector3 OrbitNormal = Vector3.Cross(SunriseDirection, NoonDirection);
	private float dayAmbientIntensity;
	private float dayReflectionIntensity;
	internal float TimeOfDay => timeOfDay;
	internal float NightFactor { get; private set; }
	internal float SunElevation { get; private set; }

	private void OnValidate()
	{
		if (sunTransform == null && sunLight != null)
			sunTransform = sunLight.transform;
		if (sunLight == null && sunTransform != null)
			sunLight = sunTransform.GetComponent<Light>();
	}

	private void Awake()
	{
		dayAmbientIntensity = RenderSettings.ambientIntensity;
		dayReflectionIntensity = RenderSettings.reflectionIntensity;

		if (sunTransform == null && sunLight != null)
			sunTransform = sunLight.transform;
		if (sunLight == null && sunTransform != null)
			sunLight = sunTransform.GetComponent<Light>();
		ApplyTimeOfDay();
	}

	private void Update()
	{
		if (cycleDuration <= 0f)
			return;

		timeOfDay = Mathf.Repeat(timeOfDay + Time.deltaTime / cycleDuration, 1f);

		ApplyTimeOfDay();
	}

	private void ApplyTimeOfDay()
	{
		// Орбита проходит через восток на рассвете и запад на закате.
		float hourAngle = (timeOfDay - 0.25f) * 2f * Mathf.PI;
		Vector3 sunDirection = SunriseDirection * Mathf.Cos(hourAngle) + NoonDirection * Mathf.Sin(hourAngle);
		float elevation = Mathf.Asin(Mathf.Clamp(sunDirection.y, -1f, 1f)) * Mathf.Rad2Deg;
		SunElevation = elevation;
		NightFactor = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-3f, -11f, elevation));
		float dayFactor = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-12f, 25f, elevation));

		if (sunTransform != null)
			sunTransform.rotation = Quaternion.LookRotation(-sunDirection, OrbitNormal);

		if (sunLight != null)
		{
			float twilight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-12f, 0f, elevation));
			float noon = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(11f, 40f, elevation));
			float directLight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 24f, elevation));
			Color twilightColor = Color.Lerp(nightColor, sunriseSunsetColor, twilight);
			sunLight.color = Color.Lerp(twilightColor, noonColor, noon);
			sunLight.intensity = Mathf.Lerp(nightIntensity, noonIntensity, directLight);
		}

		RenderSettings.ambientLight = Color.Lerp(nightAmbient, noonAmbient, dayFactor);
		RenderSettings.ambientIntensity = dayAmbientIntensity * Mathf.Lerp(0.08f, 1f, dayFactor);
		RenderSettings.reflectionIntensity = dayReflectionIntensity * Mathf.Lerp(0.10f, 1f, dayFactor);
		if (updateFogColor)
			RenderSettings.fogColor = RenderSettings.ambientLight;
	}
}
