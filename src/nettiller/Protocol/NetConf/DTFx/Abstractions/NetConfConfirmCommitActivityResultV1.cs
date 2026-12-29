// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.NetTiller.Protocol.NetConf.DTFx;

/// <summary>
/// Represents the outcome of <see cref="NetConfConfirmCommitActivityRequestV1"/>.
/// </summary>
/// <param name="Committed"><see langword="true"/> when the change is in effect.</param>
/// <param name="Executed"><see langword="true"/> when the device carried the request out; <see langword="false"/> for a dry run or a request that changed nothing.</param>
public sealed record NetConfConfirmCommitActivityResultV1(bool Committed, bool Executed) : BaseResult
{
	/// <summary>
	/// Gets the warnings of the change.
	/// </summary>
	/// <value>The warnings, empty when there are none.</value>
	public IReadOnlyList<NetConfActivityWarningV1> Warnings { get; init; } = [];

	/// <summary>
	/// Gets whether the commit had been confirmed before this delivery.
	/// </summary>
	/// <value><see langword="true"/> when the device refused the token and the running configuration holds the expected data.</value>
	public bool AlreadyConfirmed { get; init; }

	/// <summary>
	/// Returns the sizes and the settings of the record, never its texts, which can hold device data.
	/// </summary>
	/// <returns>The description.</returns>
	public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"NetConfConfirmCommitActivityResultV1 {{ Committed = {Committed}, Executed = {Executed}, Warnings = {Warnings?.Count ?? 0} }}");
}
