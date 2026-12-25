using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

public class SwipeInput : MonoBehaviour
{
	public static SwipeInput Instance { get; private set; }

	[SerializeField] private float minSwipeDistance = 30f;

	private const float BrakeHoldDelay = 0.18f;
	private const float SwipeScreenFraction = 0.045f;

	private enum Gesture { None, Pending, Brake, SwipeLeft, SwipeRight }

	private Vector2 startPos;
	private float brakeAfter;
	private Gesture gesture;
	private TouchControl activeTouch;
	private int activeTouchId;

	public event System.Action OnSwipeLeft;
	public event System.Action OnSwipeRight;
	internal bool IsBraking { get; private set; }
	internal RectTransform PauseButton { get; set; }

	private void Awake()
	{
		if (Instance == null)
		{
			Instance = this;
		}
		else
		{
			Destroy(gameObject);
		}
	}

	private void Update()
	{
		if (Touchscreen.current is { } screen)
		{
			UpdateTouch(screen);
		}
		else if (Application.isEditor && Mouse.current is { } mouse)
		{
			if (activeTouch != null)
				CancelPointer();
			Vector2 position = mouse.position.ReadValue();
			if (mouse.leftButton.wasPressedThisFrame)
				BeginGesture(position);
			if (mouse.leftButton.isPressed || mouse.leftButton.wasReleasedThisFrame)
				UpdateGesture(position, mouse.leftButton.wasReleasedThisFrame);
			else
				CancelPointer();
		}
		else
		{
			CancelPointer();
		}

		var keyboard = Keyboard.current;
		IsBraking = gesture == Gesture.Brake || (keyboard != null && keyboard.downArrowKey.isPressed);
		if (keyboard == null)
			return;
		if (keyboard.leftArrowKey.wasPressedThisFrame || keyboard.aKey.wasPressedThisFrame)
			OnSwipeLeft?.Invoke();
		if (keyboard.rightArrowKey.wasPressedThisFrame || keyboard.dKey.wasPressedThisFrame)
			OnSwipeRight?.Invoke();
	}

	private void UpdateTouch(Touchscreen screen)
	{
		if (activeTouch == null || activeTouch.device != screen)
		{
			CancelPointer();
			// Отслеживаем конкретный палец. Primary Touch заканчивается только после отпускания всех пальцев.
			foreach (var touch in screen.touches)
			{
				if (!touch.press.wasPressedThisFrame)
					continue;
				activeTouch = touch;
				activeTouchId = touch.touchId.ReadValue();
				BeginGesture(touch.startPosition.ReadValue());
				break;
			}
		}
		if (activeTouch == null)
			return;

		var phase = activeTouch.phase.ReadValue();
		if (activeTouch.touchId.ReadValue() != activeTouchId || phase == TouchPhase.Canceled || phase == TouchPhase.None)
		{
			CancelPointer();
			return;
		}

		bool released = phase == TouchPhase.Ended;
		UpdateGesture(activeTouch.position.ReadValue(), released);
		if (released)
			activeTouch = null;
	}

	private void BeginGesture(Vector2 position)
	{
		if (PauseButton != null && RectTransformUtility.RectangleContainsScreenPoint(PauseButton, position))
		{
			gesture = Gesture.None;
			return;
		}
		startPos = position;
		brakeAfter = Time.unscaledTime + BrakeHoldDelay;
		gesture = Gesture.Pending;
	}

	private void UpdateGesture(Vector2 position, bool released)
	{
		if (gesture == Gesture.Pending)
		{
			Vector2 delta = position - startPos;
			float horizontal = Mathf.Abs(delta.x);
			float swipeDistance = Mathf.Max(minSwipeDistance, Mathf.Min(Screen.width, Screen.height) * SwipeScreenFraction);
			if (horizontal >= swipeDistance && horizontal > Mathf.Abs(delta.y))
				gesture = delta.x > 0f ? Gesture.SwipeRight : Gesture.SwipeLeft;
			else if (!released && Time.unscaledTime >= brakeAfter)
				gesture = Gesture.Brake;
		}

		if (!released)
			return;

		Gesture completed = gesture;
		gesture = Gesture.None;
		if (completed == Gesture.SwipeLeft)
			OnSwipeLeft?.Invoke();
		else if (completed == Gesture.SwipeRight)
			OnSwipeRight?.Invoke();
	}

	private void CancelPointer()
	{
		activeTouch = null;
		gesture = Gesture.None;
	}

	private void OnDisable()
	{
		CancelPointer();
		IsBraking = false;
	}

	private void OnApplicationFocus(bool hasFocus)
	{
		if (!hasFocus)
		{
			CancelPointer();
			IsBraking = false;
		}
	}
}
