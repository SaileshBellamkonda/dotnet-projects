// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Health;

/// <summary>
/// Validates <see cref="NetTillerHealthOptions"/> for the shared checks and for every credential domain (the options name is the service key).
/// </summary>
/// <remarks>
/// <para>
/// All failures are reported together, each prefixed with the credential domain when it is a keyed one. A message names the option and its limits, never the value.
/// </para>
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection and used as the implementation of IValidateOptions<NetTillerHealthOptions>, so it is not actually unused.")]
internal sealed class NetTillerHealthOptionsValidator : IValidateOptions<NetTillerHealthOptions>
{
	private static readonly TimeSpan _maxStall = TimeSpan.FromHours(24);

	private static readonly TimeSpan _maxDomain = TimeSpan.FromDays(30);

	/// <inheritdoc/>
	public ValidateOptionsResult Validate(string? name, NetTillerHealthOptions options)
	{
		if (options is null)
		{
			return ValidateOptionsResult.Fail("NetTillerHealthOptions instance is null.");
		}

		string prefix = string.IsNullOrEmpty(name) || string.Equals(name, Options.DefaultName, StringComparison.Ordinal)
			? string.Empty
			: $"[{name}] ";
		List<string> failures = [];
		void Fail(string message) => failures.Add(prefix + message);

		if (options.Window < NetTillerHealthOptions.MinWindow || options.Window > NetTillerHealthOptions.MaxWindow)
		{
			Fail("Window must be from 10 seconds to 1 hour.");
		}

		if (options.GateStallAfter < TimeSpan.FromMinutes(1) || options.GateStallAfter > _maxStall)
		{
			Fail("GateStallAfter must be from 1 minute to 24 hours.");
		}

		if (options.SessionsInUseLimit is < 1)
		{
			Fail("SessionsInUseLimit must be at least 1, or unset.");
		}

		if (options.PoolMinimumReuses < 1)
		{
			Fail("PoolMinimumReuses must be at least 1.");
		}

		if (options.PoolFailureDegradedPercent is < 1 or > 100)
		{
			Fail("PoolFailureDegradedPercent must be from 1 to 100.");
		}

		if (options.PoolFailureUnhealthyPercent < options.PoolFailureDegradedPercent || options.PoolFailureUnhealthyPercent > 100)
		{
			Fail("PoolFailureUnhealthyPercent must be from PoolFailureDegradedPercent to 100.");
		}

		if (options.LeaseWaitersDegradedAt < 1)
		{
			Fail("LeaseWaitersDegradedAt must be at least 1.");
		}

		ValidatePair(options.LeaseBusyDegradedAt, options.LeaseBusyUnhealthyAt, nameof(NetTillerHealthOptions.LeaseBusyDegradedAt), nameof(NetTillerHealthOptions.LeaseBusyUnhealthyAt), Fail);
		ValidatePair(options.LeaseLostDegradedAt, options.LeaseLostUnhealthyAt, nameof(NetTillerHealthOptions.LeaseLostDegradedAt), nameof(NetTillerHealthOptions.LeaseLostUnhealthyAt), Fail);
		ValidatePair(options.AbandonedClosesDegradedAt, options.AbandonedClosesUnhealthyAt, nameof(NetTillerHealthOptions.AbandonedClosesDegradedAt), nameof(NetTillerHealthOptions.AbandonedClosesUnhealthyAt), Fail);

		if (options.DomainDegradedAfter < TimeSpan.FromSeconds(1) || options.DomainDegradedAfter > _maxDomain)
		{
			Fail("DomainDegradedAfter must be from 1 second to 30 days.");
		}

		if (options.DomainUnhealthyAfter < options.DomainDegradedAfter || options.DomainUnhealthyAfter > _maxDomain)
		{
			Fail("DomainUnhealthyAfter must be from DomainDegradedAfter to 30 days.");
		}

		if (options.ProtocolMinimumCalls < 1)
		{
			Fail("ProtocolMinimumCalls must be at least 1.");
		}

		if (options.ProtocolFailureUnhealthyPercent is < 1 or > 100)
		{
			Fail("ProtocolFailureUnhealthyPercent must be from 1 to 100.");
		}

		return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
	}

	private static void ValidatePair(int degradedAt, int unhealthyAt, string degradedName, string unhealthyName, Action<string> fail)
	{
		if (degradedAt < 1)
		{
			fail($"{degradedName} must be at least 1.");
		}

		if (unhealthyAt < degradedAt)
		{
			fail($"{unhealthyName} must be at least {degradedName}.");
		}
	}
}
