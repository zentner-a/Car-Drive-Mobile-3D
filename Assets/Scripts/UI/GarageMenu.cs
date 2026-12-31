using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;
using static DriveText;

public sealed class GarageMenu : MonoBehaviour, IDragHandler, IEndDragHandler
{
	[Header("Навигация")]
	public GameObject backdrop, brand, header, stage;
	public ShowroomPreview preview;
	public DriveSettings settings;
	public Workshop workshop;
	public Button back, openGarage, openShop, openSettings, tuneSelected;
	public TMP_Text title, balance;
	[Header("Главная")]
	public GameObject home;
	public Button start;
	public TMP_Text selected, record;
	[Header("Коллекция")]
	public GameObject collection;
	public Button previous, next, choose, tuneCar, cancel, showList, garageList;
	public TMP_Text counter, model, description, speed, acceleration, lights, action;
	public Color locked, lockedText;
	[Header("Список")]
	public GameObject list, empty;
	public ScrollRect scroll;
	public CarListRow row;
	public Button listDone;
	public TMP_Text listAction;

	private enum Page { Home, Garage, Shop, List, Tuning, Settings }
	private Page page, beforeTuning;
	private bool selling, confirming, opened;
	private int confirmationFrame;
	private PurchasePress purchase;
	private DriverGarage driver;
	private GarageCatalog catalog;
	private CarHeadlightCatalog profiles;
	private readonly List<GarageCar> cars = new List<GarageCar>();
	private readonly List<CarListRow> rows = new List<CarListRow>();
	private int index, visibleRows, firstRow = -1;
	private float rowHeight;
	private GarageCar Current => cars[index];
	private Color normal, normalText;

	public void Initialize(DriverGarage garage, GarageCatalog config, CarHeadlightCatalog stats)
	{
		driver = garage;
		catalog = config;
		profiles = stats;
		// Префаб открыт на главной; при входе прямо в гараж она не должна мелькать.
		brand.SetActive(false);
		home.SetActive(false);
		rowHeight = ((RectTransform)row.transform).rect.height;
		scroll.onValueChanged.AddListener(_ => UpdateRows());
		normal = choose.targetGraphic.color;
		normalText = action.color;
		settings.Initialize();
		workshop.Initialize(driver, config, preview);
		back.onClick.AddListener(Back);
		listDone.onClick.AddListener(Back);
		settings.done.onClick.AddListener(Back);
		openGarage.onClick.AddListener(() => OpenCollection(false));
		openShop.onClick.AddListener(() => OpenCollection(true));
		openSettings.onClick.AddListener(() => Open(Page.Settings));
		tuneSelected.onClick.AddListener(() => Tune(driver.Selected));
		tuneCar.onClick.AddListener(() => Tune(Current));
		previous.onClick.AddListener(() => Browse(-1));
		next.onClick.AddListener(() => Browse(1));
		showList.onClick.AddListener(() => Open(Page.List, true));
		garageList.onClick.AddListener(() => Open(Page.List));
		choose.onClick.AddListener(Choose);
		purchase = choose.gameObject.AddComponent<PurchasePress>();
		cancel.onClick.AddListener(Back);
		LocalizationSettings.SelectedLocaleChanged += LanguageChanged;
		driver.Changed += UpdateBalance;
		UpdateBalance();
	}

	private void OnDestroy()
	{
		LocalizationSettings.SelectedLocaleChanged -= LanguageChanged;
		if (driver != null) driver.Changed -= UpdateBalance;
	}

	private void UpdateBalance()
	{
		string value = driver.Balance.ToString();
		if (balance.text == value) return;
		balance.text = value;
		if (opened) UIMotion.Content(balance, Vector2.down * 4);
	}

	private void LanguageChanged(UnityEngine.Localization.Locale locale)
	{
		if (opened) Open(page);
	}

	public void Hide(GameObject showroom)
	{
		// Рестарт загружается сразу в гонку, без кадра стартового меню.
		if (!opened)
		{
			showroom.SetActive(false);
			gameObject.SetActive(false);
			return;
		}
		UIMotion.Panel(showroom, false);
		UIMotion.Panel(gameObject, false, Vector2.down * 10, phased: true);
		opened = false;
	}

	private void OnDisable()
	{
		if (!opened && preview != null) preview.Clear();
	}

	public void Home() => Open(Page.Home);
	public void OpenGarage() => OpenCollection(false);

	public void Back()
	{
		if (confirming)
		{
			confirming = false;
			Details(swap: true);
			ConfirmationChanged();
			return;
		}
		switch (page)
		{
			case Page.Tuning:
				if (!workshop.Cancel()) Open(beforeTuning, true);
				break;
			case Page.Shop: Open(Page.List, true); break;
			case Page.List when !selling: Open(Page.Garage, true); break;
			case Page.Settings:
			case Page.Garage:
			case Page.List: Home(); break;
		}
	}

	private void OpenCollection(bool shop)
	{
		selling = shop;
		cars.Clear();
		foreach (var car in catalog.Cars)
			if (driver.Owns(car) != shop && profiles.GetEntry(car.Model) != null)
				cars.Add(car);
		if (shop) cars.Sort((a, b) => a.Price.CompareTo(b.Price));
		index = Mathf.Max(0, cars.IndexOf(driver.Selected));
		scroll.StopMovement();
		scroll.content.anchoredPosition = Vector2.zero;
		Open(shop ? Page.List : Page.Garage);
	}

	private void Open(Page destination, bool returning = false)
	{
		purchase.Cancel();
		if (page == Page.Tuning) workshop.CancelPress();
		bool wasDetailed = page == Page.Shop || page == Page.Garage;
		bool wasDisplayed = page == Page.Home || wasDetailed || page == Page.Tuning;
		bool sharedHeader = opened && page != Page.Home && destination != Page.Home;
		Vector2 shift = !opened ? Vector2.down * 12 :
			returning || destination == Page.Home ? Vector2.left * 16 : Vector2.right * 16;
		page = destination;
		confirming = false;
		bool main = page == Page.Home;
		bool detailed = page == Page.Shop || page == Page.Garage;
		bool display = main || detailed || page == Page.Tuning;
		void PagePanel(GameObject panel, bool show) =>
			UIMotion.Panel(panel, show, show ? shift : -shift, phased: opened);
		PagePanel(brand, main);
		PagePanel(header, !main);
		// Первое появление машины уже анимирует ShowroomPreview.
		if (display != wasDisplayed) UIMotion.Panel(stage, display, Vector2.down * 10);
		UIMotion.Panel(backdrop, !display);
		PagePanel(home, main);
		PagePanel(collection, detailed);
		PagePanel(workshop.gameObject, page == Page.Tuning);
		PagePanel(settings.gameObject, page == Page.Settings);
		// Не смещаем даже родителя viewport во время жеста.
		scroll.enabled = page == Page.List;
		UIMotion.Panel(list, page == Page.List, phased: opened);
		opened = true;
		string oldTitle = title.text;

		switch (page)
		{
			case Page.Home:
				int best = PlayerPrefs.GetInt("CarDrive.BestMetres");
				record.text = Format("metres", best);
				selected.text = Name(driver.Selected);
				Show(driver.Selected);
				break;
			case Page.Shop:
			case Page.Garage:
				title.text = Text(selling ? "shop" : "garage");
				Details();
				if (wasDetailed) UIMotion.Content(collection.transform, shift);
				break;
			case Page.List:
				title.text = Text(selling ? "shop" : "myCars");
				PopulateList();
				break;
			case Page.Tuning:
				title.text = Text("tune");
				break;
			case Page.Settings:
				title.text = Text("settings");
				settings.Refresh();
				break;
		}
		if (sharedHeader && title.text != oldTitle) UIMotion.Content(title, shift * .4f);
	}

	private void Show(GarageCar car, int direction = 0)
	{
		var parts = driver.Setup(car);
		preview.Show(car, parts.Paint == 0 ? (Color?)null : catalog.Paints[parts.Paint - 1], parts.Lights, parts.Tint, direction);
	}

	private void PopulateList()
	{
		empty.SetActive(cars.Count == 0);
		listAction.text = Text(selling ? "goHome" : "inGarage");
		scroll.content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, rowHeight * cars.Count);
		firstRow = -1;
		UpdateRows();
	}

	// Храним только видимые строки и по одной запасной с каждой стороны.
	private void UpdateRows()
	{
		if (page != Page.List || rowHeight <= 0) return;
		int capacity = Mathf.Min(cars.Count, Mathf.CeilToInt(scroll.viewport.rect.height / rowHeight) + 2);
		int first = Mathf.Clamp(Mathf.FloorToInt(scroll.content.anchoredPosition.y / rowHeight) - 1, 0, cars.Count - capacity);
		if (first == firstRow && capacity == visibleRows) return;
		firstRow = first;
		visibleRows = capacity;
		for (int i = 0; i < capacity; i++)
		{
			if (i == rows.Count)
			{
				var item = Instantiate(row, scroll.content);
				ButtonFeedback.Attach(item.button);
				int slot = i;
				item.button.onClick.AddListener(settings.Tick);
				item.button.onClick.AddListener(() =>
				{
					if (page != Page.List || slot >= visibleRows) return;
					index = firstRow + slot;
					Open(selling ? Page.Shop : Page.Garage, !selling);
				});
				rows.Add(item);
			}
			int number = first + i;
			var car = cars[number];
			var stats = profiles.GetEntry(car.Model);
			var line = rows[i];
			((RectTransform)line.transform).anchoredPosition = new Vector2(0, -number * rowHeight);
			line.gameObject.SetActive(true);
			line.number.text = (number + 1).ToString("00");
			line.model.text = Name(car);
			line.stats.text = Format("kmh", stats.maxSpeedKmh) + "    ·    0–100  " + Seconds(stats.zeroToHundredSeconds);
			line.price.text = selling ? car.Price.ToString() : driver.Selected == car ? Text("selected") : "";
			var priceRect = line.price.rectTransform;
			priceRect.anchorMin = new Vector2(1f, 1f);
			priceRect.offsetMin = new Vector2(-102, priceRect.offsetMin.y);
			priceRect.offsetMax = new Vector2(selling ? -44 : -19, priceRect.offsetMax.y);
			line.token.SetActive(selling);
		}
		for (int i = capacity; i < rows.Count; i++) rows[i].gameObject.SetActive(false);
	}

	private void Details(int direction = 0, bool swap = false)
	{
		purchase.Cancel();
		var car = Current;
		var stats = profiles.GetEntry(car.Model);
		var parts = driver.Setup(car);
		Show(car, direction);
		bool missing = selling && driver.Balance < car.Price;
		bool active = car == driver.Selected;
		counter.text = confirming ? Format("priceAsk", car.Price)
			: missing ? Format("short", car.Price - driver.Balance)
			: $"{index + 1:00} / {cars.Count:00}" + (active ? "   ·   " + Text("selected") : "");
		model.text = Name(car);
		description.text = Description(car, stats);
		speed.text = Format("kmh", stats.maxSpeedKmh);
		acceleration.text = Seconds(stats.zeroToHundredSeconds);
		lights.text = Text("lights." + (int)parts.Lights);
		if (direction == 0)
		{
			UIMotion.Slot(previous.gameObject, cars.Count > 1 && !confirming, swap);
			UIMotion.Slot(next.gameObject, cars.Count > 1 && !confirming, swap);
			if (swap)
			{
				UIMotion.Panel(cancel.gameObject, confirming, phased: true);
				UIMotion.Panel(showList.gameObject, selling && !confirming, phased: true);
			}
			else
			{
				UIMotion.Slot(cancel.gameObject, confirming, false);
				UIMotion.Slot(showList.gameObject, selling && !confirming, false);
			}
		}
		tuneCar.gameObject.SetActive(!selling);
		garageList.gameObject.SetActive(!selling && cars.Count > 1);
		choose.interactable = !missing;
		choose.targetGraphic.color = missing ? locked : normal;
		action.color = missing ? lockedText : normalText;
		action.text = selling ? (confirming ? Text("confirm") : Format(missing ? "cost" : "buy", car.Price))
			: Text(active ? "goHome" : "select");
		if (direction == 0) return;
		Vector2 shift = Vector2.right * (direction * 9);
		UIMotion.Content(model, shift);
		UIMotion.Content(description, shift);
		UIMotion.Content(speed, shift);
		UIMotion.Content(acceleration, shift);
		UIMotion.Content(lights, shift);
		UIMotion.Content(counter, shift);
		UIMotion.Content(action);
	}

	private void ConfirmationChanged()
	{
		UIMotion.Content(counter, Vector2.up * (confirming ? -5 : 5));
		UIMotion.Content(action);
	}

	private void Choose()
	{
		if (!opened || !choose.IsInteractable() || (page != Page.Shop && page != Page.Garage)) return;
		if (!selling)
		{
			if (driver.Selected != Current) driver.TrySelect(Current);
			Home();
		}
		else if (!confirming)
		{
			confirming = true;
			confirmationFrame = Time.frameCount;
			Details(swap: true);
			ConfirmationChanged();
		}
		else if (Time.frameCount != confirmationFrame && driver.TryBuy(Current))
			OpenCollection(false);
	}

	private void Tune(GarageCar car)
	{
		beforeTuning = page;
		Open(Page.Tuning);
		workshop.Show(car);
	}

	private void Browse(int delta)
	{
		if (confirming || (page != Page.Shop && page != Page.Garage) || cars.Count <= 1) return;
		if (!collection.GetComponent<CanvasGroup>().interactable) return;
		index = (index + delta + cars.Count) % cars.Count;
		Details(delta);
	}

	public void OnDrag(PointerEventData data) { }

	public void OnEndDrag(PointerEventData data)
	{
		Vector2 delta = data.position - data.pressPosition;
		if (Mathf.Abs(delta.x) > Mathf.Max(Screen.width * .08f, Mathf.Abs(delta.y)))
			Browse(delta.x < 0 ? 1 : -1);
	}
}
