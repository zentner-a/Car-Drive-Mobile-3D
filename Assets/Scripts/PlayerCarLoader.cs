using UnityEngine;

/// <summary>
/// Подгружает визуальную модель машины игрока. Модель выбирается индексом
/// из списка <see cref="models"/>: по умолчанию из инспектора, а при наличии
/// ключа PlayerPrefs "PlayerCarIndex" — из него (задел под выбор машины в меню).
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

	internal int IndexOf(GameObject model) => System.Array.IndexOf(models, model);

	private void Awake()
	{
		if (models == null || models.Length == 0)
		{
			Debug.LogError("PlayerCarLoader: не задан ни один префаб модели игрока.", this);
			return;
		}

		int index = PlayerPrefs.GetInt(SelectedCarPrefsKey, selectedModelIndex);
		index = Mathf.Clamp(index, 0, models.Length - 1);
		GameObject prefab = models[index];
		if (prefab == null)
		{
			Debug.LogError($"PlayerCarLoader: модель с индексом {index} не назначена.", this);
			return;
		}

		GameObject instance = Instantiate(prefab, transform);
		instance.transform.localPosition = Vector3.zero;
		instance.transform.localRotation = Quaternion.identity;

		if (catalog != null && TryGetComponent(out CarController controller))
			controller.ApplyPerformance(catalog.GetEntry(prefab));

		var headlights = GetComponent<CarHeadlights>();
		if (headlights != null)
			headlights.BindModel(prefab);
	}
}
