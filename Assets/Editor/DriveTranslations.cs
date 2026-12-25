using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Tables;

public static class DriveTranslations
{
	private const string Root = "Assets/Localization";

	[MenuItem("Tools/Import Drive Translations")]
	public static void Import()
	{
		var files = Directory.GetFiles(Root + "/Source", "*.json").OrderBy(path => path);
		var data = files.ToDictionary(Path.GetFileNameWithoutExtension,
			path => JsonConvert.DeserializeObject<Dictionary<string, string>>(File.ReadAllText(path)));
		foreach (var language in data)
		{
			var missing = data["en"].Keys.Where(key =>
				!language.Value.TryGetValue(key, out var value) || string.IsNullOrWhiteSpace(value)
				|| data["en"][key].Contains("{0}") != value.Contains("{0}")).ToArray();
			if (missing.Length > 0)
				throw new InvalidDataException(language.Key + " — " + string.Join(", ", missing));
		}

		foreach (string code in data.Keys)
		{
			if (LocalizationEditorSettings.GetLocale(code) != null) continue;
			var locale = Locale.CreateLocale(code);
			AssetDatabase.CreateAsset(locale, $"{Root}/{code}.asset");
			LocalizationEditorSettings.AddLocale(locale);
		}

		var collection = LocalizationEditorSettings.GetStringTableCollection("Drive")
			?? LocalizationEditorSettings.CreateStringTableCollection("Drive", Root);
		foreach (var language in data)
		{
			var table = (StringTable)(collection.GetTable(language.Key) ?? collection.AddNewTable(language.Key));
			foreach (var pair in language.Value)
			{
				var entry = table.GetEntry(pair.Key) ?? table.AddEntry(pair.Key, pair.Value);
				entry.Value = pair.Value;
			}
			LocalizationEditorSettings.SetPreloadTableFlag(table, true);
			EditorUtility.SetDirty(table);
		}
		EditorUtility.SetDirty(collection.SharedData);
		EditorUtility.SetDirty(collection);
		LocalizationEditorSettings.EditorEvents.RaiseCollectionModified(null, collection);
		AssetDatabase.SaveAssets();
	}
}
