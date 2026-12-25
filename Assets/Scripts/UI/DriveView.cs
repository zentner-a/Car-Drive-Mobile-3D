using System;
using System.Collections;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public sealed class DriveView : MonoBehaviour, IEndDragHandler, IDragHandler
{
	[Header("Гараж")]
	public GameObject garage, showroom;
	public RawImage car;
	public AspectRatioFitter carFit;
	public TMP_Text balance, position, model, description, topSpeed, acceleration, lights;
	public Button previous, next, mainAction, cancel;
	public TMP_Text actionText, cancelText;
	public GameObject startIcon;
	[SerializeField] private Color lockedButton = new Color32(51, 66, 86, 255);
	[SerializeField] private Color lockedText = new Color32(218, 227, 238, 255);
	public event Action<int> Browsed;

	[Header("Заезд")]
	public GameObject hud, instruments, hints;
	public TMP_Text speed, distance, points;
	public Button pause;

	[Header("Пауза и итог")]
	public GameObject shade, paused;
	public Button resume, finish, retry, toGarage;
	public CanvasGroup results;
	public TMP_Text heading, totalDistance, totalPoints, earned, wallet;

	private static readonly CultureInfo Russian = CultureInfo.GetCultureInfo("ru-RU");
	private int lastSpeed = -1, lastDistance = -1, lastPoints = -1;
	private Color normalButton, normalText;

	private void Awake()
	{
		normalButton = mainAction.targetGraphic.color;
		normalText = actionText.color;
	}

	public void ShowGarage(DriverGarage driver, GarageCar item, CarHeadlightCatalogEntry stats,
		int index, int count, bool confirming)
	{
		bool owned = driver.Owns(item);
		int missing = item.Price - driver.Balance;
		balance.text = driver.Balance.ToString();
		car.texture = item.Preview;
		carFit.aspectRatio = (float)item.Preview.width / item.Preview.height;
		string status = owned ? (driver.Selected == item ? "ВЫБРАНА" : "В ГАРАЖЕ")
			: missing > 0 ? $"НЕ ХВАТАЕТ {missing}" : confirming ? $"ЦЕНА {item.Price} МОНЕТ" : "В ПРОДАЖЕ";
		position.text = $"{index + 1:00} / {count:00}    ·    {status}";
		model.text = item.Name;
		description.text = item.Description;
		topSpeed.text = $"{stats.maxSpeedKmh:0} км/ч";
		acceleration.text = stats.zeroToHundredSeconds.ToString("0.#", Russian) + " с";
		lights.text = stats.headlightType == HeadlightType.LedProjector ? "LED-линзы" : "Галоген";

		cancel.gameObject.SetActive(!owned);
		cancelText.text = confirming ? "Отмена" : "К своей";
		((RectTransform)mainAction.transform).offsetMin = new Vector2(owned ? 0 : 104, 0);
		mainAction.interactable = owned || missing <= 0;
		mainAction.targetGraphic.color = mainAction.interactable ? normalButton : lockedButton;
		actionText.color = mainAction.interactable ? normalText : lockedText;
		startIcon.SetActive(owned);
		actionText.text = owned ? "В ЗАЕЗД" : missing > 0 ? $"ЦЕНА · {item.Price}"
			: confirming ? "ПОДТВЕРДИТЬ" : $"КУПИТЬ ЗА {item.Price}";
	}

	// Касание по машине и фону витрины. Кнопки работают и без жеста.
	public void OnDrag(PointerEventData data) { }

	public void OnEndDrag(PointerEventData data)
	{
		if (!showroom.activeSelf) return;
		Vector2 delta = data.position - data.pressPosition;
		if (Mathf.Abs(delta.x) > Mathf.Max(Screen.width * 0.08f, Mathf.Abs(delta.y)))
			Browsed?.Invoke(delta.x < 0 ? 1 : -1);
	}

	public void ShowDriving()
	{
		showroom.SetActive(false);
		garage.SetActive(false);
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
		heading.text = crashed ? "ДТП" : "Финиш";
		totalDistance.text = $"{metres} м";
		totalPoints.text = score.ToString();
		earned.text = $"+{reward}";
		wallet.text = $"Баланс   {newBalance}";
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
