using System.Collections;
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

	public void Initialize(DriverGarage garage, GarageCatalog catalog, CarHeadlightCatalog profiles)
	{
		foreach (var button in GetComponentsInChildren<Button>(true))
			button.onClick.AddListener(menu.settings.Tick);
		menu.Initialize(garage, catalog, profiles);
	}

	public void ShowDriving()
	{
		showroom.SetActive(false);
		menu.preview.Clear();
		menu.gameObject.SetActive(false);
		paused.SetActive(false);
		shade.SetActive(false);
		hud.SetActive(true);
		instruments.SetActive(true);
	}

	public void SetReadings(int kmh, int metres, int score)
	{
		if (kmh != lastSpeed) speed.SetText("{0}", kmh);
		if (metres != lastDistance) distance.SetText("{0}", metres);
		if (score != lastPoints) points.SetText("{0}", score);
		lastSpeed = kmh;
		lastDistance = metres;
		lastPoints = score;
		if (metres >= 100 && hints.activeSelf) hints.SetActive(false);
	}

	public void ShowPause()
	{
		hud.SetActive(false);
		instruments.SetActive(false);
		shade.SetActive(true);
		paused.SetActive(true);
	}

	public void ShowResults(bool crashed, int metres, int score, int reward, int newBalance, float duration)
	{
		hud.SetActive(false);
		instruments.SetActive(false);
		paused.SetActive(false);
		shade.SetActive(true);
		heading.text = Text(crashed ? "crash" : "finished");
		totalDistance.text = Format("metres", metres);
		totalPoints.text = score.ToString();
		earned.text = $"+{reward}";
		wallet.text = Format("cash", newBalance);
		results.gameObject.SetActive(true);
		if (duration > 0) StartCoroutine(Reveal(duration));
	}

	private IEnumerator Reveal(float duration)
	{
		results.interactable = false;
		float elapsed = 0;
		while (elapsed < duration)
		{
			results.alpha = elapsed / duration;
			if (results.alpha >= 0.5f) results.interactable = true;
			elapsed += Time.unscaledDeltaTime;
			yield return null;
		}
		results.alpha = 1f;
		results.interactable = true;
	}
}
