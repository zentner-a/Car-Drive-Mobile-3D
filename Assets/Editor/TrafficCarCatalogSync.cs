using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

public sealed class TrafficCarCatalogSync : AssetPostprocessor, IPreprocessBuildWithReport
{
	private const string CarsFolder = "Assets/Content/Cars";
	private const string TrucksFolder = "Assets/Content/trucks";
	private const string TractorsFolder = "Assets/Content/BigTrucks/tractors";
	private const string TrailersFolder = "Assets/Content/BigTrucks/trailers";
	private const string CatalogPath = CarsFolder + "/TrafficCarCatalog.asset";

	private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom, bool didDomainReload)
	{
		if (didDomainReload || imported.Any(IsModelPath) || deleted.Any(IsModelPath) || moved.Any(IsModelPath) || movedFrom.Any(IsModelPath))
		{
			EditorApplication.delayCall -= RefreshCatalog;
			EditorApplication.delayCall += RefreshCatalog;
		}
	}

	public int callbackOrder => 0;

	public void OnPreprocessBuild(BuildReport report) => RefreshCatalog();

	private static bool IsModelPath(string path) =>
		(path.StartsWith(CarsFolder + "/", StringComparison.Ordinal) || path.StartsWith(TrucksFolder + "/", StringComparison.Ordinal)
			|| path.StartsWith(TractorsFolder + "/", StringComparison.Ordinal) || path.StartsWith(TrailersFolder + "/", StringComparison.Ordinal))
		&& path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase);

	private static void RefreshCatalog()
	{
		var catalog = AssetDatabase.LoadAssetAtPath<TrafficCarCatalog>(CatalogPath);
		if (catalog == null)
			return;

		var models = FindModels(CarsFolder);
		var trucks = FindModels(TrucksFolder);
		var tractors = FindModels(TractorsFolder);
		var trailers = FindModels(TrailersFolder);
		if (catalog.Models.SequenceEqual(models) && catalog.Trucks.SequenceEqual(trucks)
			&& catalog.Tractors.SequenceEqual(tractors) && catalog.Trailers.SequenceEqual(trailers))
			return;

		var serializedCatalog = new SerializedObject(catalog);
		SetModels(serializedCatalog.FindProperty("models"), models);
		SetModels(serializedCatalog.FindProperty("trucks"), trucks);
		SetModels(serializedCatalog.FindProperty("tractors"), tractors);
		SetModels(serializedCatalog.FindProperty("trailers"), trailers);
		serializedCatalog.ApplyModifiedPropertiesWithoutUndo();
		AssetDatabase.SaveAssetIfDirty(catalog);
	}

	private static GameObject[] FindModels(string folder) => !AssetDatabase.IsValidFolder(folder)
		? Array.Empty<GameObject>()
		: AssetDatabase.FindAssets("t:Model", new[] { folder })
			.Select(AssetDatabase.GUIDToAssetPath)
			.Where(IsModelPath)
			.OrderBy(path => path, StringComparer.Ordinal)
			.Select(AssetDatabase.LoadAssetAtPath<GameObject>)
			.Where(model => model != null && model.GetComponentInChildren<MeshRenderer>() != null)
			.ToArray();

	private static void SetModels(SerializedProperty entries, GameObject[] models)
	{
		entries.arraySize = models.Length;
		for (int i = 0; i < models.Length; i++)
			entries.GetArrayElementAtIndex(i).objectReferenceValue = models[i];
	}
}
