using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Выбор модели должен попасть в PlayerCarLoader до его Awake (-100).
[DefaultExecutionOrder(-200)]
public sealed class RaceFlow : MonoBehaviour
{
	[SerializeField] private DriveView viewPrefab;
	[SerializeField] private GarageCatalog garageCatalog;
	[SerializeField] private CarHeadlightCatalog profiles;
	[SerializeField] private PlayerCarLoader loader;
	[SerializeField] private CarController player;
	[SerializeField] private RoadGenerator road;
	[SerializeField] private SwipeInput input;
	[SerializeField] private GameOverManager gameOver;

	private enum ScreenState { Menu, Driving, Paused, Crash, Results, Loading }
	private enum Launch { Home, Garage, Drive }
	private static Launch? nextLaunch;
	private Image curtain;
	private ScreenState state;
	private DriverGarage garage;
	private DriveView view;
	private GarageCar loaded;
	private CarSetup setup;
	private int metres;
	private int Score => metres / 10;
	private int Reward => metres / 100 * 5;

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
	private static void ResetLaunch() => nextLaunch = null;

	private void Awake()
	{
		garage = new DriverGarage(garageCatalog, profiles);
		loaded = garage.Selected;
		setup = garage.Setup(loaded);
		loader.Prepare(loaded, setup, garageCatalog);

		view = Instantiate(viewPrefab);
		view.Initialize(garage, garageCatalog, profiles);
		input.PauseButton = (RectTransform)view.pause.transform;
		view.menu.start.onClick.AddListener(StartRun);
		view.pause.onClick.AddListener(Pause);
		view.resume.onClick.AddListener(Drive);
		view.finish.onClick.AddListener(Finish);
		view.retry.onClick.AddListener(() => Reload(Launch.Drive));
		view.toGarage.onClick.AddListener(() => Reload(Launch.Garage));
		gameOver.Crashed += Crash;
		gameOver.ResultsReady += Results;

		Launch launch = nextLaunch ?? Launch.Home;
		if (nextLaunch.HasValue) StartCoroutine(FadeScene(false));
		else UIMotion.Panel(view.showroom, true);
		ResetLaunch();
		if (launch == Launch.Drive)
			Drive();
		else
		{
			Time.timeScale = 0f;
			input.enabled = false;
			if (launch == Launch.Garage) view.menu.OpenGarage();
			else view.menu.Home();
		}
	}

	private void OnDestroy()
	{
		gameOver.Crashed -= Crash;
		gameOver.ResultsReady -= Results;
	}

	private void StartRun()
	{
		if (state != ScreenState.Menu) return;
		if (garage.Selected == loaded && setup.Equals(garage.Setup(loaded)))
			Drive();
		else
			Reload(Launch.Drive);
	}

	private void Drive()
	{
		state = ScreenState.Driving;
		view.ShowDriving();
		Time.timeScale = 1f;
		input.enabled = true;
		UpdateHud();
	}

	private void Update()
	{
		if (Keyboard.current?.escapeKey.wasPressedThisFrame == true)
		{
			switch (state)
			{
				case ScreenState.Driving: Pause(); break;
				case ScreenState.Paused: Drive(); break;
				case ScreenState.Results: Reload(Launch.Home); break;
				case ScreenState.Menu: view.menu.Back(); break;
			}
		}
		if (state == ScreenState.Driving) UpdateHud();
	}

	private void UpdateHud()
	{
		metres = (int)road.PlayerDistance;
		view.SetReadings(Mathf.RoundToInt(player.ForwardSpeed * 3.6f), metres, Score);
	}

	private void OnApplicationPause(bool paused)
	{
		if (paused) Pause();
	}

	private void OnApplicationFocus(bool focused)
	{
		if (!focused) Pause();
	}

	private void Pause()
	{
		if (state != ScreenState.Driving) return;
		state = ScreenState.Paused;
		input.enabled = false;
		Time.timeScale = 0f;
		view.ShowPause();
	}

	private void Crash()
	{
		if (state != ScreenState.Driving) return;
		state = ScreenState.Crash;
		input.enabled = false;
		UpdateHud();
		UIMotion.Panel(view.pause.gameObject, false);
	}

	private void Finish()
	{
		if (state == ScreenState.Paused) Results(0);
	}

	private void Results(float duration)
	{
		if (state != ScreenState.Crash && state != ScreenState.Paused) return;
		bool crashed = state == ScreenState.Crash;
		state = ScreenState.Results;
		if (metres > PlayerPrefs.GetInt("CarDrive.BestMetres"))
		{
			PlayerPrefs.SetInt("CarDrive.BestMetres", metres);
			PlayerPrefs.Save();
		}
		garage.Credit(Reward);
		view.ShowResults(crashed, metres, Score, Reward, garage.Balance, duration);
	}

	private void Reload(Launch launch)
	{
		if (state == ScreenState.Loading) return;
		state = ScreenState.Loading;
		nextLaunch = launch;
		StartCoroutine(FadeScene(true));
	}

	private IEnumerator FadeScene(bool closing)
	{
		if (curtain == null)
		{
			curtain = new GameObject("Scene fade", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
			var rect = curtain.rectTransform;
			rect.SetParent(view.transform, false);
			rect.anchorMin = Vector2.zero;
			rect.anchorMax = Vector2.one;
			rect.offsetMin = rect.offsetMax = Vector2.zero;
			curtain.color = closing ? Color.clear : Color.black;
		}
		curtain.raycastTarget = closing;
		Color from = curtain.color;
		// Не включаем в проявление время инициализации новой сцены.
		if (!closing) yield return null;
		double start = Time.realtimeSinceStartupAsDouble;
		while (true)
		{
			if (!closing && state == ScreenState.Loading) yield break;
			float t = (float)(Time.realtimeSinceStartupAsDouble - start) / (closing ? .10f : .16f);
			curtain.color = Color.Lerp(from, closing ? Color.black : Color.clear, Mathf.SmoothStep(0, 1, t));
			if (t >= 1) break;
			yield return null;
		}
		if (closing) gameOver.RestartGame();
		else Destroy(curtain.gameObject);
	}
}
