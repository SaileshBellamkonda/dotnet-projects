// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf.DTFx;

/// <summary>
/// Represents a request to read a data resource, or the datastore itself, from the RESTCONF server of a device.
/// </summary>
/// <param name="Path">
/// The path of the data resource below the root of the server, for example <c>ietf-interfaces:interfaces/interface=ge-0%2F0</c>; empty (the default) is the datastore itself. The text has the form of RFC 8040 section 3.5.3 and is already
/// percent-encoded. It holds no query, no <c>..</c> segment and no control character, and has at most 2,048 characters (256 in a segment); the activity refuses anything else with <c>[NT:Unsupported]</c> before it contacts the device.
/// </param>
/// <param name="Connection">Optional per-request override of the connection target. <see langword="null"/> to use the configured target, which is the normal case.</param>
/// <remarks>
/// <para>
/// Specification: RFC 8040 section 4.3. The activity only reads, so it is safe to deliver again. The request is credential-free by construction: the account and every secret come from the options of the credential domain that the activities are registered for, and <see cref="Connection"/> can only redirect where the request goes
/// (see <see cref="DeviceConnectionOverrideV2"/>). The request is kept verbatim in the orchestration history, so never put a secret in <see cref="Path"/>.
/// </para>
/// </remarks>
/// <seealso cref="RestConfGetActivityResultV1"/>
public sealed record RestConfGetActivityRequestV1(string Path = "", DeviceConnectionOverrideV2? Connection = null) : BaseInput
{
	/// <summary>
	/// Gets the encoding of the exchange.
	/// </summary>
	/// <value>The encoding to ask the device for, or <see langword="null"/> (the default) to use the one that the platform of the device states, else the preferred encoding of the credential domain.</value>
	public RestConfActivityEncoding? Encoding { get; init; }

	/// <summary>
	/// Gets the datastore to read, for a device that has several.
	/// </summary>
	/// <value>The identity of the datastore, for example <c>ietf-datastores:operational</c>; <see langword="null"/> (the default) for the data resource of the root.</value>
	public string? Datastore { get; init; }

	/// <summary>
	/// Returns the encoding and the size of the path of the request, never the path, which can hold device data.
	/// </summary>
	/// <returns>The description.</returns>
	public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"RestConfGetActivityRequestV1 {{ PathLength = {Path?.Length ?? 0}, Encoding = {Encoding} }}");
}
