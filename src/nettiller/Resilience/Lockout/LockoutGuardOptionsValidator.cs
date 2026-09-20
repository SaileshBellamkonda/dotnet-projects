// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Resilience.Lockout;

/// <summary>
/// Validates <see cref="LockoutGuardOptions"/>.
/// </summary>
/// <remarks>
/// <para>
/// All failures are reported together. A message names the option and its limits, never the value.
/// </para>
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection and used as the implementation of IValidateOptions<LockoutGuardOptions>, so it is not actually unused.")]
internal sealed class LockoutGuardOptionsValidator : IValidateOptions<LockoutGuardOptions>
{
	private static readonly TimeSpan _shortestCooldown = TimeSpan.FromSeconds(1);

	private static readonly TimeSpan _longestCooldown = TimeSpan.FromHours(24);

	/// <inheritdoc/>
	public ValidateOptionsResult Validate(string? name, LockoutGuardOptions options)
	{
		if (options is null)
		{
			return ValidateOptionsResult.Fail("LockoutGuardOptions instance is null.");
		}

		List<string> failures = [];

		if (options.MaxRefusals is < 1 or > LockoutGuardOptions.MAX_REFUSALS_LIMIT)
		{
			failures.Add($"MaxRefusals must be from 1 to {LockoutGuardOptions.MAX_REFUSALS_LIMIT}.");
		}

		if (options.Cooldown < _shortestCooldown || options.Cooldown > _longestCooldown)
		{
			failures.Add("Cooldown must be from one second to 24 hours.");
		}

		if (options.MaxTrackedEntries is < 1 or > LockoutGuardOptions.MAX_TRACKED_ENTRIES_LIMIT)
		{
			failures.Add($"MaxTrackedEntries must be from 1 to {LockoutGuardOptions.MAX_TRACKED_ENTRIES_LIMIT}.");
		}

		return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
	}
}
