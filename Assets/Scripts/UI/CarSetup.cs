public enum Upgrade { Paint, Lights, Brakes, Tint }
public enum BeamTint { Factory, Amber, White, Ice }

public readonly struct CarSetup
{
	public int Paint { get; }
	public HeadlightType Lights { get; }
	public BrakeProfile Brakes { get; }
	public BeamTint Tint { get; }

	public CarSetup(int paint, HeadlightType lights, BrakeProfile brakes, BeamTint tint = BeamTint.Factory)
	{
		Paint = paint;
		Lights = lights;
		Brakes = brakes;
		Tint = tint;
	}
}
