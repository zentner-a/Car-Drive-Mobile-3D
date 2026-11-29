using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

public sealed class TrafficCarCatalogSync : AssetPostprocessor, IPreprocessBuildWithReport
{
	private const string CarsFolder = "Assets/Content/Cars";
	private const string CatalogPath = CarsFolder + "/TrafficCarCatalog.asset";

	private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom, bool didDomainReload)
	{
		if (didDomainReload || imported.Any(IsCarPath) || deleted.Any(IsCarPath) || moved.Any(IsCarPath) || movedFrom.Any(IsCarPath))
		{
			EditorApplication.delayCall -= RefreshCatalog;
			EditorApplication.delayCall += RefreshCatalog;
		}
	}

	public int callbackOrder => 0;

	public void OnPreprocessBuild(BuildReport report) => RefreshCatalog();

	private static bool IsCarPath(string path) => path.StartsWith(CarsFolder + "/", StringComparison.Ordinal)
		&& path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase);

	private static void RefreshCatalog()
	{
		var catalog = AssetDatabase.LoadAssetAtPath<TrafficCarCatalog>(CatalogPath);
		if (catalog == null)
			return;

		var models = AssetDatabase.FindAssets("t:Model", new[] { CarsFolder })
			.Select(AssetDatabase.GUIDToAssetPath)
			.Where(IsCarPath)
			.OrderBy(path => path, StringComparer.Ordinal)
			.Select(AssetDatabase.LoadAssetAtPath<GameObject>)
			.Where(model => model != null && model.GetComponentInChildren<MeshRenderer>() != null)
			.ToArray();
		if (catalog.Models.SequenceEqual(models))
			return;

		var serializedCatalog = new SerializedObject(catalog);
		var entries = serializedCatalog.FindProperty("models");
		entries.arraySize = models.Length;
		for (int i = 0; i < models.Length; i++)
			entries.GetArrayElementAtIndex(i).objectReferenceValue = models[i];
		serializedCatalog.ApplyModifiedPropertiesWithoutUndo();
		AssetDatabase.SaveAssetIfDirty(catalog);
	}
}
