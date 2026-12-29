// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.NetTiller.Protocol.NetConf.Workflow;

/// <summary>
/// Represents the outcome of <see cref="NetConfCancelCommitStepRequestV1"/>.
/// </summary>
/// <param name="Executed"><see langword="true"/> when the device carried the cancel out; <see langword="false"/> for a delivery that changed nothing.</param>
/// <seealso cref="NetConfCancelCommitStepRequestV1"/>
public sealed record NetConfCancelCommitStepResultV1(bool Executed) : BaseResult
{
	/// <summary>
	/// Gets the warnings of the device.
	/// </summary>
	/// <value>The warnings, empty when there are none.</value>
	public IReadOnlyList<NetConfStepWarningV1> Warnings { get; init; } = [];

	/// <summary>
	/// Gets whether the commit was gone before this delivery and the change is not in effect.
	/// </summary>
	/// <value><see langword="true"/> when the device refused the token and the running configuration does not hold the cancelled data.</value>
	public bool AlreadyCancelled { get; init; }

	/// <summary>
	/// Returns the sizes and the settings of the record, never its texts, which can hold device data.
	/// </summary>
	/// <returns>The description.</returns>
	public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"NetConfCancelCommitStepResultV1 {{ Executed = {Executed}, Warnings = {Warnings?.Count ?? 0} }}");
}
