using System.Collections;
using UnityEngine;

public class CarController : MonoBehaviour
{
	[Header("Movement")]
	[SerializeField] private float forwardSpeed = 12f;
	[SerializeField] [Tooltip("Скорость перестроения между полосами. Чем больше — тем быстрее машина уходит на соседнюю полосу.")] private float laneChangeSpeed = 10f;
	[SerializeField] [Tooltip("Максимальное отклонение от центра влево/вправо. Ограничивает, насколько далеко машина может уйти в сторону.")] private float maxSideOffset = 10f;

	[Header("Lanes")]
	[SerializeField] private int laneCount = 3;
	[SerializeField] private float laneWidth = 3.5f;
	[SerializeField] [Min(1f), InspectorName("Скорость на грунтовой обочине (км/ч)")] private float shoulderSpeedKmh = 55f;
	[SerializeField] [Min(1f), InspectorName("Скорость на закрывшейся полосе (км/ч)")] private float closedLaneSpeedKmh = 35f;

	[Header("Visual")]
	[SerializeField] [Tooltip("Смещение визуала машины относительно центра полосы, если pivot модели в FBX не по центру.")] private float visualCenterOffset = 0f;
	[SerializeField] [Tooltip("Автоматически сдвигать машину при старте так, чтобы центр её визуала (MeshRenderer) совпадал с целевой полосой.")] private bool autoCenterToVisual = true;

	[Header("Crash Effect")]
	[SerializeField] [Tooltip("Сила разворота машины при аварии (градусов в секунду)")] private float crashSpinSpeed = 360f;
	[SerializeField] [Tooltip("Случайное направление разворота")] private bool randomSpinDirection = true;

	private const float ShoulderDeceleration = 20f;
	private const float HundredKmh = 100f / 3.6f;
	private CarAcceleration acceleration = new CarAcceleration(null, 0f, 7f);
	private float brakingDeceleration = 10f;

	private int currentLaneIndex;
	private float targetX;
	private int roadSlot = 1;
	private float currentSpeed;
	private float hitboxCenterX;
	private float halfCarWidth;
	private float frontOffset;
	private float rearOffset;
	internal RoadGenerator VariableRoad { get; private set; }
	internal float CruiseSpeed => forwardSpeed;
	internal Vector2 WorldZBounds => new Vector2(rearOffset, frontOffset) + Vector2.one * body.position.z;
	internal bool OverlapsX(float min, float max)
	{
		float center = body.position.x + hitboxCenterX;
		return center + halfCarWidth >= min && center - halfCarWidth <= max;
	}
	internal float MinimumForwardSpeed => Mathf.Min(forwardSpeed, shoulderSpeedKmh / 3.6f);
	internal float ClosedLaneSpeed => Mathf.Min(forwardSpeed, closedLaneSpeedKmh / 3.6f);
	internal bool IsBraking => isActiveAndEnabled && !isCrashed && subscribedInput != null && subscribedInput.IsBraking;
	internal bool IsCrashed => isCrashed;

	private SwipeInput subscribedInput;
	private BoxCollider hitbox;
	private Rigidbody body;
	private bool isCrashed = false;
	private Coroutine crashRoutine;

	internal void ApplyPerformance(CarHeadlightCatalogEntry entry)
	{
		if (entry == null)
			return;

		if (entry.maxSpeedKmh > 0f)
			forwardSpeed = entry.maxSpeedKmh / 3.6f;
		if (entry.zeroToHundredSeconds > 0f && forwardSpeed > 0f)
			acceleration = new CarAcceleration(entry, forwardSpeed, 7f);

		brakingDeceleration = BrakingFor(entry.brakeProfile);
	}

	internal static float BrakingFor(BrakeProfile profile)
	{
		float stoppingDistance = profile switch
		{
			BrakeProfile.Sport => 35f,
			BrakeProfile.Ceramic => 30f,
			_ => 56f
		};
		return HundredKmh * HundredKmh / (2f * stoppingDistance);
	}

	// Верхняя оценка пути при полном газе. Ускорение падает с ростом скорости.
	internal float MaxTravel(float seconds)
	{
		float a = acceleration.At(currentSpeed);
		float ramp = Mathf.Min(seconds, Mathf.Max(0f, forwardSpeed - currentSpeed) / a);
		return ramp * (currentSpeed + 0.5f * a * ramp) + (seconds - ramp) * forwardSpeed;
	}

	private float NextSpeed(float speed, float target, bool braking, float deltaTime)
	{
		if (speed > target || braking)
		{
			float next = Mathf.MoveTowards(speed, Mathf.Min(speed, target), ShoulderDeceleration * deltaTime);
			return braking ? Mathf.Min(next, Mathf.Max(0f, speed - brakingDeceleration * deltaTime)) : next;
		}

		// Оцениваем ускорение в середине шага, в том числе при отпускании тормоза.
		float midpoint = speed + 0.5f * deltaTime * acceleration.At(speed);
		return Mathf.Min(target, speed + deltaTime * acceleration.At(midpoint));
	}

	private void Awake()
	{
		currentSpeed = 0f;
		currentLaneIndex = laneCount / 2;
		targetX = GetLaneX(currentLaneIndex);
		targetX = Mathf.Clamp(targetX, -maxSideOffset, maxSideOffset);

		// Назначаем тег Player, если он существует в проекте; иначе пропускаем,
		// чтобы не падать с ошибкой "Tag is not defined".
		if (IsTagDefined("Player"))
			gameObject.tag = "Player";

		hitbox = GetComponent<BoxCollider>();
		if (hitbox == null)
			hitbox = gameObject.AddComponent<BoxCollider>();
		hitbox.isTrigger = true;
		CarHitbox.FitToModel(hitbox);

		Vector3 pos = transform.position;
		pos.x = targetX + visualCenterOffset;
		transform.position = pos;

		if (autoCenterToVisual)
			CenterToVisual();

		body = GetComponent<Rigidbody>();
		if (body == null)
			body = gameObject.AddComponent<Rigidbody>();
		body.isKinematic = true;
		body.useGravity = false;
		body.interpolation = RigidbodyInterpolation.Interpolate;

		if (GetComponent<CarBrakeLights>() == null)
			gameObject.AddComponent<CarBrakeLights>();
	}

	private void CenterToVisual()
	{
		var renderers = GetComponentsInChildren<MeshRenderer>();
		if (renderers.Length == 0)
			return;

		Bounds bounds = renderers[0].bounds;
		for (int i = 1; i < renderers.Length; i++)
			bounds.Encapsulate(renderers[i].bounds);

		float correctionX = targetX + visualCenterOffset - bounds.center.x;
		if (Mathf.Approximately(correctionX, 0f))
			return;

		Vector3 pos = transform.position;
		pos.x += correctionX;
		transform.position = pos;
	}

	private void OnEnable()
	{
		ConnectInput();
	}

	private void OnDisable()
	{
		if (subscribedInput != null)
		{
			subscribedInput.OnSwipeLeft -= SwipeLeft;
			subscribedInput.OnSwipeRight -= SwipeRight;
		}
		subscribedInput = null;
	}

	private void Update()
	{
		if (isCrashed)
			return;

		if (subscribedInput == null)
			ConnectInput();
	}

	private void FixedUpdate()
	{
		if (isCrashed)
		{
			// Отключаем после доставки всех контактов предыдущего шага физики.
			hitbox.enabled = false;
			return;
		}

		Vector3 position = body.position;
		float targetSpeed = forwardSpeed;
		if (VariableRoad != null && !UpdateRoadPosition(position.x, out targetSpeed))
			return;
		currentSpeed = NextSpeed(currentSpeed, targetSpeed, IsBraking, Time.fixedDeltaTime);
		position.x = Mathf.MoveTowards(position.x, targetX, laneChangeSpeed * Time.fixedDeltaTime);
		body.MovePosition(position);
	}

	internal void BindRoad(RoadGenerator road)
	{
		VariableRoad = road;
		hitboxCenterX = hitbox.center.x * transform.lossyScale.x;
		halfCarWidth = hitbox.size.x * Mathf.Abs(transform.lossyScale.x) * 0.5f;
		frontOffset = (hitbox.center.z + hitbox.size.z * 0.5f) * transform.lossyScale.z;
		rearOffset = (hitbox.center.z - hitbox.size.z * 0.5f) * transform.lossyScale.z;
		ResetRoadPosition();
	}

	private void ResetRoadPosition()
	{
		roadSlot = 1;
		currentSpeed = 0f;
		double distance = VariableRoad.PlayerDistance;
		targetX = VariableRoad.RunAt(distance).Sample(distance).LaneX(roadSlot) - hitboxCenterX;
		Vector3 position = body.position;
		position.x = targetX;
		body.position = position;
		transform.position = position;
	}

	private bool UpdateRoadPosition(float rootX, out float targetSpeed)
	{
		targetSpeed = forwardSpeed;
		double distance = VariableRoad.PlayerDistance;
		double front = distance + frontOffset;
		double previousFront = VariableRoad.PreviousPlayerDistance + frontOffset;
		RoadRun frontRun = VariableRoad.RunAt(front);
		RoadCrossSection frontSlice = frontRun.Sample(front);
		RoadCrossSection slice = VariableRoad.RunAt(distance).Sample(distance);
		float center = rootX + hitboxCenterX;
		float closing = frontRun.Layout.ClosingOffset;

		bool median = IsMedianAlongCar(frontSlice);
		if (median && Mathf.Abs(center) - halfCarWidth < RoadLayout.MedianBarrierHalfWidth)
		{
			Crash();
			return false;
		}

		if (!frontRun.Layout.SwapsOuterLaneAndShoulder && closing >= 0f &&
			previousFront < frontRun.Start + closing && front >= frontRun.Start + closing)
		{
			float retainedEdge = frontSlice.MedianHalfWidth + frontRun.Layout.To.LanesPerSide * RoadLayout.LaneWidth;
			if (Mathf.Abs(center) > retainedEdge && frontRun.Layout.To.HasShoulder)
				roadSlot = center > 0f ? RoadLayout.Shoulder : -RoadLayout.Shoulder;
			else if (Mathf.Abs(center) <= retainedEdge && !frontSlice.FitsLane(roadSlot, halfCarWidth * 2f))
				roadSlot = FindRoadSlot(frontSlice, center, 0, false, median);
			// Без обочины машина остаётся на закрывшейся полосе: она проезжая, но со штрафом
			// скорости (см. onClosedLane ниже). Вернуться на неё с валидной полосы нельзя —
			// FindRoadSlot её не предложит, т.к. она не проходит FitsPlayerSlot.
		}

		RoadRun run = VariableRoad.RunAt(distance);
		bool beforeClosing = run.Layout.Narrows && distance < run.Start + run.Layout.ClosingOffset;
		roadSlot = slice.ResolvePlayerSlot(roadSlot);
		// Машину застало сужение без обочины: едем по закрывшейся полосе, пока под ней есть асфальт.
		bool onClosedLane = false;
		if (run.Layout.Narrows && !run.Layout.To.HasShoulder && !beforeClosing)
		{
			float retained = slice.MedianHalfWidth + run.Layout.To.LanesPerSide * RoadLayout.LaneWidth;
			onClosedLane = Mathf.Abs(center) > retained &&
				Mathf.Abs(center) + halfCarWidth <= slice.DrivingHalfWidth + 0.001f;
		}
		// A swipe started before the divider may still target the opposite side.
		if ((median && roadSlot * center < 0f) || (!beforeClosing && !onClosedLane && !slice.FitsPlayerSlot(roadSlot, halfCarWidth * 2f)))
			roadSlot = FindRoadSlot(slice, center, 0, true, median);

		targetX = slice.PlayerSlotX(roadSlot) - hitboxCenterX;
		float nextCenter = Mathf.MoveTowards(center, targetX + hitboxCenterX, laneChangeSpeed * Time.fixedDeltaTime);
		if (VariableRoad.HitsShoulderObstacle(VariableRoad.PreviousPlayerDistance + rearOffset, front,
			Mathf.Min(center, nextCenter) - halfCarWidth, Mathf.Max(center, nextCenter) + halfCarWidth))
		{
			Crash();
			return false;
		}
		if (slice.IsGravel(nextCenter))
			targetSpeed = MinimumForwardSpeed;
		if (onClosedLane)
			targetSpeed = Mathf.Min(targetSpeed, ClosedLaneSpeed);
		return true;
	}

	private bool IsMedianAlongCar(RoadCrossSection front)
	{
		double rearDistance = VariableRoad.PlayerDistance + rearOffset;
		return front.HasMedianBarrier || VariableRoad.RunAt(rearDistance).Sample(rearDistance).HasMedianBarrier;
	}

	private int FindRoadSlot(RoadCrossSection slice, float x, int direction, bool includeShoulder, bool median)
	{
		float bestDistance = float.PositiveInfinity;
		int bestSlot = direction == 0 ? (x < 0f ? -1 : 1) : roadSlot;
		for (int slot = -RoadLayout.Shoulder; slot <= RoadLayout.Shoulder; slot++)
		{
			if (slot == 0 || (median && slot * x < 0f) ||
				(!includeShoulder && Mathf.Abs(slot) == RoadLayout.Shoulder) ||
				!slice.FitsPlayerSlot(slot, halfCarWidth * 2f))
				continue;

			float delta = slice.PlayerSlotX(slot) - x;
			float candidateDistance = Mathf.Abs(delta);
			if ((direction == 0 || delta * direction > 0.001f) && candidateDistance < bestDistance)
			{
				bestDistance = candidateDistance;
				bestSlot = slot;
			}
		}
		return bestSlot;
	}

	private void ConnectInput()
	{
		if (subscribedInput != null || SwipeInput.Instance == null)
			return;
		subscribedInput = SwipeInput.Instance;
		subscribedInput.OnSwipeLeft += SwipeLeft;
		subscribedInput.OnSwipeRight += SwipeRight;
	}

	private void SwipeLeft() => ChangeLane(-1);
	private void SwipeRight() => ChangeLane(1);

	private void OnTriggerEnter(Collider other)
	{
		if (other.attachedRigidbody == null || !other.attachedRigidbody.TryGetComponent<TrafficCar>(out var traffic))
			return;

		traffic.StartCrashEffect();
		Crash();
	}

	private void Crash()
	{
		if (isCrashed)
			return;

		StartCrashEffect();
		GameOverManager.Instance?.TriggerGameOver();
	}

	private void StartCrashEffect()
	{
		isCrashed = true;
		body.interpolation = RigidbodyInterpolation.None;
		
		// Отключаем ввод
		if (subscribedInput != null)
		{
			subscribedInput.OnSwipeLeft -= SwipeLeft;
			subscribedInput.OnSwipeRight -= SwipeRight;
			subscribedInput = null;
		}

		// Запускаем корутину разворота
		if (crashRoutine != null)
			StopCoroutine(crashRoutine);
		crashRoutine = StartCoroutine(CrashSpinRoutine());
	}

	private IEnumerator CrashSpinRoutine()
	{
		float spinDirection = randomSpinDirection ? (Random.value > 0.5f ? 1f : -1f) : 1f;
		float elapsed = 0f;
		float duration = 1.5f; // длительность анимации разворота

		while (elapsed < duration)
		{
			elapsed += Time.unscaledDeltaTime; // используем unscaledTime, так как Time.timeScale будет меняться
			float t = Mathf.Clamp01(elapsed / duration);
			
			// Эффект замедления вращения к концу (ease out)
			float easedT = 1f - Mathf.Pow(1f - t, 3f);
			float currentSpinSpeed = Mathf.Lerp(crashSpinSpeed, 0f, easedT);
			
			transform.Rotate(0f, currentSpinSpeed * spinDirection * Time.unscaledDeltaTime, 0f, Space.World);
			
			// Небольшой "дрожание" позиции для реалистичности
			transform.position += new Vector3(
				Mathf.Sin(elapsed * 20f) * 0.02f * (1f - t),
				0f,
				Mathf.Cos(elapsed * 15f) * 0.01f * (1f - t)
			);

			yield return null;
		}
	}

	private float GetLaneX(int index)
	{
		float totalWidth = (laneCount - 1) * laneWidth;
		float startX = -totalWidth * 0.5f;
		return startX + index * laneWidth;
	}

	public void ChangeLane(int direction)
	{
		if (isCrashed)
			return;
		if (VariableRoad != null)
		{
			double distance = VariableRoad.PlayerDistance + frontOffset;
			RoadCrossSection slice = VariableRoad.RunAt(distance).Sample(distance);
			roadSlot = FindRoadSlot(slice, slice.PlayerSlotX(roadSlot), direction, true, IsMedianAlongCar(slice));
			return;
		}

		int newLane = currentLaneIndex + direction;
		newLane = Mathf.Clamp(newLane, 0, laneCount - 1);

		if (newLane != currentLaneIndex)
		{
			currentLaneIndex = newLane;
			targetX = GetLaneX(currentLaneIndex);
			targetX = Mathf.Clamp(targetX, -maxSideOffset, maxSideOffset);
		}
	}

	public void ResetPosition()
	{
		// Сброс состояния аварии
		isCrashed = false;
		currentSpeed = 0f;
		if (crashRoutine != null)
		{
			StopCoroutine(crashRoutine);
			crashRoutine = null;
		}

		// Восстанавливаем поворот
		transform.rotation = Quaternion.identity;

		// Включаем коллайдер обратно
		hitbox.enabled = true;
		body.interpolation = RigidbodyInterpolation.Interpolate;

		// Переподключаем ввод
		ConnectInput();

		if (VariableRoad != null)
		{
			ResetRoadPosition();
			return;
		}

		currentLaneIndex = laneCount / 2;
		targetX = GetLaneX(currentLaneIndex);
		targetX = Mathf.Clamp(targetX, -maxSideOffset, maxSideOffset);
		Vector3 pos = body.position;
		pos.x = targetX + visualCenterOffset;
		body.position = pos;
	}

	public int CurrentLane => VariableRoad != null ? roadSlot : currentLaneIndex;
	public float ForwardSpeed => currentSpeed;

	private static bool IsTagDefined(string tagName)
	{
		var go = new GameObject();
		bool result = false;
		try
		{
			go.tag = tagName;
			result = true;
		}
		catch (UnityEngine.UnityException)
		{
			result = false;
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(go);
		}
		return result;
	}
}

internal readonly struct CarAcceleration
{
	private readonly float initialAcceleration;
	private readonly float curveFactor;

	internal CarAcceleration(CarHeadlightCatalogEntry entry, float maxSpeedMps, float fallbackAcceleration)
	{
		initialAcceleration = fallbackAcceleration;
		curveFactor = 0f;
		if (entry != null && entry.zeroToHundredSeconds > 0f && maxSpeedMps > 0f)
		{
			const float hundredKmh = 100f / 3.6f;
			// t(v) = v * (1 + k * (v / vmax)²) / a0. Подбираем a0 по времени 0–100.
			curveFactor = 3.25f / (maxSpeedMps * maxSpeedMps);
			initialAcceleration = hundredKmh * (1f + curveFactor * hundredKmh * hundredKmh) / entry.zeroToHundredSeconds;
		}
	}

	internal float At(float speed) => initialAcceleration / (1f + 3f * curveFactor * speed * speed);
}
