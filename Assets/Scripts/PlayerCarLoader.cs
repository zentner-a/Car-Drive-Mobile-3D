using UnityEngine;

/// <summary>
/// В основной сцене загружает модель и комплектацию из гаража.
/// Сцены без меню по-прежнему используют список моделей и PlayerCarIndex.
/// Выполняется раньше CarController и CarHeadlights, чтобы они видели модель.
/// </summary>
[DefaultExecutionOrder(-100)]
public class PlayerCarLoader : MonoBehaviour
{
	public const string SelectedCarPrefsKey = "PlayerCarIndex";

	[Header("Модели машины игрока")]
	[SerializeField] [Tooltip("Доступные модели. Порядок в списке — это индексы для selectedModelIndex и PlayerCarIndex.")]
	private GameObject[] models = System.Array.Empty<GameObject>();
	[SerializeField] [Tooltip("Модель по умолчанию. Игнорируется, если в PlayerPrefs записан PlayerCarIndex.")]
	private int selectedModelIndex = 0;
	[SerializeField] private CarHeadlightCatalog catalog;
	private GarageCar preparedCar;
	private CarSetup preparedSetup;
	private GarageCatalog garage;

	internal void Prepare(GarageCar car, CarSetup setup, GarageCatalog garage)
	{
		preparedCar = car;
		preparedSetup = setup;
		this.garage = garage;
	}

	private void Awake()
	{
		if ((models == null || models.Length == 0) && preparedCar == null)
		{
			Debug.LogError("PlayerCarLoader: не задан ни один префаб модели игрока.", this);
			return;
		}

		int index = 0;
		GameObject prefab;
		if (preparedCar != null)
		{
			prefab = preparedCar.Model;
		}
		else
		{
			index = PlayerPrefs.GetInt(SelectedCarPrefsKey, selectedModelIndex);
			index = Mathf.Clamp(index, 0, models.Length - 1);
			prefab = models[index];
		}
		if (prefab == null)
		{
			Debug.LogError($"PlayerCarLoader: модель с индексом {index} не назначена.", this);
			return;
		}

		GameObject instance = Instantiate(prefab, transform);
		instance.transform.localPosition = Vector3.zero;
		instance.transform.localRotation = Quaternion.identity;

		if (TryGetComponent(out CarController controller))
			VehicleAudio.AttachPlayer(controller, prefab.name);

		if (catalog != null && controller != null)
		{
			CarHeadlightCatalogEntry entry = catalog.GetEntry(prefab);
			if (entry != null && preparedCar != null)
			{
				entry = new CarHeadlightCatalogEntry
				{
					model = entry.model,
					headlightType = preparedSetup.Lights,
					maxSpeedKmh = entry.maxSpeedKmh,
					zeroToHundredSeconds = entry.zeroToHundredSeconds,
					brakeProfile = preparedSetup.Brakes
				};
			}
			controller.ApplyPerformance(entry);
		}

		if (preparedCar != null && garage != null && preparedSetup.Paint > 0 &&
			preparedSetup.Paint <= garage.Paints.Length)
			ApplyPaint(instance, garage.Paints[preparedSetup.Paint - 1]);

		var headlights = GetComponent<CarHeadlights>();
		if (headlights != null)
			headlights.BindModel(prefab, preparedCar != null ? preparedSetup : (CarSetup?)null);
	}

	private static void ApplyPaint(GameObject instance, Color color)
	{
		int baseColor = Shader.PropertyToID("_BaseColor");
		var block = new MaterialPropertyBlock();
		foreach (var renderer in instance.GetComponentsInChildren<MeshRenderer>(true))
		{
			Material[] materials = renderer.sharedMaterials;
			for (int i = 0; i < materials.Length; i++)
			{
				Material material = materials[i];
				if (material == null || material.name != "BodyPaint" || !material.HasProperty(baseColor))
					continue;
				renderer.GetPropertyBlock(block, i);
				block.SetColor(baseColor, color);
				renderer.SetPropertyBlock(block, i);
			}
		}
	}
}
