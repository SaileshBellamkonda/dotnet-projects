// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf.DTFx;

/// <summary>
/// Represents a request to create or replace a data resource on the RESTCONF server of a device.
/// </summary>
/// <param name="Path">
/// The path of the data resource to create or replace, in the form of RFC 8040 section 3.5.3, already percent-encoded: for example <c>ietf-interfaces:interfaces/interface=ge-0%2F0</c>. It holds no query, no <c>..</c> segment and no control character, and has at most 2,048 characters
/// (256 in a segment); the activity refuses anything else with <c>[NT:Unsupported]</c> before it contacts the device.
/// </param>
/// <param name="Body">The data to send, as text in the encoding of <see cref="Encoding"/>: a JSON object or an XML element in the namespace of its YANG module. At most <see cref="RestConfActivityConstants.MAX_BODY_LENGTH"/> characters.</param>
/// <param name="Connection">Optional per-request override of the connection target. <see langword="null"/> to use the configured target, which is the normal case.</param>
/// <remarks>
/// <para>
/// Specification: RFC 8040 section 4.5. A <c>PUT</c> that replaces a resource the device already holds gives the resource the content of <see cref="Body"/>, so sending the same request again leaves the device in the same state: the activity is safe to deliver again.
/// </para>
/// <para>
/// The request is credential-free by construction: the account and every secret come from the options of the credential domain that the activities are registered for, and <see cref="Connection"/> can only redirect where the request goes
/// (see <see cref="DeviceConnectionOverrideV2"/>). <see cref="Body"/> and <see cref="Path"/> are kept verbatim in the orchestration history, so never put a secret in either. The body must be a well-formed document of its encoding, without a document
/// type declaration, within the limit; the activity refuses anything else with <c>[NT:Unsupported]</c> and sends nothing.
/// </para>
/// </remarks>
/// <seealso cref="RestConfPutActivityResultV1"/>
public sealed record RestConfPutActivityRequestV1(string Path, string Body, DeviceConnectionOverrideV2? Connection = null) : BaseInput
{
	/// <summary>
	/// Gets the encoding of <see cref="Body"/>, which is also the encoding that the device is asked to answer in.
	/// </summary>
	/// <value>A <see cref="RestConfActivityEncoding"/> value; defaults to <see cref="RestConfActivityEncoding.Json"/>.</value>
	public RestConfActivityEncoding Encoding { get; init; } = RestConfActivityEncoding.Json;

	/// <summary>
	/// Gets the datastore to write, for a device that has several.
	/// </summary>
	/// <value>The identity of the datastore, for example <c>ietf-datastores:running</c>; <see langword="null"/> (the default) for the data resource of the root.</value>
	public string? Datastore { get; init; }

	/// <summary>
	/// Gets the entity tag that the resource must still have.
	/// </summary>
	/// <value>A strong entity tag for the <c>If-Match</c> precondition (RFC 9110 section 13.1.1), without the <c>W/</c> prefix and without control characters; <see langword="null"/> (the default) sends no precondition. A device whose resource changed refuses the request.</value>
	public string? IfMatch { get; init; }

	/// <summary>
	/// Gets whether the request is only planned.
	/// </summary>
	/// <value><see langword="true"/> sends nothing and returns what would be sent in the <c>PlannedText</c> of the result, with the secrets masked; defaults to <see langword="false"/>.</value>
	public bool DryRun { get; init; }

	/// <summary>
	/// Returns the encoding and the sizes of the request, never its path or its body, which can hold device data.
	/// </summary>
	/// <returns>The description.</returns>
	public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"RestConfPutActivityRequestV1 {{ PathLength = {Path?.Length ?? 0}, BodyLength = {Body?.Length ?? 0}, Encoding = {Encoding}, DryRun = {DryRun} }}");
}
