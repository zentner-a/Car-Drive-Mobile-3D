using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Changes only rendered vertices: RectTransforms and raycast areas stay unchanged.
public sealed class ButtonFeedback : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler, ISubmitHandler, ICancelHandler
{
	private const float PressScale = 0.95f;
	private const float PressTime = 0.075f;
	private const float ReleaseTime = 0.135f;
	private readonly List<ButtonFeedbackGraphic> visuals = new List<ButtonFeedbackGraphic>();
	private Button button;
	private RectTransform rect;
	private Coroutine animation;
	private bool held;
	private bool exited;
	private int pointerId;
	private float scale = 1f;

	public static void Attach(Button button)
	{
		if (button == null) return;
		var feedback = button.GetComponent<ButtonFeedback>();
		if (feedback == null) feedback = button.gameObject.AddComponent<ButtonFeedback>();
		feedback.Initialize(button);
	}

	private void Awake() => Initialize(GetComponent<Button>());

	private void Initialize(Button target)
	{
		if (target == null || button == target) return;
		button = target;
		rect = transform as RectTransform;
		if (rect == null) return;
		foreach (var graphic in GetComponentsInChildren<Graphic>(true))
		{
			// A nested button owns its own visuals and feedback.
			if (graphic.GetComponentInParent<Button>(true) != button) continue;
			var effect = graphic.GetComponent<ButtonFeedbackGraphic>();
			if (effect == null) effect = graphic.gameObject.AddComponent<ButtonFeedbackGraphic>();
			effect.Bind(this, graphic);
			visuals.Add(effect);
		}
	}

	public void OnPointerDown(PointerEventData eventData)
	{
		if (eventData.button != PointerEventData.InputButton.Left || !CanPress()) return;
		held = true;
		pointerId = eventData.pointerId;
		StartPress();
	}

	public void OnPointerUp(PointerEventData eventData)
	{
		if (held && eventData.pointerId == pointerId) held = false;
	}

	public void OnPointerExit(PointerEventData eventData)
	{
		if (!held || eventData.pointerId != pointerId) return;
		held = false;
		exited = true;
	}

	public void OnSubmit(BaseEventData eventData)
	{
		if (!CanPress()) return;
		held = false;
		StartPress();
	}

	public void OnCancel(BaseEventData eventData) => held = false;

	private bool CanPress() => isActiveAndEnabled && button != null && button.IsActive() && button.IsInteractable();

	private void StartPress()
	{
		if (animation != null) StopCoroutine(animation);
		exited = false;
		animation = StartCoroutine(Animate());
	}

	private IEnumerator Animate()
	{
		float start = scale;
		float elapsed = 0f;
		while (elapsed < PressTime && !exited && CanPress())
		{
			elapsed += Time.unscaledDeltaTime;
			SetScale(Mathf.Lerp(start, PressScale, Ease(elapsed / PressTime)));
			yield return null;
		}
		while (held && CanPress()) yield return null;
		held = false;
		start = scale;
		elapsed = 0f;
		while (elapsed < ReleaseTime)
		{
			elapsed += Time.unscaledDeltaTime;
			SetScale(Mathf.Lerp(start, 1f, Ease(elapsed / ReleaseTime)));
			yield return null;
		}
		SetScale(1f);
		animation = null;
	}

	private static float Ease(float value)
	{
		value = Mathf.Clamp01(value);
		return 1f - (1f - value) * (1f - value);
	}

	private void SetScale(float value)
	{
		if (Mathf.Approximately(scale, value)) return;
		scale = value;
		foreach (var visual in visuals)
			if (visual != null) visual.Refresh();
	}

	internal Vector3 ScaleVertex(Transform graphic, Vector3 vertex)
	{
		Vector3 center = graphic.InverseTransformPoint(rect.TransformPoint(rect.rect.center));
		return center + (vertex - center) * scale;
	}

	private void OnDisable()
	{
		held = false;
		if (animation != null) StopCoroutine(animation);
		animation = null;
		SetScale(1f);
	}
}

// TMP builds its own mesh, so it uses its vertex callback instead of ModifyMesh.
public sealed class ButtonFeedbackGraphic : BaseMeshEffect
{
	private ButtonFeedback owner;
	private TMP_Text text;

	internal void Bind(ButtonFeedback feedback, Graphic target)
	{
		if (text != null) text.OnPreRenderText -= ModifyText;
		owner = feedback;
		text = target as TMP_Text;
		if (text != null) text.OnPreRenderText += ModifyText;
	}

	internal void Refresh()
	{
		if (graphic != null) graphic.SetVerticesDirty();
	}

	public override void ModifyMesh(VertexHelper vertices)
	{
		if (!IsActive() || owner == null || text != null) return;
		var vertex = new UIVertex();
		for (int i = 0; i < vertices.currentVertCount; i++)
		{
			vertices.PopulateUIVertex(ref vertex, i);
			vertex.position = owner.ScaleVertex(transform, vertex.position);
			vertices.SetUIVertex(vertex, i);
		}
	}

	private void ModifyText(TMP_TextInfo info)
	{
		if (!IsActive() || owner == null) return;
		for (int i = 0; i < info.materialCount; i++)
		{
			var mesh = info.meshInfo[i];
			for (int j = 0; j < mesh.vertexCount; j++)
				mesh.vertices[j] = owner.ScaleVertex(transform, mesh.vertices[j]);
		}
	}

	protected override void OnDestroy()
	{
		if (text != null) text.OnPreRenderText -= ModifyText;
		base.OnDestroy();
	}
}
