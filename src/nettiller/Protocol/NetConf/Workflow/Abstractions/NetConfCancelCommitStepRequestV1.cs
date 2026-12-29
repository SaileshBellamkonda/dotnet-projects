// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.NetTiller.Protocol.NetConf.Workflow;

/// <summary>
/// Represents a request to cancel a pending confirmed commit, so that the device reverts at once instead of at the confirm timeout.
/// </summary>
/// <param name="PersistId">The token that the confirmed commit returned: 16 to 256 ASCII letters, digits, dots, underscores, tildes or hyphens. It names one pending commit and ends with it, and the workflow history holds it.</param>
/// <param name="Connection">Optional per-request override of the connection target. <see langword="null"/> to use the configured target, which is the normal case. The port of a request is the NETCONF port; leave it <see langword="null"/> for 6513.</param>
/// <remarks>
/// <para>
/// Specification: RFC 6241 section 8.4.4.1. A workflow that reads the change back and does not find it calls this step.
/// </para>
/// <para>
/// <b>Delivering the step again.</b> A commit that was cancelled, or that the device reverted at its timeout, no longer has the token, so the device refuses a second delivery (<c>[NT:ConfigRejected]</c>). RFC 6241 has no way to ask what became of a token, and a confirmed commit is refused in the same way. With <see cref="CancelledConfigXml"/> the step reads the running configuration after that refusal and succeeds with <see cref="NetConfCancelCommitStepResultV1.AlreadyCancelled"/> when the data is not there. When the data is there, or cannot be proven by reading, the refusal stands. Without it the refusal stands too, and the caller reads the configuration to learn which one is in effect.
/// </para>
/// </remarks>
/// <seealso cref="NetConfCancelCommitStepResultV1"/>
public sealed record NetConfCancelCommitStepRequestV1(string PersistId, DeviceConnectionOverrideV2? Connection = null) : BaseInput
{
	/// <summary>
	/// Gets the configuration that the confirmed commit applied, which the cancel takes away again.
	/// </summary>
	/// <value>The same text as the <c>ConfigXml</c> of the confirmed commit, or <see langword="null"/> (the default).</value>
	/// <remarks>Only a change that the device returns as it was written can be proven: one that uses <c>delete</c>, <c>remove</c> or <c>replace</c> cannot.</remarks>
	public string? CancelledConfigXml { get; init; }

	/// <summary>
	/// Returns the sizes and the settings of the record, never its texts, which can hold device data or the persist token.
	/// </summary>
	/// <returns>The description.</returns>
	public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"NetConfCancelCommitStepRequestV1 {{ PersistIdLength = {PersistId?.Length ?? 0}, CancelledConfigLength = {CancelledConfigXml?.Length ?? 0} }}");
}
