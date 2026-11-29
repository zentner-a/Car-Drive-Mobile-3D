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

	private const float FollowingGap = 0.5f;
	private BoxCollider hitbox;
	private Rigidbody body;
	private TrafficCar leader;
	private float minZOffset;
	private float maxZOffset;
	private bool isCrashed = false;
	private Coroutine crashRoutine;

	private void Awake()
	{
		// Назначаем тег Traffic, если он существует в проекте; иначе пропускаем,
		// чтобы не падать с ошибкой "Tag is not defined".
		if (IsTagDefined("Traffic"))
			gameObject.tag = "Traffic";

		hitbox = GetComponent<BoxCollider>();
		if (hitbox == null)
			hitbox = gameObject.AddComponent<BoxCollider>();
		hitbox.isTrigger = true;
		CarHitbox.FitToModel(hitbox);

		body = GetComponent<Rigidbody>();
		if (body == null)
			body = gameObject.AddComponent<Rigidbody>();
		body.isKinematic = true;
		body.useGravity = false;
		body.interpolation = RigidbodyInterpolation.Interpolate;

		Matrix4x4 localToWorld = transform.localToWorldMatrix;
		Vector3 halfSize = hitbox.size * 0.5f;
		float halfLength = Mathf.Abs(localToWorld.m20) * halfSize.x
			+ Mathf.Abs(localToWorld.m21) * halfSize.y
			+ Mathf.Abs(localToWorld.m22) * halfSize.z;
		float centerZ = localToWorld.MultiplyVector(hitbox.center).z;
		minZOffset = centerZ - halfLength;
		maxZOffset = centerZ + halfLength;
	}

	internal bool HasSpawnGap(float spawnPositionZ)
	{
		// Машины на одной полосе имеют одинаковую модель и поворот.
		return spawnPositionZ + minZOffset >= body.position.z + maxZOffset + FollowingGap;
	}

	internal void Follow(TrafficCar carAhead)
	{
		leader = carAhead;
	}

	private void FixedUpdate()
	{
		if (isCrashed)
			return;

		Vector3 position = body.position;
		float nextZ = position.z - speed * Time.fixedDeltaTime;
		if (leader != null)
		{
			// Берём текущую заднюю границу: лидер за этот шаг может уйти дальше по -Z.
			float followingZ = leader.body.position.z + leader.maxZOffset - minZOffset + FollowingGap;
			nextZ = Mathf.Max(nextZ, Mathf.Min(followingZ, position.z));
		}
		position.z = nextZ;
		body.MovePosition(position);
	}

	internal void StartCrashEffect()
	{
		if (isCrashed)
			return;

		isCrashed = true;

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
