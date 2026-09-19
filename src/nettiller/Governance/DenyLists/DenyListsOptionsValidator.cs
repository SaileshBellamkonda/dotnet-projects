// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.DenyLists;

/// <summary>
/// Validates <see cref="DenyListsOptions"/>.
/// </summary>
/// <remarks>
/// <para>
/// All failures are reported together. A message names the option and its limits, never the value.
/// </para>
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection and used as the implementation of IValidateOptions<DenyListsOptions>, so it is not actually unused.")]
internal sealed class DenyListsOptionsValidator : IValidateOptions<DenyListsOptions>
{
	/// <inheritdoc/>
	public ValidateOptionsResult Validate(string? name, DenyListsOptions options)
	{
		if (options is null)
		{
			return ValidateOptionsResult.Fail("DenyListsOptions instance is null.");
		}

		List<string> failures = [];

		if (options.MaxPatternLength is < 1 or > DenyListsOptions.LIMIT)
		{
			failures.Add($"MaxPatternLength must be from 1 to {DenyListsOptions.LIMIT}.");
		}

		if (options.MaxPatternsPerList is < 1 or > DenyListsOptions.LIMIT)
		{
			failures.Add($"MaxPatternsPerList must be from 1 to {DenyListsOptions.LIMIT}.");
		}

		return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
	}
}
