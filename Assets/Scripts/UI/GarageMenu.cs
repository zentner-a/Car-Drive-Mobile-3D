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
	public TMP_Text rank, selected, record;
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
	private bool selling, confirming;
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
		showList.onClick.AddListener(() => Open(Page.List));
		garageList.onClick.AddListener(() => Open(Page.List));
		choose.onClick.AddListener(Choose);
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

	private void UpdateBalance() => balance.text = driver.Balance.ToString();

	private void LanguageChanged(UnityEngine.Localization.Locale locale)
	{
		if (gameObject.activeInHierarchy) Open(page);
	}

	public void Home() => Open(Page.Home);
	public void OpenGarage() => OpenCollection(false);

	public void Back()
	{
		if (confirming)
		{
			confirming = false;
			Details();
			return;
		}
		switch (page)
		{
			case Page.Tuning:
				if (!workshop.Cancel()) Open(beforeTuning);
				break;
			case Page.Shop: Open(Page.List); break;
			case Page.List when !selling: Open(Page.Garage); break;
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

	private void Open(Page destination)
	{
		page = destination;
		confirming = false;
		bool main = page == Page.Home;
		bool detailed = page == Page.Shop || page == Page.Garage;
		bool display = main || detailed || page == Page.Tuning;
		brand.SetActive(main);
		header.SetActive(!main);
		stage.SetActive(display);
		backdrop.SetActive(!display);
		home.SetActive(main);
		collection.SetActive(detailed);
		workshop.gameObject.SetActive(page == Page.Tuning);
		settings.gameObject.SetActive(page == Page.Settings);
		list.SetActive(page == Page.List);

		switch (page)
		{
			case Page.Home:
				int best = PlayerPrefs.GetInt("CarDrive.BestMetres");
				rank.text = Text("rank." + RankAt(best));
				record.text = Format("metres", best);
				selected.text = Name(driver.Selected);
				Show(driver.Selected);
				break;
			case Page.Shop:
			case Page.Garage:
				title.text = Text(selling ? "shop" : "garage");
				Details();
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
	}

	private static int RankAt(int metres) => metres switch
	{
		>= 20000 => 6, >= 10000 => 5, >= 5000 => 4, >= 2500 => 3,
		>= 1000 => 2, >= 300 => 1, _ => 0
	};

	private void Show(GarageCar car)
	{
		var parts = driver.Setup(car);
		preview.Show(car, parts.Paint == 0 ? (Color?)null : catalog.Paints[parts.Paint - 1], parts.Lights, parts.Tint);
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
				int slot = i;
				item.button.onClick.AddListener(settings.Tick);
				item.button.onClick.AddListener(() =>
				{
					index = firstRow + slot;
					Open(selling ? Page.Shop : Page.Garage);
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

	private void Details()
	{
		var car = Current;
		var stats = profiles.GetEntry(car.Model);
		var parts = driver.Setup(car);
		Show(car);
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
		previous.gameObject.SetActive(cars.Count > 1 && !confirming);
		next.gameObject.SetActive(cars.Count > 1 && !confirming);
		cancel.gameObject.SetActive(confirming);
		showList.gameObject.SetActive(selling && !confirming);
		tuneCar.gameObject.SetActive(!selling);
		garageList.gameObject.SetActive(!selling && cars.Count > 1);
		choose.interactable = !missing;
		choose.targetGraphic.color = missing ? locked : normal;
		action.color = missing ? lockedText : normalText;
		action.text = selling ? (confirming ? Text("confirm") : Format(missing ? "cost" : "buy", car.Price))
			: Text(active ? "goHome" : "select");
	}

	private void Choose()
	{
		if (!selling)
		{
			if (driver.Selected != Current) driver.TrySelect(Current);
			Home();
		}
		else if (!confirming)
		{
			confirming = true;
			Details();
		}
		else if (driver.TryBuy(Current))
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
		index = (index + delta + cars.Count) % cars.Count;
		Details();
	}

	public void OnDrag(PointerEventData data) { }

	public void OnEndDrag(PointerEventData data)
	{
		Vector2 delta = data.position - data.pressPosition;
		if (Mathf.Abs(delta.x) > Mathf.Max(Screen.width * .08f, Mathf.Abs(delta.y)))
			Browse(delta.x < 0 ? 1 : -1);
	}
}
