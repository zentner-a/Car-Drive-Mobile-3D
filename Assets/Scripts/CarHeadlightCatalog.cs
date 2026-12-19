using UnityEngine;

public enum HeadlightType
{
	None = 0,
	HalogenReflector = 1,
	LedProjector = 2
}

public enum BrakeProfile
{
	[InspectorName("Обычные")] Standard = 0,
	[InspectorName("Спортивные")] Sport = 1,
	[InspectorName("Керамические (тюнинг)")] Ceramic = 2
}

[System.Serializable]
public sealed class CarHeadlightCatalogEntry
{
	public GameObject model;
	public HeadlightType headlightType;
	[Min(0f), InspectorName("Максимальная скорость (км/ч)")]
	public float maxSpeedKmh;
	[Min(0f), InspectorName("Разгон 0–100 км/ч (с)")]
	public float zeroToHundredSeconds;
	[InspectorName("Профиль тормозов")]
	public BrakeProfile brakeProfile;
}

public sealed class CarHeadlightCatalog : ScriptableObject
{
	[SerializeField] private CarHeadlightCatalogEntry[] entries = System.Array.Empty<CarHeadlightCatalogEntry>();

	public HeadlightType GetHeadlightType(GameObject model) =>
		GetEntry(model)?.headlightType ?? HeadlightType.None;

	internal CarHeadlightCatalogEntry GetEntry(GameObject model)
	{
		if (model == null || entries == null)
			return null;

		foreach (CarHeadlightCatalogEntry entry in entries)
		{
			if (entry != null && entry.model == model)
				return entry;
		}

		return null;
	}
}
