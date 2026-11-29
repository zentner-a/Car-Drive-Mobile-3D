using System.Collections;
using UnityEngine;

public class CameraShake : MonoBehaviour
{
	public static CameraShake Instance { get; private set; }

	[Header("Настройки тряски")]
	[SerializeField] private float defaultDuration = 0.4f;
	[SerializeField] private float defaultMagnitude = 0.3f;
	[SerializeField] private float defaultFrequency = 25f;

	private Vector3 currentOffset;
	private Coroutine shakeRoutine;

	public Vector3 CurrentOffset => transform.parent != null
		? transform.parent.TransformVector(currentOffset)
		: currentOffset;

	private void Awake()
	{
		if (Instance != null && Instance != this)
		{
			Destroy(gameObject);
			return;
		}
		Instance = this;
	}

	public void Shake(float duration = -1f, float magnitude = -1f, float frequency = -1f)
	{
		if (shakeRoutine != null)
			StopCoroutine(shakeRoutine);

		shakeRoutine = StartCoroutine(ShakeRoutine(
			duration > 0 ? duration : defaultDuration,
			magnitude > 0 ? magnitude : defaultMagnitude,
			frequency > 0 ? frequency : defaultFrequency
		));
	}

	private IEnumerator ShakeRoutine(float duration, float magnitude, float frequency)
	{
		float elapsed = 0f;

		while (elapsed < duration)
		{
			float t = elapsed / duration;
			// Затухание амплитуды к концу
			float damper = 1f - t;

			float x = Mathf.PerlinNoise(Time.unscaledTime * frequency, 0f) * 2f - 1f;
			float y = Mathf.PerlinNoise(0f, Time.unscaledTime * frequency) * 2f - 1f;
			float z = Mathf.PerlinNoise(Time.unscaledTime * frequency, Time.unscaledTime * frequency) * 2f - 1f;

			currentOffset = new Vector3(x, y, z) * magnitude * damper;

			elapsed += Time.unscaledDeltaTime;
			yield return null;
		}

		currentOffset = Vector3.zero;
		shakeRoutine = null;
	}

	public void StopShake()
	{
		if (shakeRoutine != null)
		{
			StopCoroutine(shakeRoutine);
			shakeRoutine = null;
		}
		currentOffset = Vector3.zero;
	}
}
