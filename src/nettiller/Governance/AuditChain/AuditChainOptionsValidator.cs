// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.AuditChain;

/// <summary>
/// Validates <see cref="AuditChainOptions"/>.
/// </summary>
/// <remarks>
/// <para>
/// A message names the option and its limits, never the value.
/// </para>
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection and used as the implementation of IValidateOptions<AuditChainOptions>, so it is not actually unused.")]
internal sealed class AuditChainOptionsValidator : IValidateOptions<AuditChainOptions>
{
	/// <inheritdoc/>
	public ValidateOptionsResult Validate(string? name, AuditChainOptions options)
	{
		if (options is null)
		{
			return ValidateOptionsResult.Fail("AuditChainOptions instance is null.");
		}

		return options.MaxPendingRecords is < 1 or > AuditChainOptions.LIMIT
			? ValidateOptionsResult.Fail($"MaxPendingRecords must be from 1 to {AuditChainOptions.LIMIT}.")
			: ValidateOptionsResult.Success;
	}
}
