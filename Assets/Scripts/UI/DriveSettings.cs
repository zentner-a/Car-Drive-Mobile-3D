using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;
using TMPro;
using static DriveText;

public sealed class DriveSettings : MonoBehaviour
{
	public Slider master, clicks;
	public TMP_Text volume, clickVolume, language, muteLabel;
	public Button mute, nextLanguage, previousLanguage, done;
	public AudioSource feedback;

	private const string VolumeKey = "CarDrive.Volume";
	private const string ClickKey = "CarDrive.Click";
	private const string MuteKey = "CarDrive.Muted";
	private bool muted;
	private float nextTick;
	private int languageStep;

	public void Initialize()
	{
		master.SetValueWithoutNotify(PlayerPrefs.GetInt(VolumeKey, 100));
		clicks.SetValueWithoutNotify(PlayerPrefs.GetInt(ClickKey, 65));
		muted = PlayerPrefs.GetInt(MuteKey) == 1;
		UpdateVolume();
		master.onValueChanged.AddListener(ChangeVolume);
		clicks.onValueChanged.AddListener(ChangeVolume);
		mute.onClick.AddListener(() =>
		{
			muted = !muted;
			PlayerPrefs.SetInt(MuteKey, muted ? 1 : 0);
			UpdateVolume();
			UIMotion.Content(muteLabel);
		});
		nextLanguage.onClick.AddListener(() => ChangeLanguage(1));
		previousLanguage.onClick.AddListener(() => ChangeLanguage(-1));
	}

	private void ChangeVolume(float value)
	{
		PlayerPrefs.SetInt(VolumeKey, (int)master.value);
		PlayerPrefs.SetInt(ClickKey, (int)clicks.value);
		UpdateVolume();
		if (Time.unscaledTime < nextTick) return;
		nextTick = Time.unscaledTime + .09f;
		Tick();
	}

	private void UpdateVolume()
	{
		AudioListener.volume = muted ? 0f : master.value / 100f;
		feedback.volume = clicks.value / 100f;
		volume.text = master.value + "%";
		clickVolume.text = clicks.value + "%";
		muteLabel.text = Text(muted ? "unmute" : "silent");
	}

	public void Tick()
	{
		if (feedback.volume > 0 && AudioListener.volume > 0)
			feedback.PlayOneShot(feedback.clip);
	}

	private void ChangeLanguage(int step)
	{
		var locales = LocalizationSettings.AvailableLocales.Locales;
		int current = locales.IndexOf(LocalizationSettings.SelectedLocale);
		languageStep = step;
		LocalizationSettings.SelectedLocale = locales[(current + step + locales.Count) % locales.Count];
		PlayerPrefs.Save();
	}

	public void Refresh()
	{
		var locale = LocalizationSettings.SelectedLocale;
		string name = locale.Identifier.CultureInfo?.NativeName ?? locale.LocaleName;
		language.text = char.ToUpperInvariant(name[0]) + name.Substring(1);
		if (languageStep != 0) UIMotion.Content(language, Vector2.right * (languageStep * 8));
		languageStep = 0;
		UpdateVolume();
	}

	private void OnDisable() => PlayerPrefs.Save();
}
