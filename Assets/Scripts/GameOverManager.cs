using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

public class GameOverManager : MonoBehaviour
{
	public static GameOverManager Instance { get; private set; }

	[Header("Slow Motion")]
	[SerializeField] [Tooltip("Во сколько раз замедлить игру при аварии (0.2 = в 5 раз медленнее)")] private float slowMotionTimeScale = 0.2f;
	[SerializeField] [Tooltip("Сколько секунд идти в слоу-мо перед полной остановкой")] private float slowMotionDuration = 0.8f;
	[SerializeField] [Tooltip("Длительность плавного затемнения экрана в секундах")] private float fadeDuration = 1f;

	public event System.Action Crashed;
	public event System.Action<float> ResultsReady;
	private bool isGameOver;
	private float normalFixedStep;

	private void Awake()
	{
		if (Instance != null && Instance != this)
		{
			Destroy(gameObject);
			return;
		}
		Instance = this;
		normalFixedStep = Time.fixedDeltaTime;
	}

	public void TriggerGameOver()
	{
		if (isGameOver) return;
		isGameOver = true;
		Crashed?.Invoke();
		Time.timeScale = slowMotionTimeScale;
		Time.fixedDeltaTime = normalFixedStep * Time.timeScale;
		StartCoroutine(GameOverRoutine());
	}

	private IEnumerator GameOverRoutine()
	{
		CameraShake.Instance?.Shake(0.5f, 0.4f, 30f);
		yield return new WaitForSecondsRealtime(slowMotionDuration);

		Time.timeScale = 0f;
		Time.fixedDeltaTime = normalFixedStep;
		ResultsReady?.Invoke(fadeDuration);
	}

	public void RestartGame()
	{
		Time.timeScale = 1f;
		Time.fixedDeltaTime = normalFixedStep;
		Instance = null;
		SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
	}
}
