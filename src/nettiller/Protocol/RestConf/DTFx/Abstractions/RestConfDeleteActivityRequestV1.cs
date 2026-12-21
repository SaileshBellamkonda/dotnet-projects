// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf.DTFx;

/// <summary>
/// Represents a request to delete a data resource on the RESTCONF server of a device.
/// </summary>
/// <param name="Path">
/// The path of the data resource to delete, in the form of RFC 8040 section 3.5.3, already percent-encoded: for example <c>ietf-interfaces:interfaces/interface=ge-0%2F0</c>. It names a data resource, so it is not empty: a datastore cannot be
/// deleted. It holds no query, no <c>..</c> segment and no control character, and has at most 2,048 characters (256 in a segment); the activity refuses anything else with <c>[NT:Unsupported]</c> before it contacts the device.
/// </param>
/// <param name="Connection">Optional per-request override of the connection target. <see langword="null"/> to use the configured target, which is the normal case.</param>
/// <remarks>
/// <para>
/// Specification: RFC 8040 section 4.7. Deleting a resource that is gone leaves the device in the state the request asked for, so the activity is safe to deliver again; only the answer differs, because a device refuses a delete of a resource it does not hold.
/// <see cref="IgnoreMissing"/> says that this is not a failure.
/// </para>
/// <para>
/// The request is credential-free by construction: the account and every secret come from the options of the credential domain that the activities are registered for, and <see cref="Connection"/> can only redirect where the request goes
/// (see <see cref="DeviceConnectionOverrideV2"/>). The request is kept verbatim in the orchestration history, so never put a secret in <see cref="Path"/>.
/// </para>
/// </remarks>
/// <seealso cref="RestConfDeleteActivityResultV1"/>
public sealed record RestConfDeleteActivityRequestV1(string Path, DeviceConnectionOverrideV2? Connection = null) : BaseInput
{
	/// <summary>
	/// Gets the encoding that the device is asked to answer in.
	/// </summary>
	/// <value>The encoding, or <see langword="null"/> (the default) to use the one that the platform of the device states, else the preferred encoding of the credential domain.</value>
	public RestConfActivityEncoding? Encoding { get; init; }

	/// <summary>
	/// Gets the datastore to write, for a device that has several.
	/// </summary>
	/// <value>The identity of the datastore, for example <c>ietf-datastores:running</c>; <see langword="null"/> (the default) for the data resource of the root.</value>
	public string? Datastore { get; init; }

	/// <summary>
	/// Gets the entity tag that the resource must still have.
	/// </summary>
	/// <value>A strong entity tag for the <c>If-Match</c> precondition (RFC 9110 section 13.1.1), without the <c>W/</c> prefix and without control characters; <see langword="null"/> (the default) sends no precondition.</value>
	public string? IfMatch { get; init; }

	/// <summary>
	/// Gets whether a resource that does not exist counts as deleted.
	/// </summary>
	/// <value><see langword="true"/> makes the activity succeed, with <see cref="RestConfDeleteActivityResultV1.AlreadyMissing"/> set, when the device refused the delete and a read shows that the resource does not exist; defaults to <see langword="false"/>, which reports the refusal as a failure.</value>
	public bool IgnoreMissing { get; init; }

	/// <summary>
	/// Gets whether the request is only planned.
	/// </summary>
	/// <value><see langword="true"/> sends nothing and returns what would be sent in the <c>PlannedText</c> of the result, with the secrets masked; defaults to <see langword="false"/>.</value>
	public bool DryRun { get; init; }

	/// <summary>
	/// Returns the encoding and the size of the path of the request, never the path, which can hold device data.
	/// </summary>
	/// <returns>The description.</returns>
	public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"RestConfDeleteActivityRequestV1 {{ PathLength = {Path?.Length ?? 0}, Encoding = {Encoding}, IgnoreMissing = {IgnoreMissing}, DryRun = {DryRun} }}");
}
