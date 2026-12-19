using UnityEngine;

// Характеристики гружёной фуры выводятся из заводских данных соло-тягача.
// Мощность мотора и сила торможения от массы не растут, поэтому все три
// показателя выражаются через одно отношение масс:
//   ratio = m_тягача / (m_тягача + m_прицепа + m_груза)
// Разгон 0–100: время растёт линейно с массой (E = ½mv² при той же мощности).
// Макс. скорость: падает мягко — масса мешает только через сопротивление качению.
// Торможение: дольше из-за роста кинетической энергии на те же тормоза.
internal static class TruckLoadPerformance
{
	internal const float MinCargoKg = 2000f;
	internal const float MaxCargoKg = 30000f;
	private const float TrailerEmptyKg = 7000f;
	private const float TractorEmptyKg = 7000f;

	internal static CarHeadlightCatalogEntry Create(CarHeadlightCatalogEntry solo, out float braking)
	{
		float ratio = TractorEmptyKg / (TractorEmptyKg + TrailerEmptyKg + Random.Range(MinCargoKg, MaxCargoKg));
		braking = CarController.BrakingFor(solo.brakeProfile) * Mathf.Pow(ratio, 0.25f);
		return new CarHeadlightCatalogEntry
		{
			model = solo.model,
			headlightType = solo.headlightType,
			maxSpeedKmh = solo.maxSpeedKmh * Mathf.Pow(ratio, 0.2f),
			zeroToHundredSeconds = solo.zeroToHundredSeconds / ratio,
			brakeProfile = solo.brakeProfile
		};
	}
}
