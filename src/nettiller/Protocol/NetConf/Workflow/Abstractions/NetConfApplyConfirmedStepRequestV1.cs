// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.NetTiller.Protocol.NetConf.Workflow;

/// <summary>
/// Represents a request to change the candidate datastore with a commit that the device reverts unless it is confirmed in time.
/// </summary>
/// <param name="ConfigXml">The data to apply: one or more elements in their namespaces, or a <c>config</c> element that holds them, with <c>operation</c> attributes of the base namespace where wanted. At most <see cref="NetConfStepConstants.MAX_CONFIG_LENGTH"/> characters.</param>
/// <param name="Connection">Optional per-request override of the connection target. <see langword="null"/> to use the configured target, which is the normal case. The port of a request is the NETCONF port; leave it <see langword="null"/> for 6513.</param>
/// <remarks>
/// <para>
/// Specification: RFC 6241 section 8.4. The commit uses a persist token that the step has the client make, so that another step confirms it; the token is in <see cref="NetConfApplyConfirmedStepResultV1.PersistId"/>.
/// </para>
/// <para>
/// An unconfirmed commit reverts by itself at the timeout, so a workflow that fails between steps needs no rollback step. The step never takes over a pending commit that it did not start.
/// </para>
/// <para>
/// <b>Delivering the step again is not idempotent.</b> While the first commit is pending, the <c>lock</c> of a second delivery is refused and the step fails with <c>[NT:DeviceBusy]</c>; the engine retries until the first commit reverts at its timeout, then the step applies again with a new token. The configuration flaps and the first token is lost. If the retry window is shorter than the timeout the step fails. Keep the timeout short.
/// </para>
/// <para>
/// The request is kept verbatim in the workflow history, so never put a secret in <see cref="ConfigXml"/>.
/// </para>
/// </remarks>
/// <seealso cref="NetConfApplyConfirmedStepResultV1"/>
public sealed record NetConfApplyConfirmedStepRequestV1(string ConfigXml, DeviceConnectionOverrideV2? Connection = null) : BaseInput
{
	/// <summary>
	/// Gets the datastore that is edited.
	/// </summary>
	/// <value><see cref="NetConfStepDatastore.Candidate"/>, the only datastore that a confirmed commit changes; another value is refused.</value>
	public NetConfStepDatastore Target { get; init; } = NetConfStepDatastore.Candidate;

	/// <summary>
	/// Gets the operation for the parts that carry none.
	/// </summary>
	/// <value>A <see cref="NetConfStepDefaultOperation"/>; <see cref="NetConfStepDefaultOperation.Merge"/> by default.</value>
	public NetConfStepDefaultOperation DefaultOperation { get; init; }

	/// <summary>
	/// Gets whether the candidate datastore is validated before it is committed.
	/// </summary>
	/// <value><see langword="false"/> by default. The device needs the <c>:validate</c> capability.</value>
	public bool Validate { get; init; }

	/// <summary>
	/// Gets how long the device waits for the confirmation before it reverts.
	/// </summary>
	/// <value>Seconds, at least 1 and within the limit of the protocol options; <see cref="NetConfStepConstants.DEFAULT_CONFIRM_TIMEOUT_SECONDS"/> by default.</value>
	public int ConfirmTimeoutSeconds { get; init; } = NetConfStepConstants.DEFAULT_CONFIRM_TIMEOUT_SECONDS;

	/// <summary>
	/// Gets the value with which the caller marks a request that creates data.
	/// </summary>
	/// <value>Required when <see cref="ConfigXml"/> holds <c>operation="create"</c>; it is not sent to the device and it is no secret.</value>
	public string? IdempotencyKey { get; init; }

	/// <summary>
	/// Gets whether the request is only planned.
	/// </summary>
	/// <value><see langword="true"/> sends nothing and returns what would be sent in the <c>PlannedText</c> of the result, with the secrets masked; <see langword="false"/> by default.</value>
	public bool DryRun { get; init; }

	/// <summary>
	/// Returns the sizes and the settings of the record, never its texts, which can hold device data.
	/// </summary>
	/// <returns>The description.</returns>
	public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"NetConfApplyConfirmedStepRequestV1 {{ ConfigLength = {ConfigXml?.Length ?? 0}, ConfirmTimeoutSeconds = {ConfirmTimeoutSeconds}, DryRun = {DryRun} }}");
}
