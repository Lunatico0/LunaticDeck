namespace MacroDeckHost.Platform.Demand;

/// <summary>Implemented by a built-in integration whose poll can park while nobody looks at its result.
/// Integrations are built without dependency injection, so the host hands the gate over after creating
/// them and before they start polling.</summary>
public interface IPollDemandAware
{
	void UseDemandGate(PollDemandGate gate);
}
