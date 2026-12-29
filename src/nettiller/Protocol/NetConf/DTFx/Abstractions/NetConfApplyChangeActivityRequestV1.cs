// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.NetTiller.Protocol.NetConf.DTFx;

/// <summary>
/// Represents a request to change a datastore of a device as one transaction: lock, edit, validate when asked, commit and unlock.
/// </summary>
/// <param name="ConfigXml">The data to apply: one or more elements in their namespaces, or a <c>config</c> element that holds them, with <c>operation</c> attributes of the base namespace where wanted. At most <see cref="NetConfActivityConstants.MAX_CONFIG_LENGTH"/> characters.</param>
/// <param name="Connection">Optional per-request override of the connection target. <see langword="null"/> to use the configured target, which is the normal case. The port of a request is the NETCONF port; leave it <see langword="null"/> for 6513.</param>
/// <remarks>
/// <para>
/// Specification: RFC 6241 sections 7.2, 7.5 and 8. The whole transaction runs in one session, because a lock does not outlive the session that holds it.
/// </para>
/// <para>
/// The configuration must be well-formed, without a document type declaration, within the limit; the activity refuses anything else with <c>[NT:Unsupported]</c> before it contacts the device. The request is kept verbatim in the orchestration history, so never put a secret in <see cref="ConfigXml"/>.
/// </para>
/// <para>
/// <b>Delivering the activity again.</b> A merge, a replace and a remove leave the device in the same state when they run again. A <c>delete</c> of data that is gone is refused (<c>[NT:ConfigRejected]</c>, RFC 6241 section 7.2): use <c>remove</c> where a repeat must succeed. A <c>create</c> of data that exists is refused too, so a request that holds one must carry <see cref="IdempotencyKey"/>. The activity then reads the running configuration first and returns <see cref="NetConfApplyChangeActivityResultV1.AlreadyApplied"/> without an edit when it holds what the request creates. That check is narrow: an element under <c>create</c> must be equal to what the device returns, a request that also deletes, removes or replaces is never skipped, and neither is one that saves to startup.
/// </para>
/// <para>
/// A lock that another session holds is <c>[NT:DeviceBusy]</c>, which a retry policy retries.
/// </para>
/// </remarks>
/// <seealso cref="NetConfApplyChangeActivityResultV1"/>
public sealed record NetConfApplyChangeActivityRequestV1(string ConfigXml, DeviceConnectionOverrideV2? Connection = null) : BaseInput
{
	/// <summary>
	/// Gets the datastore that is edited.
	/// </summary>
	/// <value><see cref="NetConfActivityDatastore.Candidate"/> (the default) or <see cref="NetConfActivityDatastore.Running"/>.</value>
	public NetConfActivityDatastore Target { get; init; } = NetConfActivityDatastore.Candidate;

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
	/// Gets whether the running configuration is copied to startup after the change.
	/// </summary>
	/// <value><see langword="false"/> by default. The device needs the <c>:startup</c> capability.</value>
	public bool SaveToStartup { get; init; }

	/// <summary>
	/// Gets the value with which the caller marks a request that creates data, so that a second delivery can be recognized.
	/// </summary>
	/// <value>Required when <see cref="ConfigXml"/> holds <c>operation="create"</c>; at most <see cref="NetConfActivityConstants.MAX_IDEMPOTENCY_KEY_LENGTH"/> characters. It is not sent to the device and it is no secret.</value>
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
	public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"NetConfApplyChangeActivityRequestV1 {{ ConfigLength = {ConfigXml?.Length ?? 0}, Target = {Target}, DryRun = {DryRun} }}");
}
