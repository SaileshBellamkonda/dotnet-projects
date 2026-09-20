// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Resilience.CircuitBreaker;

/// <summary>
/// Validates <see cref="CircuitBreakerOptions"/>.
/// </summary>
/// <remarks>
/// <para>
/// All failures are reported together. A message names the option and its limits, never the value.
/// </para>
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection and used as the implementation of IValidateOptions<CircuitBreakerOptions>, so it is not actually unused.")]
internal sealed class CircuitBreakerOptionsValidator : IValidateOptions<CircuitBreakerOptions>
{
	private static readonly TimeSpan _cooldownLimit = TimeSpan.FromHours(1);

	/// <inheritdoc/>
	public ValidateOptionsResult Validate(string? name, CircuitBreakerOptions options)
	{
		if (options is null)
		{
			return ValidateOptionsResult.Fail("CircuitBreakerOptions instance is null.");
		}

		List<string> failures = [];

		if (options.FailureThreshold is < 1 or > CircuitBreakerOptions.MAX_FAILURE_THRESHOLD_LIMIT)
		{
			failures.Add($"FailureThreshold must be from 1 to {CircuitBreakerOptions.MAX_FAILURE_THRESHOLD_LIMIT}.");
		}

		if (options.Cooldown <= TimeSpan.Zero || options.Cooldown > _cooldownLimit)
		{
			failures.Add("Cooldown must be greater than zero and at most one hour.");
		}

		if (options.MaxTrackedDevices is < 1 or > CircuitBreakerOptions.MAX_TRACKED_DEVICES_LIMIT)
		{
			failures.Add($"MaxTrackedDevices must be from 1 to {CircuitBreakerOptions.MAX_TRACKED_DEVICES_LIMIT}.");
		}

		return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
	}
}
