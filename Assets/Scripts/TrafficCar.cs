using System.Collections;
using UnityEngine;

public class TrafficCar : MonoBehaviour
{
	[Header("Movement")]
	public float speed = 10f;
	public int laneIndex = 1;

	[Header("Crash Effect")]
	[SerializeField] private float crashSpinSpeed = 270f;
	[SerializeField] private float bounceBackDistance = 2f;
	[SerializeField] private float crashDuration = 1f;

	private const float MinimumFollowingGap = 2.5f;
	private const float FollowingHeadway = 0.55f;
	private const float FollowingResponseTime = 1.4f;
	private const float Acceleration = 2.2f;
	private const float Braking = 3f;
	private const string BodyPaintName = "BodyPaint";
	private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
	private BoxCollider hitbox;
	private Rigidbody body;
	private Material bodyPaint;
	private CarController road;
	private RoadGenerator variableRoad;
	private TrafficCar leader;
	private float direction;
	private float minZOffset;
	private float maxZOffset;
	private float currentSpeed;
	private bool isCrashed = false;
	private Coroutine crashRoutine;
	internal bool IsBraking { get; private set; }
	internal bool TravelsForward => direction > 0f;
	private float RoadScrollSpeed => variableRoad != null ? variableRoad.ScrollSpeed :
		road != null ? road.ForwardSpeed : (TravelsForward ? speed : 0f);
	private float CruiseSpeed => GetRoadSpeed(speed);

	private void Awake()
	{
		direction = transform.forward.z < 0f ? -1f : 1f;
		currentSpeed = CruiseSpeed;
		if (GetComponent<CarBrakeLights>() == null)
			gameObject.AddComponent<CarBrakeLights>();

		// Назначаем тег Traffic, если он существует в проекте; иначе пропускаем,
		// чтобы не падать с ошибкой "Tag is not defined".
		if (IsTagDefined("Traffic"))
			gameObject.tag = "Traffic";

		hitbox = GetComponent<BoxCollider>();
		if (hitbox == null)
			hitbox = gameObject.AddComponent<BoxCollider>();
		hitbox.isTrigger = true;
		CarHitbox.FitToModel(hitbox);

		foreach (var lamp in GetComponentsInChildren<Light>())
			lamp.enabled = false;

		body = GetComponent<Rigidbody>();
		if (body == null)
			body = gameObject.AddComponent<Rigidbody>();
		body.isKinematic = true;
		body.useGravity = false;
		body.interpolation = RigidbodyInterpolation.Interpolate;

		Vector2 zOffsets = GetZOffsets(new Bounds(hitbox.center, hitbox.size), transform.localToWorldMatrix);
		minZOffset = zOffsets.x;
		maxZOffset = zOffsets.y;
	}

	internal void SetBodyColor(Color srgbColor)
	{
		if (bodyPaint == null)
		{
			foreach (var renderer in GetComponentsInChildren<MeshRenderer>(true))
			{
				var materials = renderer.sharedMaterials;
				bool changed = false;
				for (int i = 0; i < materials.Length; i++)
				{
					var source = materials[i];
					if (source == null || source.name != BodyPaintName || !source.HasProperty(BaseColor))
						continue;

					bodyPaint ??= new Material(source);
					materials[i] = bodyPaint;
					changed = true;
				}
				if (changed)
					renderer.sharedMaterials = materials;
			}
		}

		if (bodyPaint != null)
			bodyPaint.SetColor(BaseColor, srgbColor);
	}

	private void OnDestroy()
	{
		if (bodyPaint != null)
			Destroy(bodyPaint);
	}

	internal static Vector2 GetZOffsets(Bounds bounds, Matrix4x4 localToWorld)
	{
		Vector3 halfSize = bounds.extents;
		float halfLength = Mathf.Abs(localToWorld.m20) * halfSize.x
			+ Mathf.Abs(localToWorld.m21) * halfSize.y
			+ Mathf.Abs(localToWorld.m22) * halfSize.z;
		float centerZ = localToWorld.MultiplyVector(bounds.center).z;
		return new Vector2(centerZ - halfLength, centerZ + halfLength);
	}

	internal bool HasSpawnGap(float spawnNearZ, float spawnSpeed)
	{
		float otherSpeed = GetRoadSpeed(spawnSpeed);
		float leaderSpeed = TravelsForward ? otherSpeed : currentSpeed;
		float followerSpeed = TravelsForward ? currentSpeed : otherSpeed;
		float closingSpeed = Mathf.Max(0f, followerSpeed - leaderSpeed);
		float brakingDistance = closingSpeed * closingSpeed / (2f * Braking);
		float approachGap = Mathf.Max(brakingDistance, closingSpeed * FollowingResponseTime);
		return spawnNearZ - WorldZBounds.y >= GetDesiredGap(leaderSpeed) + approachGap;
	}

	private float GetRoadSpeed(float configuredSpeed) =>
		Mathf.Max(0f, variableRoad == null && TravelsForward
			? (road != null ? road.CruiseSpeed : RoadScrollSpeed) - configuredSpeed : configuredSpeed);

	internal void SetupMovement(CarController roadController, RoadGenerator currentRoad = null)
	{
		road = roadController;
		variableRoad = currentRoad;
		currentSpeed = CruiseSpeed;
		if (variableRoad != null)
		{
			Vector3 position = body.position;
			position.x = GetRoadX(position.z);
			body.position = position;
			transform.position = position;
		}
	}

	private float GetRoadX(float worldZ)
	{
		double distance = variableRoad.DistanceAt(worldZ);
		float centerOffset = hitbox.center.x * transform.lossyScale.x * direction;
		return variableRoad.RunAt(distance).Sample(distance).LaneX(laneIndex) - centerOffset;
	}

	internal void Follow(TrafficCar carAhead) => leader = carAhead;

	private void FixedUpdate()
	{
		if (isCrashed)
			return;

		Vector3 position = body.position;
		float targetSpeed = leader == null ? CruiseSpeed : GetFollowingSpeed();
		float previousSpeed = currentSpeed;
		float acceleration = targetSpeed < currentSpeed ? Braking : Acceleration;
		float deltaTime = Time.fixedDeltaTime;
		float nextSpeed = Mathf.MoveTowards(currentSpeed, targetSpeed, acceleration * deltaTime);

		// Торможение считаем относительно дороги, а прокрутку вычитаем при перемещении кузова.
		float stoppedZ = position.z - RoadScrollSpeed * deltaTime;
		if (leader != null)
		{
			float safeZ = leader.RearZ + leader.WorldVelocityZ * deltaTime - FrontOffset;
			float safeTravel = Mathf.Max(0f, direction * (safeZ - stoppedZ) - MinimumFollowingGap);
			nextSpeed = Mathf.Min(nextSpeed, safeTravel / deltaTime);
		}

		currentSpeed = nextSpeed;
		IsBraking = (previousSpeed - currentSpeed) / deltaTime >= 0.2f;
		position.z = stoppedZ + direction * currentSpeed * deltaTime;
		if (variableRoad != null)
			position.x = GetRoadX(position.z);
		body.MovePosition(position);
	}

	private float FrontOffset => TravelsForward ? maxZOffset : minZOffset;
	private float WorldVelocityZ => isCrashed ? 0f : direction * currentSpeed - RoadScrollSpeed;

	private Vector2 WorldZBounds => isCrashed
		? GetZOffsets(new Bounds(hitbox.center, hitbox.size), transform.localToWorldMatrix) + Vector2.one * transform.position.z
		: new Vector2(minZOffset, maxZOffset) + Vector2.one * body.position.z;

	private float RearZ
	{
		get
		{
			Vector2 bounds = WorldZBounds;
			return TravelsForward ? bounds.x : bounds.y;
		}
	}

	private float GetFollowingSpeed()
	{
		float gap = direction * (leader.RearZ - (body.position.z + FrontOffset));
		return Mathf.Clamp(leader.currentSpeed + (gap - GetDesiredGap(leader.currentSpeed)) / FollowingResponseTime, 0f, CruiseSpeed);
	}

	private static float GetDesiredGap(float roadSpeed)
	{
		return MinimumFollowingGap + FollowingHeadway * roadSpeed;
	}

	internal void StartCrashEffect()
	{
		if (isCrashed)
			return;

		isCrashed = true;
		currentSpeed = 0f;
		IsBraking = false;

		// Отключаем коллайдер, чтобы не было повторных срабатываний
		hitbox.enabled = false;
		body.interpolation = RigidbodyInterpolation.None;

		if (crashRoutine != null)
			StopCoroutine(crashRoutine);
		crashRoutine = StartCoroutine(CrashRoutine());
	}

	private IEnumerator CrashRoutine()
	{
		float spinDirection = Random.value > 0.5f ? 1f : -1f;
		float elapsed = 0f;

		// Небольшой "отскок" назад при ударе
		Vector3 startPos = transform.position;
		Vector3 targetPos = startPos + Vector3.forward * bounceBackDistance;

		while (elapsed < crashDuration)
		{
			elapsed += Time.unscaledDeltaTime;
			float t = Mathf.Clamp01(elapsed / crashDuration);
			
			// Ease out для плавной остановки
			float easedT = 1f - Mathf.Pow(1f - t, 3f);
			
			// Отскок назад
			transform.position = Vector3.Lerp(startPos, targetPos, easedT);
			
			// Вращение
			float currentSpinSpeed = Mathf.Lerp(crashSpinSpeed, 0f, easedT);
			transform.Rotate(0f, currentSpinSpeed * spinDirection * Time.unscaledDeltaTime, 0f, Space.World);
			
			// Микро-дрожание
			transform.position += new Vector3(
				Mathf.Sin(elapsed * 25f) * 0.015f * (1f - t),
				0f,
				Mathf.Cos(elapsed * 18f) * 0.01f * (1f - t)
			);

			yield return null;
		}
	}

	private static bool IsTagDefined(string tagName)
	{
		var go = new GameObject();
		bool result = false;
		try
		{
			go.tag = tagName;
			result = true;
		}
		catch (UnityEngine.UnityException)
		{
			result = false;
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(go);
		}
		return result;
	}
}
