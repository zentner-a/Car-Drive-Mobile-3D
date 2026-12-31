using UnityEngine;
using UnityEngine.UI;
using TMPro;
using static DriveText;

public sealed class Workshop : MonoBehaviour
{
	public TMP_Text model, choice, detail, action;
	public Button[] tabs, options;
	public Button install, cancel, lightMode;
	public TMP_Text lightAction;
	public Color accent, surface, ink, paper, muted;
	public GameObject stockIcon;
	private DriverGarage driver;
	private GarageCatalog catalog;
	private ShowroomPreview preview;
	private GarageCar car;
	private int tab, option;
	private bool confirming, tint;
	private int confirmationFrame;
	private PurchasePress purchase;
	private Upgrade Part => tint ? Upgrade.Tint : (Upgrade)tab;
	private bool Engine => tab == 3;

	public void Initialize(DriverGarage garage, GarageCatalog config, ShowroomPreview display)
	{
		driver = garage;
		catalog = config;
		preview = display;
		cancel.gameObject.SetActive(false);
		for (int i = 0; i < tabs.Length; i++)
		{
			int page = i;
			tabs[i].onClick.AddListener(() => SelectTab(page));
		}
		for (int i = 0; i < options.Length; i++)
		{
			int slot = i;
			options[i].onClick.AddListener(() =>
			{
				int value = Part == Upgrade.Lights ? slot + 1 : slot;
				if (option == value && !confirming) return;
				float step = value.CompareTo(option);
				option = value;
				confirming = false;
				Draw();
				ChangeLabels(Vector2.right * (step * 6));
			});
		}
		install.onClick.AddListener(Apply);
		purchase = install.gameObject.AddComponent<PurchasePress>();
		cancel.onClick.AddListener(() => Cancel());
		lightMode.onClick.AddListener(() => SelectTab(1, !tint));
	}

	public void Show(GarageCar item)
	{
		car = item;
		model.text = Name(car);
		SelectTab(0, initial: true);
	}

	private void SelectTab(int page, bool editTint = false, bool initial = false)
	{
		int step = page != tab ? page.CompareTo(tab) : editTint.CompareTo(tint);
		bool reset = confirming || option != Installed(driver.Setup(car));
		confirming = false;
		tint = editTint;
		tab = page;
		option = Installed(driver.Setup(car));
		Draw();
		if (initial || (step == 0 && !reset)) return;
		Vector2 shift = Vector2.right * (step * 9);
		if (step != 0) UIMotion.Content(options[0].transform.parent, shift);
		ChangeLabels(shift);
	}

	private void ChangeLabels(Vector2 shift)
	{
		UIMotion.Content(choice, shift);
		UIMotion.Content(detail, shift);
		UIMotion.Content(action);
	}

	private int Installed(CarSetup setup) => tab switch
	{
		0 => setup.Paint, 1 => tint ? (int)setup.Tint : (int)setup.Lights, 2 => (int)setup.Brakes, _ => -1
	};

	public bool Cancel()
	{
		if (!confirming) return false;
		confirming = false;
		Draw();
		ConfirmationChanged();
		return true;
	}

	private void Apply()
	{
		if (Engine || !install.IsInteractable() || (confirming && confirmationFrame == Time.frameCount)) return;
		if (driver.Cost(car, Part, option) > 0 && !confirming)
		{
			confirming = true;
			confirmationFrame = Time.frameCount;
		}
		else
		{
			confirming = false;
			driver.TryFit(car, Part, option);
		}
		Draw();
		ConfirmationChanged();
	}

	private void ConfirmationChanged()
	{
		UIMotion.Content(detail, Vector2.up * (confirming ? -5 : 5));
		UIMotion.Content(action);
	}

	public void CancelPress() => purchase.Cancel();

	private void Draw()
	{
		CancelPress();
		var setup = driver.Setup(car);
		int paint = tab == 0 ? option : setup.Paint;
		HeadlightType light = Part == Upgrade.Lights ? (HeadlightType)option : setup.Lights;
		var color = tint ? (BeamTint)option : setup.Tint;
		preview.Show(car, paint == 0 ? (Color?)null : catalog.Paints[paint - 1], light, color);
		lightMode.gameObject.SetActive(tab == 1);
		lightAction.text = Text(tint ? "type" : "tint");
		for (int i = 0; i < tabs.Length; i++)
		{
			tabs[i].targetGraphic.color = i == tab ? accent : surface;
			tabs[i].GetComponentInChildren<TMP_Text>().color = i == tab ? ink : paper;
		}

		int count = tint ? 4 : tab == 0 ? catalog.Paints.Length + 1 : tab == 1 ? 2 : 3;
		for (int i = 0; i < options.Length; i++)
		{
			var b = options[i];
			b.gameObject.SetActive(i < count);
			if (i >= count) continue;
			int value = Part == Upgrade.Lights ? i + 1 : i;
			var rect = (RectTransform)b.transform;
			rect.anchorMin = new Vector2((float)i / count, 0);
			rect.anchorMax = new Vector2((i + 1f) / count, 1);
			b.interactable = !Engine && driver.Cost(car, Part, value) >= 0;
			bool chosen = value == option;
			var label = b.GetComponentInChildren<TMP_Text>(true);
			var sample = b.GetComponentInChildren<RawImage>(true);
			sample.gameObject.SetActive(tab == 0);
			b.targetGraphic.color = chosen ? (tab == 0 ? accent : paper) : tab == 0 ? Color.clear : surface;
			if (tab == 0)
			{
				label.text = "";
				sample.color = i == 0 ? surface : catalog.Paints[i - 1];
			}
			else
			{
				label.text = Engine ? Text(i == 0 ? "chip" : i == 1 ? "turbo" : "swap")
					: Text((tint ? "tint." : tab == 1 ? "lights." : "brakes.") + value);
				label.color = chosen ? ink : b.interactable ? paper : muted;
			}
		}
		stockIcon.SetActive(tab == 0);
		int cost = Engine ? -1 : driver.Cost(car, Part, option);
		bool equipped = option == Installed(setup);
		bool missing = cost > driver.Balance;
		choice.text = tab switch
		{
			0 => Text(option == 0 ? "stock" : "paint." + option),
			1 => tint ? Text("tint") : Format("beam", CarHeadlights.RangeFor(light)),
			2 => Format("stop", StoppingDistance((BrakeProfile)option)),
			_ => Text("engine")
		};
		detail.text = confirming ? Format("priceAsk", cost) : missing ? Format("short", cost - driver.Balance)
			: Engine ? Text("lockedEngine") : tab == 0 ? Text("change")
			: Format("current", Text((tint ? "tint." : tab == 1 ? "lights." : "brakes.") + Installed(setup)));
		UIMotion.Installation(cancel.gameObject, install.targetGraphic, confirming);
		install.interactable = !equipped && !missing && cost >= 0;
		install.targetGraphic.color = install.interactable ? accent : surface;
		action.color = install.interactable ? ink : muted;
		action.text = Engine ? Text("soon") : equipped ? Text("equipped") : cost < 0 ? Text("noParts")
			: confirming ? Text("confirm") : cost == 0 ? Text("fit") : Format(missing ? "cost" : "fitPaid", cost);
	}

	private static int StoppingDistance(BrakeProfile brakes)
	{
		const float speed = 100f / 3.6f;
		return Mathf.RoundToInt(speed * speed / (2f * CarController.BrakingFor(brakes)));
	}
}
