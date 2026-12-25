using System;
using UnityEngine;
using UnityEngine.InputSystem;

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

	private enum ScreenState { Garage, Driving, Paused, Crash, Results, Loading }
	private static bool startAfterReload;
	private ScreenState state;
	private DriverGarage garage;
	private DriveView view;
	private GarageCar loaded;
	private int index;
	private bool confirming;
	private int metres;
	private int Score => metres / 10;
	private int Reward => metres / 100 * 5;
	private GarageCar Current => garageCatalog.Cars[index];

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
	private static void ResetLaunch() => startAfterReload = false;

	private void Awake()
	{
		garage = new DriverGarage(garageCatalog);
		loaded = garage.Selected;
		index = Array.IndexOf(garageCatalog.Cars, loaded);
		PlayerPrefs.SetInt(PlayerCarLoader.SelectedCarPrefsKey, loader.IndexOf(loaded.Model));

		view = Instantiate(viewPrefab);
		input.PauseButton = (RectTransform)view.pause.transform;
		view.previous.onClick.AddListener(() => Browse(-1));
		view.next.onClick.AddListener(() => Browse(1));
		view.Browsed += Browse;
		view.mainAction.onClick.AddListener(Choose);
		view.cancel.onClick.AddListener(Cancel);
		view.pause.onClick.AddListener(Pause);
		view.resume.onClick.AddListener(Drive);
		view.finish.onClick.AddListener(Finish);
		view.retry.onClick.AddListener(() => Reload(true));
		view.toGarage.onClick.AddListener(() => Reload(false));
		garage.Changed += RefreshGarage;
		gameOver.Crashed += Crash;
		gameOver.ResultsReady += Results;

		if (startAfterReload)
		{
			startAfterReload = false;
			Drive();
		}
		else
		{
			Time.timeScale = 0f;
			input.enabled = false;
			RefreshGarage();
		}
	}

	private void OnDestroy()
	{
		garage.Changed -= RefreshGarage;
		gameOver.Crashed -= Crash;
		gameOver.ResultsReady -= Results;
	}

	private void RefreshGarage()
	{
		if (state == ScreenState.Garage)
			view.ShowGarage(garage, Current, profiles.GetEntry(Current.Model), index, garageCatalog.Cars.Length, confirming);
	}

	private void Browse(int step)
	{
		if (state != ScreenState.Garage) return;
		confirming = false;
		int count = garageCatalog.Cars.Length;
		index = (index + step + count) % count;
		RefreshGarage();
	}

	private void Cancel()
	{
		if (!confirming) index = Array.IndexOf(garageCatalog.Cars, garage.Selected);
		confirming = false;
		RefreshGarage();
	}

	private void Choose()
	{
		if (state != ScreenState.Garage) return;
		if (garage.Owns(Current))
		{
			if (garage.Selected != Current) garage.TrySelect(Current);
			if (Current == loaded) Drive();
			else Reload(true);
		}
		else if (confirming)
		{
			confirming = false;
			garage.TryBuy(Current);
		}
		else if (garage.Balance >= Current.Price)
		{
			confirming = true;
			RefreshGarage();
		}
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
				case ScreenState.Results: Reload(false); break;
				case ScreenState.Garage: Cancel(); break;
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
		view.pause.gameObject.SetActive(false);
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
		garage.Credit(Reward);
		view.ShowResults(crashed, metres, Score, Reward, garage.Balance, duration);
	}

	private void Reload(bool drive)
	{
		if (state == ScreenState.Loading) return;
		state = ScreenState.Loading;
		startAfterReload = drive;
		gameOver.RestartGame();
	}
}
