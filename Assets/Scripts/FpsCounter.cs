using UnityEngine;

public class FpsCounter : MonoBehaviour
{
	[Header("Отображение")]
	[SerializeField] private bool showFps = true;
	[SerializeField] private int fontSize = 20;
	[SerializeField] private Color textColor = Color.green;
	[SerializeField] private Vector2 position = new Vector2(10f, 10f);

	[Header("Расчёт")]
	[SerializeField] private float updateInterval = 0.5f;

	private int frames = 0;
	private float elapsedTime;
	private float fps;

#if UNITY_ANDROID && !UNITY_EDITOR
	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
	private static void SetAndroidFrameRate()
	{
		Application.targetFrameRate = 60;
	}
#endif

	private void Update()
	{
		if (!showFps)
			return;

		elapsedTime += Time.unscaledDeltaTime;
		++frames;

		if (elapsedTime >= updateInterval && elapsedTime > 0f)
		{
			fps = frames / elapsedTime;
			elapsedTime = 0f;
			frames = 0;
		}
	}

	private void OnGUI()
	{
		if (!showFps)
			return;

		var style = new GUIStyle
		{
			fontSize = fontSize,
			normal = { textColor = textColor },
			alignment = TextAnchor.UpperLeft
		};

		GUI.Label(new Rect(position.x, position.y, 200, fontSize), $"FPS: {fps:F1}", style);
	}
}
