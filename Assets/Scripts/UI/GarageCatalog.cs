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
}
