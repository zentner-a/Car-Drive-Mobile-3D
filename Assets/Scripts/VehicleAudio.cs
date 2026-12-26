using UnityEngine;

internal sealed class VehicleAudio : MonoBehaviour
{
	private const string Folder = "VehicleAudio/";
	private const float Range = 46f;
	// Скорость в м/с. При переходе на следующую передачу обороты плавно падают.
	private static readonly float[] ShiftSpeeds = { 0f, 12f, 22f, 34f, 49f, 66f, 86f };
	private CarController player;
	private TrafficCar traffic;
	private Transform listener;
	private AudioSource engine;
	private AudioSource tires;
	private AudioSource trailerTires;
	private int gear;
	private bool playing;

	internal static void AttachPlayer(CarController car, string model)
	{
		var sound = car.gameObject.AddComponent<VehicleAudio>();
		sound.player = car;
		sound.Initialize(model, null);
	}

	internal static void AttachTraffic(TrafficCar car, string model, Transform trailer = null)
	{
		var sound = car.gameObject.AddComponent<VehicleAudio>();
		sound.traffic = car;
		var camera = Camera.main;
		if (camera != null) sound.listener = camera.transform;
		sound.Initialize(model, trailer);
	}

	private void Initialize(string model, Transform trailer)
	{
		bool truck = model is "gazelle" or "isuzu" or "kamaz" or "volvo";
		var motor = Resources.Load<AudioClip>(Folder + model);
		var road = Resources.Load<AudioClip>(Folder + (truck ? "heavy" : "road"));
		engine = CreateLoop(gameObject, motor != null ? motor : Resources.Load<AudioClip>(Folder + "priora"));
		tires = CreateLoop(gameObject, road);
		if (trailer != null)
			trailerTires = CreateLoop(trailer.gameObject, road);
	}

	private AudioSource CreateLoop(GameObject owner, AudioClip clip)
	{
		var source = owner.AddComponent<AudioSource>();
		source.playOnAwake = false;
		source.loop = true;
		source.clip = clip;
		source.priority = player != null ? 40 : 150;
		if (traffic != null)
		{
			source.spatialBlend = 1f;
			source.dopplerLevel = 0.35f;
			source.rolloffMode = AudioRolloffMode.Linear;
			source.minDistance = 9f;
			source.maxDistance = Range;
		}
		return source;
	}

	private void LateUpdate()
	{
		bool isPlayer = player != null;
		float speed = isPlayer ? player.ForwardSpeed : traffic.ForwardSpeed;
		if (Time.timeScale == 0f || speed <= 0f || (isPlayer && player.IsCrashed) || OutOfRange())
		{
			StopLoops();
			return;
		}

		// Дорога движется под игроком. Обоим типам машин нужна скорость относительно покрытия.
		float pace = Mathf.Clamp01(speed / 40f);
		float pitch = isPlayer ? PlayerPitch(speed) : Mathf.Lerp(0.66f, 1.17f, pace);
		bool braking = isPlayer ? player.IsBraking : traffic.IsBraking;
		float gain = (isPlayer ? 0.55f : 0.28f) * Mathf.Clamp01(speed / 3f);
		float motorVolume = gain * (braking ? 0.42f : 0.8f + 0.2f * pace);
		float rolling = Mathf.Clamp01(speed / 85f);
		float tireVolume = gain * 0.76f * Mathf.Pow(rolling, 0.4f);
		float tirePitch = 0.72f + 0.72f * rolling;
		UpdateLoop(engine, motorVolume, pitch);
		UpdateLoop(tires, tireVolume, tirePitch);
		if (trailerTires != null)
			UpdateLoop(trailerTires, tireVolume * 0.75f, tirePitch * 0.97f);
		playing = true;
	}

	private bool OutOfRange()
	{
		if (listener == null) return false;
		Vector3 position = listener.position;
		return (transform.position - position).sqrMagnitude > Range * Range &&
			(trailerTires == null || (trailerTires.transform.position - position).sqrMagnitude > Range * Range);
	}

	private float PlayerPitch(float speed)
	{
		while (gear < ShiftSpeeds.Length - 2 && speed > ShiftSpeeds[gear + 1]) gear++;
		while (gear > 0 && speed < ShiftSpeeds[gear] - 2f) gear--;
		float progress = Mathf.InverseLerp(ShiftSpeeds[gear], ShiftSpeeds[gear + 1], speed);
		return Mathf.Lerp(gear == 0 ? 0.55f : 0.99f, 1.48f, progress);
	}

	private void UpdateLoop(AudioSource source, float volume, float pitch)
	{
		if (!playing)
		{
			source.volume = 0f;
			source.pitch = pitch;
			// Разные фазы у одинаковых машин, без изменения генератора случайных чисел трафика.
			source.timeSamples = (unchecked(source.GetHashCode() * 7919) & int.MaxValue) % source.clip.samples;
			source.Play();
		}
		source.pitch = Mathf.MoveTowards(source.pitch, pitch, 3f * Time.deltaTime);
		source.volume = Mathf.MoveTowards(source.volume, volume, 4f * Time.deltaTime);
	}

	private void OnDisable() => StopLoops();

	private void StopLoops()
	{
		if (!playing) return;
		engine.Stop();
		tires.Stop();
		if (trailerTires != null) trailerTires.Stop();
		playing = false;
		gear = 0;
	}
}
