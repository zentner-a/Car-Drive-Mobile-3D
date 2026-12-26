using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// Keeps the passenger-car catalogue in step with models and their performance profiles.
/// Existing entries remain editable and are never regenerated.
/// </summary>
public sealed class GarageCatalogSync : AssetPostprocessor, IPreprocessBuildWithReport
{
	private const string CarsFolder = "Assets/Content/Cars";
	private const string CatalogPath = CarsFolder + "/GarageCatalog.asset";
	internal const string ProfilePath = CarsFolder + "/CarHeadlightCatalog.asset";

	private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved,
		string[] movedFrom, bool didDomainReload)
	{
		if (didDomainReload || imported.Any(Relevant) || deleted.Any(Relevant)
			|| moved.Any(Relevant) || movedFrom.Any(Relevant))
			ScheduleRefresh();
	}

	internal static void ScheduleRefresh()
	{
		EditorApplication.delayCall -= RefreshCatalog;
		EditorApplication.delayCall += RefreshCatalog;
	}

	private static bool Relevant(string path) =>
		string.Equals(path, ProfilePath, StringComparison.OrdinalIgnoreCase) || IsModelPath(path);

	// Only FBX files directly inside Cars belong to the passenger-car catalogue.
	private static bool IsModelPath(string path) =>
		path != null
		&& string.Equals(Path.GetDirectoryName(path)?.Replace('\\', '/'), CarsFolder, StringComparison.OrdinalIgnoreCase)
		&& string.Equals(Path.GetExtension(path), ".fbx", StringComparison.OrdinalIgnoreCase);

	public int callbackOrder => 0;
	public void OnPreprocessBuild(BuildReport report) => RefreshCatalog();

	[MenuItem("Tools/Refresh Garage Catalog")]
	public static void RefreshCatalog()
	{
		var catalog = AssetDatabase.LoadAssetAtPath<GarageCatalog>(CatalogPath);
		var profiles = AssetDatabase.LoadAssetAtPath<CarHeadlightCatalog>(ProfilePath);
		if (catalog == null || profiles == null || !AssetDatabase.IsValidFolder(CarsFolder))
			return;

		var current = catalog.Cars ?? Array.Empty<GarageCar>();
		var result = new List<GarageCar>(current.Length);
		var models = new HashSet<GameObject>();
		var ids = new HashSet<string>(StringComparer.Ordinal);

		foreach (var car in current)
		{
			if (car == null || car.Model == null || !IsModelPath(AssetDatabase.GetAssetPath(car.Model))
				|| !models.Add(car.Model))
				continue;
			result.Add(car);
			if (!string.IsNullOrEmpty(car.Id))
				ids.Add(car.Id);
		}

		var candidates = AssetDatabase.FindAssets("t:Model", new[] { CarsFolder })
			.Select(AssetDatabase.GUIDToAssetPath)
			.Where(IsModelPath)
			.OrderBy(path => path, StringComparer.Ordinal);
		foreach (var path in candidates)
		{
			var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
			var profile = profiles.GetEntry(model);
			if (model == null || models.Contains(model) || model.GetComponentInChildren<MeshRenderer>(true) == null
				|| profile == null || profile.maxSpeedKmh <= 0 || profile.zeroToHundredSeconds <= 0)
				continue;

			// Only new entries take their ID from the filename. Renaming a model keeps existing saves linked.
			string id = Path.GetFileNameWithoutExtension(path);
			if (string.IsNullOrWhiteSpace(id) || !ids.Add(id))
			{
				Debug.LogWarning($"Garage catalog skipped {path}. Choose a unique filename for ID '{id}'.");
				continue;
			}

			string name = id.Replace('_', ' ').Replace('-', ' ');
			result.Add(new GarageCar
			{
				Id = id,
				Name = CultureInfo.InvariantCulture.TextInfo.ToTitleCase(name),
				Description = "",
				Model = model,
				// 900 at 150 km/h, plus 10 per km/h, rounded to 100; minimum 100.
				Price = Mathf.Max(100, Mathf.RoundToInt((900f + (profile.maxSpeedKmh - 150f) * 10f) / 100f) * 100)
			});
			models.Add(model);
		}

		if (current.SequenceEqual(result))
			return;

		catalog.Cars = result.ToArray();
		EditorUtility.SetDirty(catalog);
		AssetDatabase.SaveAssetIfDirty(catalog);
	}
}

// Saving a profile through the Inspector need not import an FBX again.
internal sealed class GarageProfileSaveWatcher : AssetModificationProcessor
{
	private static string[] OnWillSaveAssets(string[] paths)
	{
		if (paths.Any(path => string.Equals(path, GarageCatalogSync.ProfilePath, StringComparison.OrdinalIgnoreCase)))
			GarageCatalogSync.ScheduleRefresh();
		return paths;
	}
}
