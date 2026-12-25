using System.Globalization;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;

internal static class DriveText
{
	private static StringTable Table => LocalizationSettings.StringDatabase.GetTable("Drive");
	private static CultureInfo Culture => LocalizationSettings.SelectedLocale.Identifier.CultureInfo ?? CultureInfo.InvariantCulture;

	public static string Text(string key) => Table.GetEntry(key)?.Value ?? key;

	public static string Format(string key, object value) => string.Format(Culture, Text(key), value);

	public static string Seconds(float value) => Format("seconds", value.ToString("0.#", Culture));

	public static string Name(GarageCar car) => Table.GetEntry("car." + car.Id)?.Value ?? car.Name;

	public static string Description(GarageCar car, CarHeadlightCatalogEntry stats) =>
		Table.GetEntry("desc." + car.Id)?.Value ?? (string.IsNullOrWhiteSpace(car.Description)
			? Format("car.default", Seconds(stats.zeroToHundredSeconds)) : car.Description);
}
