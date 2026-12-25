using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class DriverGarage
{
	private const string Prefix = "CarDrive.Garage.";
	private readonly GarageCatalog catalog;
	private readonly CarHeadlightCatalog profiles;
	private readonly HashSet<GarageCar> available;
	public int Balance { get; private set; }
	public GarageCar Selected { get; private set; }
	public event Action Changed;

	public DriverGarage(GarageCatalog catalog, CarHeadlightCatalog profiles)
	{
		this.catalog = catalog;
		this.profiles = profiles;
		available = new HashSet<GarageCar>(catalog.Cars);
		// Previous versions gave the Priora away. Keep it for existing drivers.
		if (!PlayerPrefs.HasKey(Prefix + "StarterMigrated"))
		{
			if (PlayerPrefs.HasKey(Prefix + "Selected") || PlayerPrefs.HasKey(Prefix + "Balance")
				|| PlayerPrefs.HasKey(PlayerCarLoader.SelectedCarPrefsKey))
				PlayerPrefs.SetInt(Prefix + "Owned.priora", 1);
			PlayerPrefs.SetInt(Prefix + "StarterMigrated", 1);
			PlayerPrefs.Save();
		}
		Balance = Mathf.Max(0, PlayerPrefs.GetInt(Prefix + "Balance", 0));
		string selectedId = PlayerPrefs.GetString(Prefix + "Selected", "");
		foreach (GarageCar car in catalog.Cars)
		{
			if (car != null && Owns(car) && (Selected == null || car.Id == selectedId))
				Selected = car;
			if (Selected != null && Selected.Id == selectedId)
				break;
		}
	}

	private bool Contains(GarageCar car) => car != null && available.Contains(car);
	public bool Owns(GarageCar car) => Contains(car) && (car.Price == 0 || PlayerPrefs.GetInt(Prefix + "Owned." + car.Id, 0) == 1);

	public bool TrySelect(GarageCar car)
	{
		if (!Owns(car)) return false;
		Selected = car;
		PlayerPrefs.SetString(Prefix + "Selected", car.Id);
		PlayerPrefs.Save();
		Changed?.Invoke();
		return true;
	}

	public bool TryBuy(GarageCar car)
	{
		if (!Contains(car) || Owns(car) || car.Price < 0 || Balance < car.Price) return false;
		Balance -= car.Price;
		PlayerPrefs.SetInt(Prefix + "Balance", Balance);
		PlayerPrefs.SetInt(Prefix + "Owned." + car.Id, 1);
		Selected = car;
		PlayerPrefs.SetString(Prefix + "Selected", car.Id);
		PlayerPrefs.Save();
		Changed?.Invoke();
		return true;
	}

	public void Credit(int amount)
	{
		if (amount <= 0) return;
		Balance = (int)Math.Min((long)Balance + amount, int.MaxValue);
		PlayerPrefs.SetInt(Prefix + "Balance", Balance);
		PlayerPrefs.Save();
		Changed?.Invoke();
	}

	private static string ChoiceKey(GarageCar car, Upgrade kind) => Prefix + "Setup." + car.Id + "." + kind;
	private static string OwnedKey(GarageCar car, Upgrade kind, int option) => ChoiceKey(car, kind) + ".Owned." + option;

	public CarSetup Setup(GarageCar car)
	{
		CarHeadlightCatalogEntry profile = profiles != null && car != null ? profiles.GetEntry(car.Model) : null;
		HeadlightType lights = profile?.headlightType ?? HeadlightType.None;
		BrakeProfile brakes = profile?.brakeProfile ?? BrakeProfile.Standard;
		if (!Contains(car)) return new CarSetup(0, lights, brakes);
		int paint = PlayerPrefs.GetInt(ChoiceKey(car, Upgrade.Paint), 0);
		int savedLights = PlayerPrefs.GetInt(ChoiceKey(car, Upgrade.Lights), (int)lights);
		int savedBrakes = PlayerPrefs.GetInt(ChoiceKey(car, Upgrade.Brakes), (int)brakes);
		if (paint < 0 || paint > catalog.Paints.Length || (paint != 0 && PlayerPrefs.GetInt(OwnedKey(car, Upgrade.Paint, paint), 0) != 1))
			paint = 0;
		if (savedLights >= (int)lights && savedLights <= (int)HeadlightType.LedProjector &&
			(savedLights == (int)lights || PlayerPrefs.GetInt(OwnedKey(car, Upgrade.Lights, savedLights), 0) == 1))
			lights = (HeadlightType)savedLights;
		if (savedBrakes >= (int)brakes && savedBrakes <= (int)BrakeProfile.Ceramic &&
			(savedBrakes == (int)brakes || PlayerPrefs.GetInt(OwnedKey(car, Upgrade.Brakes, savedBrakes), 0) == 1))
			brakes = (BrakeProfile)savedBrakes;
		int tint = PlayerPrefs.GetInt(ChoiceKey(car, Upgrade.Tint), 0);
		if (tint < 0 || tint > (int)BeamTint.Ice || PlayerPrefs.GetInt(OwnedKey(car, Upgrade.Tint, tint), 0) != 1)
			tint = 0;
		return new CarSetup(paint, lights, brakes, (BeamTint)tint);
	}

	public int Cost(GarageCar car, Upgrade kind, int option)
	{
		if (!Owns(car)) return -1;
		CarHeadlightCatalogEntry profile = profiles != null ? profiles.GetEntry(car.Model) : null;
		int price;
		switch (kind)
		{
			case Upgrade.Paint:
				if (option < 0 || option > catalog.Paints.Length) return -1;
				if (option == 0) return 0;
				price = catalog.PaintPrice;
				break;
			case Upgrade.Lights:
				if (profile == null || profile.headlightType == HeadlightType.None ||
					option < (int)profile.headlightType || option > (int)HeadlightType.LedProjector)
					return -1;
				if (option == (int)profile.headlightType) return 0;
				price = catalog.LedPrice;
				break;
			case Upgrade.Tint:
				if (profile == null || profile.headlightType == HeadlightType.None ||
					option < 0 || option > (int)BeamTint.Ice) return -1;
				if (option == 0) return 0;
				price = catalog.TintPrice;
				break;
			case Upgrade.Brakes:
				if (profile == null || option < (int)profile.brakeProfile || option > (int)BrakeProfile.Ceramic)
					return -1;
				if (option == (int)profile.brakeProfile) return 0;
				price = option == (int)BrakeProfile.Sport ? catalog.SportBrakesPrice : catalog.CeramicBrakesPrice;
				break;
			default:
				return -1;
		}
		if (price < 0) return -1;
		return PlayerPrefs.GetInt(OwnedKey(car, kind, option), 0) == 1 ? 0 : price;
	}

	public bool TryFit(GarageCar car, Upgrade kind, int option)
	{
		int price = Cost(car, kind, option);
		if (price < 0 || Balance < price) return false;
		Balance -= price;
		PlayerPrefs.SetInt(Prefix + "Balance", Balance);
		PlayerPrefs.SetInt(OwnedKey(car, kind, option), 1);
		PlayerPrefs.SetInt(ChoiceKey(car, kind), option);
		PlayerPrefs.Save();
		Changed?.Invoke();
		return true;
	}
}
