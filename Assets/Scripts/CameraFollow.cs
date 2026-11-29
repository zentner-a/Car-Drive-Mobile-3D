using UnityEngine;

public class CameraFollow : MonoBehaviour
{
	[Header("Target")]
	[SerializeField] private Transform target;

	[Header("Offset")]
	[SerializeField] private Vector3 baseOffset = new Vector3(0f, 2f, -5f);
	[SerializeField] [Tooltip("Additional distance along Z axis (negative = further back)")] private float extraDistance = 0f;
	[SerializeField] private float lookAheadDistance = 0f;

	[Header("Smoothing")]
	[SerializeField] private float smoothSpeed = 5f;

	private Vector3 basePosition;
	private CameraShake cameraShake;

	private void Awake()
	{
		basePosition = transform.position;
		cameraShake = GetComponent<CameraShake>();
	}

	private void LateUpdate()
	{
		if (target == null)
			return;

		Vector3 offset = baseOffset;
		offset.z += extraDistance;

		Vector3 desiredPosition = target.position + offset;
		basePosition = Vector3.Lerp(basePosition, desiredPosition, smoothSpeed * Time.deltaTime);

		Vector3 lookTarget = target.position + Vector3.forward * lookAheadDistance;
		Quaternion desiredRotation = Quaternion.LookRotation(lookTarget - basePosition);
		transform.rotation = Quaternion.Slerp(transform.rotation, desiredRotation, smoothSpeed * Time.deltaTime);

		Vector3 shakeOffset = cameraShake != null ? cameraShake.CurrentOffset : Vector3.zero;
		transform.position = basePosition + shakeOffset;
	}
}
