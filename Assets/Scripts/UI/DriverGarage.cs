using System;
using UnityEngine;

public sealed class DriverGarage
{
	private const string Prefix = "CarDrive.Garage.";
	private readonly GarageCatalog catalog;
	public int Balance { get; private set; }
	public GarageCar Selected { get; private set; }
	public event Action Changed;

	public DriverGarage(GarageCatalog catalog)
	{
		this.catalog = catalog;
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

	private bool Contains(GarageCar car) => car != null && Array.IndexOf(catalog.Cars, car) >= 0;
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
}
