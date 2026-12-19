using System.Collections.Generic;
using UnityEngine;

public sealed class TrafficCarCatalog : ScriptableObject
{
	[SerializeField] private GameObject[] models = System.Array.Empty<GameObject>();

	[SerializeField] private GameObject[] trucks = System.Array.Empty<GameObject>();
	[SerializeField] private GameObject[] tractors = System.Array.Empty<GameObject>();
	[SerializeField] private GameObject[] trailers = System.Array.Empty<GameObject>();

	public IReadOnlyList<GameObject> Models => models;
	public IReadOnlyList<GameObject> Trucks => trucks;
	public IReadOnlyList<GameObject> Tractors => tractors;
	public IReadOnlyList<GameObject> Trailers => trailers;
}
