using UnityEngine;
using UnityEngine.EventSystems;

// Один переход на узел. Не смещаем ScrollRect.content и элементы авторазметки.
internal sealed class UIMotion : MonoBehaviour
{
	private CanvasGroup group;
	private RectTransform rect;
	private Vector2 origin, from, to, redirect;
	private UnityEngine.UI.Graphic install;
	private float alpha, duration;
	private double started;
	private const float Exit = .08f, Enter = .15f;
	private bool visible, phased;
	private float unlockAlpha;

	private static UIMotion Get(GameObject target)
	{
		if (target.TryGetComponent(out UIMotion motion)) return motion;
		motion = target.AddComponent<UIMotion>();
		motion.enabled = false;
		motion.rect = (RectTransform)target.transform;
		if (!target.TryGetComponent(out motion.group)) motion.group = target.AddComponent<CanvasGroup>();
		return motion;
	}

	public static void Panel(GameObject target, bool show, Vector2 offset = default, float revealTime = 0, bool phased = false)
	{
		if (!show && !target.activeSelf) return;
		var motion = Get(target);
		if (motion.visible == show && (motion.enabled || show)) return;
		if (!motion.enabled)
		{
			motion.origin = motion.rect.anchoredPosition;
			if (show)
			{
				motion.group.alpha = 0;
				motion.rect.anchoredPosition = motion.origin + offset;
			}
		}
		motion.visible = show;
		motion.redirect = Vector2.zero;
		motion.phased = phased && revealTime <= 0;
		motion.unlockAlpha = revealTime > 0 ? .5f : .15f;
		bool ready = show && motion.group.alpha >= motion.unlockAlpha;
		motion.group.interactable = ready;
		motion.group.blocksRaycasts = ready || (!show && phased && motion.group.alpha > 0);
		motion.to = show ? motion.origin : motion.origin + offset;
		target.SetActive(true);
		float seconds = phased ? (show ? Enter : Exit) : (show ? .22f : .16f);
		motion.Begin(revealTime > 0 ? revealTime : seconds);
		// Разворот уже видимого экрана не ждёт повторно и не сбрасывает его позу.
		if (phased && show && motion.alpha == 0) motion.started += Exit;
	}

	// При входе уже движется вся коллекция, при подтверждении — только её кнопки.
	public static void Slot(GameObject target, bool show, bool animate)
	{
		if (animate)
		{
			Panel(target, show);
			return;
		}
		if (target.TryGetComponent(out UIMotion motion))
		{
			motion.enabled = false;
			motion.group.alpha = show ? 1 : 0;
			motion.visible = motion.group.blocksRaycasts = motion.group.interactable = show;
		}
		target.SetActive(show);
	}

	// Обе границы движутся вместе: 94 под отмену и 10 зазора.
	public static void Installation(GameObject cancel, UnityEngine.UI.Graphic install, bool confirming)
	{
		if (!confirming && !cancel.activeSelf) return;
		var motion = Get(cancel);
		motion.install = install;
		Panel(cancel, confirming, Vector2.left * 104);
		motion.LayoutInstallation();
	}

	private void LayoutInstallation()
	{
		float left = 104 + rect.anchoredPosition.x - origin.x;
		install.rectTransform.offsetMin = Vector2.right * left;
		// Нажатие в будущей зоне отмены не подтверждает установку даже на первом кадре.
		install.raycastPadding = new Vector4(visible ? 104 - left : 0, 0, 0, 0);
	}

	// Текст уже заменён. Не гасим его до нуля при частом перелистывании.
	public static void Content(Component target, Vector2 offset = default)
	{
		var motion = Get(target.gameObject);
		if (motion.enabled && !motion.group.interactable) return;
		motion.phased = false;
		motion.redirect = motion.enabled ? offset : Vector2.zero;
		if (!motion.enabled)
		{
			motion.origin = motion.rect.anchoredPosition;
			motion.rect.anchoredPosition += offset;
			motion.group.alpha = .45f;
		}
		motion.visible = true;
		motion.to = motion.origin;
		motion.Begin(.18f);
	}

	private void Begin(float seconds)
	{
		from = rect.anchoredPosition;
		alpha = group.alpha;
		started = Time.unscaledTimeAsDouble;
		duration = seconds;
		enabled = true;
	}

	private void LateUpdate()
	{
		float t = Mathf.Clamp01((float)(Time.unscaledTimeAsDouble - started) / duration);
		float eased = 1 - (1 - t) * (1 - t) * (1 - t);
		float fade = visible && alpha == 0 ? t * t * (3 - 2 * t) : eased;
		if (phased) fade = visible ? t * (2 - t) : t * t * (3 - 2 * t);
		group.alpha = Mathf.Lerp(alpha, visible ? 1 : 0, fade);
		if (from != to || redirect != Vector2.zero)
		{
			// При повторном вводе короткая дуга к новой стороне без скачка в начале.
			float arc = 4.5f * t * (1 - t) * (1 - t);
			rect.anchoredPosition = Vector2.Lerp(from, to, eased) + redirect * arc;
		}
		if (install != null) LayoutInstallation();
		if (visible && !group.interactable && group.alpha >= unlockAlpha)
			group.blocksRaycasts = group.interactable = true;
		if (t < 1) return;
		if (!visible) gameObject.SetActive(false);
		rect.anchoredPosition = origin;
		enabled = false;
	}
}

// Второй палец, уже лежащий на «Купить», не может подтвердить новую цену.
internal sealed class PurchasePress : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
{
	private PointerEventData held;

	public void OnPointerDown(PointerEventData data)
	{
		Cancel();
		held = data;
	}

	public void OnPointerUp(PointerEventData data)
	{
		if (held == data) held = null;
	}

	public void Cancel()
	{
		if (held != null) held.eligibleForClick = false;
		held = null;
	}

	private void OnDisable() => Cancel();
}
