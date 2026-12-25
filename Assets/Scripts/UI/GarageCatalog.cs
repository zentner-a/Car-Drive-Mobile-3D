using System;
using UnityEngine;

[Serializable]
public sealed class GarageCar
{
	public string Id;
	public string Name;
	public string Description;
	public GameObject Model;
	public Texture2D Preview;
	public int Price;
}

[CreateAssetMenu(menuName = "Car Drive/Garage Catalog")]
public sealed class GarageCatalog : ScriptableObject
{
	public GarageCar[] Cars = Array.Empty<GarageCar>();
	public Color[] Paints = Array.Empty<Color>();
	[Min(0)] public int PaintPrice = 30;
	[Min(0)] public int LedPrice = 120;
	[Min(0)] public int TintPrice = 20;
	[Min(0)] public int SportBrakesPrice = 160;
	[Min(0)] public int CeramicBrakesPrice = 300;
}
