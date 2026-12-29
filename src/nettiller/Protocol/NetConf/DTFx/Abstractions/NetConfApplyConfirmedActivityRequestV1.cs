// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.NetTiller.Protocol.NetConf.DTFx;

/// <summary>
/// Represents a request to change the candidate datastore with a commit that the device reverts unless it is confirmed in time.
/// </summary>
/// <param name="ConfigXml">The data to apply: one or more elements in their namespaces, or a <c>config</c> element that holds them, with <c>operation</c> attributes of the base namespace where wanted. At most <see cref="NetConfActivityConstants.MAX_CONFIG_LENGTH"/> characters.</param>
/// <param name="Connection">Optional per-request override of the connection target. <see langword="null"/> to use the configured target, which is the normal case. The port of a request is the NETCONF port; leave it <see langword="null"/> for 6513.</param>
/// <remarks>
/// <para>
/// Specification: RFC 6241 section 8.4. The commit uses a persist token, so that another activity confirms it; the token is in <see cref="NetConfApplyConfirmedActivityResultV1.PersistId"/>. Only the candidate datastore takes a confirmed commit.
/// </para>
/// <para>
/// An unconfirmed commit reverts by itself at the timeout, so an orchestration that fails between activities needs no rollback activity. The activity never takes over a pending commit that it did not start.
/// </para>
/// <para>
/// <b>Delivering the activity again.</b> The token is derived from the orchestration execution, the activity and this request, so a second delivery uses the token of the first. While that commit is pending, the client sends a follow-up commit that names it
/// (RFC 6241 section 8.4.1): the commit goes on, its timer restarts and the result holds the same token. After a revert the activity applies the change again. A second call of the activity with an equal request in one execution is a delivery of
/// the same change. Without an execution (an activity called outside a worker) the token is random and a second delivery is refused.
/// </para>
/// <para>
/// The request is kept verbatim in the orchestration history, so never put a secret in <see cref="ConfigXml"/>.
/// </para>
/// </remarks>
/// <seealso cref="NetConfApplyConfirmedActivityResultV1"/>
public sealed record NetConfApplyConfirmedActivityRequestV1(string ConfigXml, DeviceConnectionOverrideV2? Connection = null) : BaseInput
{
	/// <summary>
	/// Gets the operation for the parts that carry none.
	/// </summary>
	/// <value>A <see cref="NetConfActivityDefaultOperation"/>; <see cref="NetConfActivityDefaultOperation.Merge"/> by default.</value>
	public NetConfActivityDefaultOperation DefaultOperation { get; init; }

	/// <summary>
	/// Gets whether the candidate datastore is validated before it is committed.
	/// </summary>
	/// <value><see langword="false"/> by default. The device needs the <c>:validate</c> capability.</value>
	public bool Validate { get; init; }

	/// <summary>
	/// Gets how long the device waits for the confirmation before it reverts.
	/// </summary>
	/// <value>Seconds, at least 1 and within the limit of the protocol options; <see cref="NetConfActivityConstants.DEFAULT_CONFIRM_TIMEOUT_SECONDS"/> by default.</value>
	public int ConfirmTimeoutSeconds { get; init; } = NetConfActivityConstants.DEFAULT_CONFIRM_TIMEOUT_SECONDS;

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
	public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"NetConfApplyConfirmedActivityRequestV1 {{ ConfigLength = {ConfigXml?.Length ?? 0}, ConfirmTimeoutSeconds = {ConfirmTimeoutSeconds}, DryRun = {DryRun} }}");
}
