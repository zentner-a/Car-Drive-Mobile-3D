using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static DriveText;

public sealed class DriveView : MonoBehaviour
{
	public GarageMenu menu;
	public GameObject showroom;
	[Header("Заезд")]
	public GameObject hud, instruments, hints;
	public TMP_Text speed, distance, points;
	public Button pause;

	[Header("Пауза и итог")]
	public GameObject shade, paused;
	public Button resume, finish, retry, toGarage;
	public CanvasGroup results;
	public TMP_Text heading, totalDistance, totalPoints, earned, wallet;

	private int lastSpeed = -1, lastDistance = -1, lastPoints = -1;
	private bool hintsDismissed, enteredDriving;

	public void Initialize(DriverGarage garage, GarageCatalog catalog, CarHeadlightCatalog profiles)
	{
		foreach (var button in GetComponentsInChildren<Button>(true))
		{
			ButtonFeedback.Attach(button);
			button.onClick.AddListener(menu.settings.Tick);
		}
		menu.Initialize(garage, catalog, profiles);
	}

	public void ShowDriving()
	{
		if (!enteredDriving)
		{
			enteredDriving = true;
			menu.Hide(showroom);
		}
		UIMotion.Panel(paused, false, Vector2.up * 12, phased: true);
		UIMotion.Panel(shade, false);
		UIMotion.Panel(hud, true, phased: true);
		UIMotion.Panel(instruments, true, Vector2.down * 10, phased: true);
	}

	public void SetReadings(int kmh, int metres, int score)
	{
		if (kmh != lastSpeed) speed.SetText("{0}", kmh);
		if (metres != lastDistance) distance.SetText("{0}", metres);
		if (score != lastPoints) points.SetText("{0}", score);
		lastSpeed = kmh;
		lastDistance = metres;
		lastPoints = score;
		if (metres >= 100 && !hintsDismissed)
		{
			hintsDismissed = true;
			UIMotion.Panel(hints, false, Vector2.down * 8);
		}
	}

	public void ShowPause()
	{
		CoverRoad();
		UIMotion.Panel(paused, true, Vector2.up * 12, phased: true);
	}

	private void CoverRoad()
	{
		UIMotion.Panel(hud, false, phased: true);
		UIMotion.Panel(instruments, false, Vector2.down * 10, phased: true);
		UIMotion.Panel(shade, true);
	}

	public void ShowResults(bool crashed, int metres, int score, int reward, int newBalance, float duration)
	{
		CoverRoad();
		UIMotion.Panel(paused, false, Vector2.up * 12, phased: true);
		heading.text = Text(crashed ? "crash" : "finished");
		totalDistance.text = Format("metres", metres);
		totalPoints.text = score.ToString();
		earned.text = $"+{reward}";
		wallet.text = Format("cash", newBalance);
		UIMotion.Panel(results.gameObject, true, Vector2.down * 14, duration, phased: true);
	}
}
