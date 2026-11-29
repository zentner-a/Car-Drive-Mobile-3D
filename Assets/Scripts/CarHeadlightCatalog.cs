using UnityEngine;

public enum HeadlightType
{
	None = 0,
	HalogenReflector = 1,
	LedProjector = 2
}

[System.Serializable]
public sealed class CarHeadlightCatalogEntry
{
	public GameObject model;
	public HeadlightType headlightType;
}

public sealed class CarHeadlightCatalog : ScriptableObject
{
	[SerializeField] private CarHeadlightCatalogEntry[] entries = System.Array.Empty<CarHeadlightCatalogEntry>();

	public HeadlightType GetHeadlightType(GameObject model)
	{
		if (model == null || entries == null)
			return HeadlightType.None;

		foreach (CarHeadlightCatalogEntry entry in entries)
		{
			if (entry != null && entry.model == model)
				return entry.headlightType;
		}

		return HeadlightType.None;
	}
}
