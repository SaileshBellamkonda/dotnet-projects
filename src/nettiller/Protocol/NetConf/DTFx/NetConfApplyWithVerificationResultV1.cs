// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.NetTiller.Protocol.NetConf.DTFx;

/// <summary>
/// Represents the result of the <c>NetConf/ApplyWithVerification</c> orchestration.
/// </summary>
/// <param name="Outcome">How it ended.</param>
/// <param name="Code">The closed code of the failure of the apply, the read-back or the confirmation, or <see langword="null"/> when none of them failed.</param>
/// <param name="CancelCode">The closed code of the failure of the cancel, or <see langword="null"/>.</param>
public sealed record NetConfApplyWithVerificationResultV1(NetConfApplyWithVerificationOutcome Outcome, string? Code = null, string? CancelCode = null) : BaseResult
{
	/// <summary>
	/// Returns a string that describes the result.
	/// </summary>
	/// <returns>The description.</returns>
	public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"NetConfApplyWithVerificationResultV1 {{ Outcome = {Outcome}, Code = {Code}, CancelCode = {CancelCode} }}");
}
