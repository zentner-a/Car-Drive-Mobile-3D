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
	private const string BodyPaintName = "BodyPaint";
	private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
	private BoxCollider hitbox;
	private Rigidbody body;
	private Material bodyPaint;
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

	internal bool HasSpawnGap(float spawnFrontZ)
	{
		return spawnFrontZ >= body.position.z + maxZOffset + FollowingGap;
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
