using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class TrafficCar : MonoBehaviour
{
	[Header("Movement")]
	public float speed = 10f;
	public int laneIndex = 1;

	[Header("Crash Effect")]
	[SerializeField] private float crashSpinSpeed = 270f;
	[SerializeField] private float bounceBackDistance = 2f;
	[SerializeField] private float crashDuration = 1f;

	private const float MinimumFollowingGap = 2.5f;
	private const float FollowingHeadway = 1.1f;
	private const float FollowingResponseTime = 1.4f;
	internal const float Braking = 2.2f;
	private const float ChangeTime = 1.6f;
	private CarAcceleration acceleration;
	private List<TrafficCar> traffic;
	private float requiredWidth;
	private float baseSpeed;
	private float modelLimit;
	private float emergencyBraking = float.PositiveInfinity;
	private float decisionTimer;
	private float returnDelay;
	private bool keepLeft;
	private float roadSpeedLimit = float.PositiveInfinity;
	private int targetLane;
	private float changeProgress;
	private TrafficCar passedCar;
	private int returnLane;
	private double passEnd;
	private float passUntil;
	private const string BodyPaintName = "BodyPaint";
	private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
	private BoxCollider hitbox;
	private Rigidbody body;
	private Material bodyPaint;
	private Material cargoPaint;
	private ArticulatedTruck truck;
	private Vector3 expectedPosition;
	private CarController road;
	private RoadGenerator variableRoad;
	private TrafficCar leader;
	private float direction;
	private float minZOffset;
	private float maxZOffset;
	private float currentSpeed;
	private bool isCrashed = false;
	private Coroutine crashRoutine;
	internal bool IsBraking { get; private set; }
	internal float ForwardSpeed => currentSpeed;
	internal bool TravelsForward => direction > 0f;
	private float RoadScrollSpeed => variableRoad != null ? variableRoad.ScrollSpeed :
		road != null ? road.ForwardSpeed : (TravelsForward ? speed : 0f);
	private float CruiseSpeed => GetRoadSpeed(speed);

	private void Awake()
	{
		direction = transform.forward.z < 0f ? -1f : 1f;
		currentSpeed = CruiseSpeed;
		truck = GetComponent<ArticulatedTruck>();
		if (truck == null && GetComponent<CarBrakeLights>() == null)
			gameObject.AddComponent<CarBrakeLights>();

		// Назначаем тег Traffic, если он существует в проекте; иначе пропускаем,
		// чтобы не падать с ошибкой "Tag is not defined".
		if (IsTagDefined("Traffic"))
			gameObject.tag = "Traffic";

		hitbox = GetComponent<BoxCollider>();
		if (hitbox == null)
			hitbox = gameObject.AddComponent<BoxCollider>();
		hitbox.isTrigger = true;
		if (truck == null)
			CarHitbox.FitToModel(hitbox);
		else
		{
			hitbox.center = truck.Pair.Tractor.Bounds.center;
			hitbox.size = truck.Pair.Tractor.Bounds.size;
		}

		foreach (var lamp in GetComponentsInChildren<Light>())
			lamp.enabled = false;

		body = GetComponent<Rigidbody>();
		if (body == null)
			body = gameObject.AddComponent<Rigidbody>();
		body.isKinematic = true;
		body.useGravity = false;
		body.interpolation = RigidbodyInterpolation.Interpolate;

		UpdateOffsets();
	}

	private void UpdateOffsets()
	{
		Vector2 zOffsets = GetZOffsets(truck != null ? truck.LocalBounds : new Bounds(hitbox.center, hitbox.size),
			transform.localToWorldMatrix);
		minZOffset = zOffsets.x;
		maxZOffset = zOffsets.y;
	}

	internal void SetBodyColor(Color srgbColor)
	{
		SetPaint(BodyPaintName, ref bodyPaint, srgbColor);
		if (truck != null && truck.Pair.Trailer != null)
			SetPaint("CargoPaint", ref cargoPaint, new Color(Random.value, Random.value, Random.value));
	}

	private void SetPaint(string materialName, ref Material paint, Color color)
	{
		if (paint == null)
		{
			foreach (var renderer in GetComponentsInChildren<MeshRenderer>(true))
			{
				var materials = renderer.sharedMaterials;
				bool changed = false;
				for (int i = 0; i < materials.Length; i++)
				{
					var source = materials[i];
					if (source == null || source.name != materialName || !source.HasProperty(BaseColor))
						continue;

					paint ??= new Material(source);
					materials[i] = paint;
					changed = true;
				}
				if (changed)
					renderer.sharedMaterials = materials;
			}
		}

		if (paint != null)
			paint.SetColor(BaseColor, color);
	}

	private void OnDestroy()
	{
		if (bodyPaint != null)
			Destroy(bodyPaint);
		if (cargoPaint != null)
			Destroy(cargoPaint);
	}

	internal static Vector2 GetZOffsets(Bounds bounds, Matrix4x4 localToWorld)
	{
		Vector3 halfSize = bounds.extents;
		float halfLength = Mathf.Abs(localToWorld.m20) * halfSize.x
			+ Mathf.Abs(localToWorld.m21) * halfSize.y
			+ Mathf.Abs(localToWorld.m22) * halfSize.z;
		float centerZ = localToWorld.MultiplyVector(bounds.center).z;
		return new Vector2(centerZ - halfLength, centerZ + halfLength);
	}

	internal bool HasSpawnGap(float spawnNearZ, float spawnSpeed)
	{
		float otherSpeed = GetRoadSpeed(spawnSpeed);
		float leaderSpeed = TravelsForward ? otherSpeed : currentSpeed;
		float followerSpeed = TravelsForward ? currentSpeed : otherSpeed;
		return spawnNearZ - WorldZBounds.y >= RequiredGap(followerSpeed, leaderSpeed);
	}

	private float GetRoadSpeed(float configuredSpeed) =>
		Mathf.Max(0f, variableRoad == null && TravelsForward
			? (road != null ? road.CruiseSpeed : RoadScrollSpeed) - configuredSpeed : configuredSpeed);

	// Зеркала тягача помещаются в полосу, но оставляют меньше штатных 25 см.
	internal static float RequiredWidth(float width, bool articulated) =>
		articulated ? Mathf.Min(width + 0.25f, RoadLayout.LaneWidth) : width + 0.25f;

	internal bool ShouldDespawn(float behind, float ahead)
	{
		if (isCrashed) return false;
		var bounds = WorldZBounds;
		return bounds.y < behind || bounds.x > ahead;
	}

	internal void Forget(TrafficCar removed)
	{
		if (leader == removed) leader = null;
		if (passedCar == removed) passedCar = null;
	}

	internal void Despawn()
	{
		if (truck == null)
		{
			Destroy(gameObject);
			return;
		}
		gameObject.SetActive(false);
		leader = passedCar = null;
		traffic = null;
		truck.Pair.Pool.Push(this);
	}

	internal void ResetForSpawn(Vector3 position, Quaternion rotation)
	{
		body.position = position;
		body.rotation = rotation;
		transform.SetPositionAndRotation(position, rotation);
		direction = transform.forward.z < 0f ? -1f : 1f;
		targetLane = returnLane = 0;
		decisionTimer = returnDelay = changeProgress = passUntil = 0f;
		passEnd = 0d;
		roadSpeedLimit = float.PositiveInfinity;
		IsBraking = false;
		truck.ResetPose();
		UpdateOffsets();
		gameObject.SetActive(true);
	}

	internal void SetupMovement(CarController roadController, RoadGenerator currentRoad, List<TrafficCar> cars,
		CarHeadlightCatalogEntry entry, float baseKmh, bool keepLeft, float loadBraking = 0f)
	{
		this.keepLeft = keepLeft;
		road = roadController;
		variableRoad = currentRoad;
		traffic = cars;
		baseSpeed = baseKmh / 3.6f;
		modelLimit = (entry?.maxSpeedKmh ?? 0f) / 3.6f;
		acceleration = new CarAcceleration(entry, modelLimit, 2.2f);
		if (entry != null)
			emergencyBraking = loadBraking > 0f ? loadBraking : CarController.BrakingFor(entry.brakeProfile);
		requiredWidth = RequiredWidth(truck != null ? truck.Pair.Bounds.size.x :
			hitbox.size.x * Mathf.Abs(transform.lossyScale.x), truck != null);
		currentSpeed = CruiseSpeed;
		if (variableRoad != null)
		{
			Vector3 position = body.position;
			position.x = GetRoadX(position.z);
			body.position = position;
			transform.position = position;
			expectedPosition = position;
		}
	}

	private float GetRoadX(float worldZ)
	{
		double distance = variableRoad.DistanceAt(worldZ);
		float centerOffset = hitbox.center.x * transform.lossyScale.x * direction;
		var section = variableRoad.RunAt(distance).Sample(distance);
		float x = section.LaneX(laneIndex);
		if (targetLane != 0)
			x = Mathf.SmoothStep(x, section.LaneX(targetLane), changeProgress);
		return x - centerOffset;
	}

	internal void Follow(TrafficCar carAhead) => leader = carAhead;

	private void FixedUpdate()
	{
		if (isCrashed)
			return;

		Vector3 position = body.position;
		bool teleported = truck != null && (position - expectedPosition).sqrMagnitude > 0.01f;
		if (teleported)
		{
			truck.ResetPose();
			UpdateOffsets();
		}
		if (variableRoad != null)
			UpdateTraffic(position.z);
		float targetSpeed = Mathf.Min(roadSpeedLimit, leader == null ? CruiseSpeed : GetFollowingSpeed());
		float previousSpeed = currentSpeed;
		float rate = targetSpeed < currentSpeed ? Braking : acceleration.At(currentSpeed);
		if (targetSpeed < currentSpeed && leader != null && leader.currentSpeed < currentSpeed)
		{
			// Усиливаем торможение только если оставшейся дистанции уже не хватает.
			float room = direction * (leader.RearZ - position.z - FrontOffset) - MinimumFollowingGap;
			float closing = currentSpeed - leader.currentSpeed;
			float required = closing * closing / (2f * Mathf.Max(room, 0.1f));
			rate = Mathf.Clamp(required, Braking, emergencyBraking);
		}
		float deltaTime = Time.fixedDeltaTime;
		float nextSpeed = Mathf.MoveTowards(currentSpeed, targetSpeed, rate * deltaTime);

		// Торможение считаем относительно дороги, а прокрутку вычитаем при перемещении кузова.
		float stoppedZ = position.z - RoadScrollSpeed * deltaTime;
		if (leader != null)
		{
			float safeZ = leader.RearZ + leader.WorldVelocityZ * deltaTime - FrontOffset;
			float safeTravel = Mathf.Max(0f, direction * (safeZ - stoppedZ) - MinimumFollowingGap);
			nextSpeed = Mathf.Min(nextSpeed, safeTravel / deltaTime);
		}

		currentSpeed = nextSpeed;
		IsBraking = (previousSpeed - currentSpeed) / deltaTime >= 0.2f;
		position.z = stoppedZ + direction * currentSpeed * deltaTime;
		if (variableRoad != null)
			position.x = GetRoadX(position.z);
		if (truck != null)
		{
			if (!teleported)
				truck.Advance(direction * (position.x - body.position.x), currentSpeed * deltaTime);
			expectedPosition = position;
			UpdateOffsets();
		}
		body.MovePosition(position);
	}

	private float FrontOffset => TravelsForward ? maxZOffset : minZOffset;
	private float WorldVelocityZ => isCrashed ? 0f : direction * currentSpeed - RoadScrollSpeed;

	private Vector2 WorldZBounds => isCrashed
		? GetZOffsets(truck != null ? truck.LocalBounds : new Bounds(hitbox.center, hitbox.size),
			transform.localToWorldMatrix) + Vector2.one * transform.position.z
		: new Vector2(minZOffset, maxZOffset) + Vector2.one * body.position.z;

	private float RearZ
	{
		get
		{
			Vector2 bounds = WorldZBounds;
			return TravelsForward ? bounds.x : bounds.y;
		}
	}

	private float GetFollowingSpeed()
	{
		float gap = direction * (leader.RearZ - (body.position.z + FrontOffset));
		return Mathf.Min(CruiseSpeed, SafeSpeed(gap, leader.currentSpeed));
	}

	private static float GetDesiredGap(float roadSpeed)
	{
		return MinimumFollowingGap + FollowingHeadway * roadSpeed;
	}

	// Запас на реакцию и плавное погашение разницы скоростей.
	internal static float RequiredGap(float following, float leading)
	{
		float closing = Mathf.Max(0f, following - leading);
		return GetDesiredGap(leading) + closing * FollowingResponseTime + closing * closing / (2f * Braking);
	}

	private static float SafeSpeed(float gap, float leading)
	{
		float room = gap - GetDesiredGap(leading);
		if (room <= 0f)
			return Mathf.Max(0f, leading + room / FollowingResponseTime);
		float response = Braking * FollowingResponseTime;
		return leading + Mathf.Sqrt(response * response + 2f * Braking * room) - response;
	}

	internal bool WouldCatch(float frontZ, float speed)
	{
		float distance = direction * (RearZ - frontZ);
		float closing = speed - currentSpeed;
		return distance > 0f && closing > 0f &&
			distance < RequiredGap(speed, currentSpeed) + 5f * closing;
	}

	internal bool Occupies(int lane)
	{
		if (lane == 0) return false;
		if (laneIndex == lane || targetLane == lane) return true;
		if (truck == null || truck.Pair.Trailer == null) return false;
		// Кабина уже завершила манёвр, но задний свес ещё может занимать соседнюю полосу.
		double distance = variableRoad.DistanceAt(RearZ);
		float x = variableRoad.RunAt(distance).Sample(distance).LaneX(lane);
		Bounds bounds = truck.LocalBounds;
		float center = body.position.x + direction * bounds.center.x;
		return Mathf.Abs(x - center) < bounds.extents.x + RoadLayout.LaneWidth * 0.5f;
	}

	internal bool AllowsSpawn(int lane, Vector2 bounds, float velocity)
	{
		if (returnLane != 0)
		{
			float near = TravelsForward ? bounds.x : bounds.y;
			float closing = Mathf.Max(0f, -direction * velocity);
			if (direction * (near - RearZ) >= 0f &&
				direction * (variableRoad.DistanceAt(near) - passEnd) <= closing * Mathf.Max(0f, passUntil - Time.time))
				return false;
		}
		if (!Occupies(lane)) return true;
		if (direction * velocity < 0f) return false;

		Vector2 other = WorldZBounds;
		float gap = bounds.x - other.y;
		bool behind = gap < 0f;
		if (behind) gap = other.x - bounds.y;
		return gap >= (behind == TravelsForward
			? RequiredGap(Mathf.Abs(velocity), currentSpeed)
			: RequiredGap(currentSpeed, Mathf.Abs(velocity)));
	}

	private void UpdateTraffic(float z)
	{
		if (targetLane != 0)
		{
			if (truck == null || currentSpeed > 0f)
				changeProgress += Time.fixedDeltaTime / ChangeTime;
			if (changeProgress >= 1f)
			{
				laneIndex = targetLane;
				returnDelay = 1.5f;
				targetLane = 0;
				changeProgress = 0f;
				if (laneIndex == returnLane)
				{
					returnLane = 0;
					passedCar = null;
				}
			}
		}

		leader = null;
		float nearest = float.PositiveInfinity;
		foreach (var car in traffic)
		{
			if (car == null || car == this || TravelsForward != car.TravelsForward) continue;
			if (!car.Occupies(laneIndex) && (targetLane == 0 || !car.Occupies(targetLane)) &&
				(truck == null || (!Occupies(car.laneIndex) && !Occupies(car.targetLane)))) continue;
			if (car == passedCar && laneIndex != returnLane && !Occupies(returnLane)) continue;
			float ahead = direction * (car.RearZ - z - FrontOffset);
			if (direction * (car.RearZ - RearZ) > 0f && ahead < nearest)
			{
				nearest = ahead;
				leader = car;
			}
		}

		if (returnLane != 0)
		{
			bool clear = passedCar == null ||
				direction * (RearZ - passedCar.body.position.z - passedCar.FrontOffset) >= GetDesiredGap(passedCar.currentSpeed);
			if (targetLane == 0 && clear && CanMerge(returnLane, z))
				targetLane = returnLane;
			return;
		}

		returnDelay = Mathf.Max(0f, returnDelay - Time.fixedDeltaTime);
		decisionTimer -= Time.fixedDeltaTime;
		if (decisionTimer > 0f || targetLane != 0) return;
		decisionTimer = 0.2f;
		double distance = variableRoad.DistanceAt(z);
		var run = variableRoad.RunAt(distance);
		if (!run.Layout.IsTransition)
			speed = Mathf.Min(modelLimit, baseSpeed + (run.Layout.From.LanesPerSide > 1 ? 20f / 3.6f : 0f));
		int side = TravelsForward ? 1 : -1;
		int inner = laneIndex - side;
		float approach = Mathf.Max(currentSpeed, CruiseSpeed);
		float horizon = RequiredGap(approach, 0f) + approach + 10f;
		roadSpeedLimit = float.PositiveInfinity;
		if (!Fits(z, horizon, laneIndex))
		{
			if (inner != 0 && Fits(z, horizon, inner) && CanMerge(inner, z))
				targetLane = inner;
			else
			{
				float low = 0f, high = horizon;
				for (int i = 0; i < 8; i++)
				{
					float mid = (low + high) * 0.5f;
					if (Fits(z, mid, laneIndex)) low = mid;
					else high = mid;
				}
				roadSpeedLimit = SafeSpeed(low, 0f);
			}
			return;
		}

		if (leader != null && leader.currentSpeed + 2f < CruiseSpeed &&
			nearest <= RequiredGap(currentSpeed, leader.currentSpeed) + 12f + ChangeTime * Mathf.Max(0f, currentSpeed - leader.currentSpeed))
		{
			if (inner != 0)
			{
				if (Fits(z, horizon, inner) && CanMerge(inner, z))
					targetLane = inner;
			}
			else if (!run.Layout.IsTransition && run.Layout.From.LanesPerSide == 1)
				TryPass(z, distance, run);
			return;
		}

		int outer = laneIndex + side;
		if (keepLeft || returnDelay > 0f || run.Layout.IsTransition ||
			Mathf.Abs(outer) > run.Layout.From.LanesPerSide ||
			!Fits(z, horizon + approach * ChangeTime, outer) || !CanMerge(outer, z))
			return;
		foreach (var car in traffic)
		{
			if (car != null && car != this && car.TravelsForward == TravelsForward &&
				car.Occupies(outer) && car.WouldCatch(z + FrontOffset, CruiseSpeed))
				return;
		}
		targetLane = outer;
	}

	private bool Fits(float z, float length, int lane) =>
		variableRoad.TryGetTrafficSpawn(z, direction * length, lane, requiredWidth, out _, minZOffset, maxZOffset);

	private bool CanMerge(int lane, float z)
	{
		// Резервируем обе полосы до выхода хвоста. Проверяем сближение за весь манёвр.
		float duration = ChangeTime;
		if (truck != null && truck.Pair.Trailer != null) duration += Mathf.Abs(RearZ - z) / Mathf.Max(1f, currentSpeed);
		double distance = variableRoad.PlayerDistance;
		float laneX = variableRoad.RunAt(distance).Sample(distance).LaneX(lane);
		float halfLane = RoadLayout.LaneWidth * 0.5f;
		var player = road.WorldZBounds;
		float playerSpeed = TravelsForward && player.x > z + FrontOffset
			? road.ForwardSpeed : road.MaxTravel(duration) / duration;
		if ((road.CurrentLane == lane || road.OverlapsX(laneX - halfLane, laneX + halfLane)) &&
			!ClearForMerge(player, direction * playerSpeed, duration))
			return false;
		foreach (var car in traffic)
		{
			if (car == null || car == this || !car.Occupies(lane)) continue;
			if (!ClearForMerge(car.WorldZBounds, direction * car.direction * car.currentSpeed, duration))
				return false;
		}
		return true;
	}

	private bool ClearForMerge(Vector2 other, float otherSpeed, float duration)
	{
		var own = WorldZBounds;
		float forwardGap = TravelsForward ? other.x - own.y : own.x - other.y;
		float backwardGap = TravelsForward ? own.x - other.y : other.x - own.y;
		if (truck != null) backwardGap -= truck.Pair.RearSwing;
		if (forwardGap < 0f && backwardGap < 0f) return false;
		bool ahead = forwardGap >= 0f;
		float rear = ahead ? currentSpeed : otherSpeed;
		float front = ahead ? otherSpeed : currentSpeed;
		if (!ahead && leader != null)
			front = Mathf.Min(front, leader.currentSpeed);
		return (ahead ? forwardGap : backwardGap) >= RequiredGap(rear, Mathf.Max(0f, front))
			+ duration * Mathf.Max(0f, rear - front);
	}

	private void TryPass(float z, double distance, RoadRun run)
	{
		// Пока выходим из полосы, продолжаем следовать за лидером.
		// Для прогноза берём минимальное ускорение на всём диапазоне разгона.
		if (leader.targetLane != 0 || leader.returnLane != 0 || leader.isCrashed ||
			leader.CruiseSpeed + 3f >= CruiseSpeed || currentSpeed < leader.CruiseSpeed ||
			currentSpeed > CruiseSpeed || leader.currentSpeed > leader.CruiseSpeed)
			return;
		float gain = direction * (leader.body.position.z + leader.FrontOffset - RearZ)
			+ GetDesiredGap(leader.CruiseSpeed);
		float delta = CruiseSpeed - leader.CruiseSpeed;
		float a = acceleration.At(CruiseSpeed);
		float initial = Mathf.Clamp(currentSpeed - Braking * ChangeTime - leader.CruiseSpeed, 0f, delta);
		float ramp = (delta - initial) / a;
		float rampGain = 0.5f * (initial + delta) * ramp;
		float chase = gain <= rampGain
			? (Mathf.Sqrt(initial * initial + 2f * gain * a) - initial) / a
			: ramp + (gain - rampGain) / delta;
		float seconds = 2f * ChangeTime + chase + 0.6f;
		float path = seconds * CruiseSpeed + 10f;
		double end = distance + direction * path;
		if (end + minZOffset < run.Start || end + maxZOffset > run.End ||
			distance + minZOffset < run.Start || distance + maxZOffset > run.End ||
			!CanMerge(-laneIndex, z)) return;

		var player = road.WorldZBounds;
		float playerGap = direction * ((TravelsForward ? player.x : player.y) - z - FrontOffset);
		if (playerGap >= 0f)
		{
			float approach = TravelsForward ? 0f : road.MaxTravel(seconds);
			if (playerGap < seconds * CruiseSpeed + approach + 15f) return;
		}
		else if (direction * (RearZ - (TravelsForward ? player.y : player.x)) <
			15f + Mathf.Max(0f, direction * road.MaxTravel(seconds) - seconds * leader.CruiseSpeed))
			return;

		foreach (var car in traffic)
		{
			if (car == null || car == this || car == leader) continue;
			var bounds = car.WorldZBounds;
			float ahead = direction * ((TravelsForward ? bounds.x : bounds.y) - z - FrontOffset);
			float behind = direction * (RearZ - (TravelsForward ? bounds.y : bounds.x));
			if (car.returnLane != 0 && Mathf.Max(ahead, behind) < path + seconds * car.CruiseSpeed)
				return;
			if (behind >= 0f) continue;
			float approaching = TravelsForward == car.TravelsForward ? 0f :
				Mathf.Max(car.currentSpeed, Mathf.Min(car.modelLimit, car.baseSpeed + 20f / 3.6f));
			if (ahead < path + seconds * approaching + GetDesiredGap(CruiseSpeed))
				return;
		}
		passedCar = leader;
		returnLane = laneIndex;
		targetLane = -laneIndex;
		passEnd = end + FrontOffset;
		passUntil = Time.time + seconds;
	}

	internal void StartCrashEffect()
	{
		if (isCrashed)
			return;

		isCrashed = true;
		currentSpeed = 0f;
		IsBraking = false;

		// Отключаем коллайдер, чтобы не было повторных срабатываний
		hitbox.enabled = false;
		if (truck != null && truck.TrailerCollider != null) truck.TrailerCollider.enabled = false;
		body.interpolation = RigidbodyInterpolation.None;

		if (crashRoutine != null)
			StopCoroutine(crashRoutine);
		crashRoutine = StartCoroutine(CrashRoutine());
	}

	private IEnumerator CrashRoutine()
	{
		float spinDirection = Random.value > 0.5f ? 1f : -1f;
		float elapsed = 0f;

		// Небольшой "отскок" назад при ударе
		Vector3 startPos = transform.position;
		Vector3 targetPos = startPos + Vector3.forward * bounceBackDistance;

		while (elapsed < crashDuration)
		{
			elapsed += Time.unscaledDeltaTime;
			float t = Mathf.Clamp01(elapsed / crashDuration);
			
			// Ease out для плавной остановки
			float easedT = 1f - Mathf.Pow(1f - t, 3f);
			
			// Отскок назад
			transform.position = Vector3.Lerp(startPos, targetPos, easedT);
			
			// Вращение
			float currentSpinSpeed = Mathf.Lerp(crashSpinSpeed, 0f, easedT);
			transform.Rotate(0f, currentSpinSpeed * spinDirection * Time.unscaledDeltaTime, 0f, Space.World);
			
			// Микро-дрожание
			transform.position += new Vector3(
				Mathf.Sin(elapsed * 25f) * 0.015f * (1f - t),
				0f,
				Mathf.Cos(elapsed * 18f) * 0.01f * (1f - t)
			);

			yield return null;
		}
	}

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
