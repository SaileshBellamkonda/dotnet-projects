// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// A change of a configuration datastore. It never holds a credential; those belong to the <see cref="DeviceTarget"/> or to the credential provider.
/// </summary>
/// <remarks>
/// <para>Specification: RFC 6241 sections 7.2 and 8.</para>
/// <para>The configuration can hold secrets of the device, so the text of the record does not show it.</para>
/// </remarks>
public sealed record NetConfEditRequest
{
	/// <summary>Gets the configuration that is merged, replaced or removed: the XML that goes inside the <c>config</c> element.</summary>
	/// <value>The XML text.</value>
	public required string ConfigXml { get; init; }

	/// <summary>Gets the datastore that is edited.</summary>
	/// <value><see cref="NetConfDatastore.Candidate"/> by default. <see cref="NetConfDatastore.Startup"/> cannot be edited.</value>
	public NetConfDatastore Target { get; init; } = NetConfDatastore.Candidate;

	/// <summary>Gets what a node without an operation of its own does.</summary>
	/// <value><see cref="NetConfDefaultOperation.Merge"/> by default.</value>
	public NetConfDefaultOperation DefaultOperation { get; init; }

	/// <summary>Gets whether the device validates the edit before it applies it.</summary>
	/// <value><see langword="null"/> (the default) to send no <c>test-option</c>.</value>
	public NetConfTestOption? TestOption { get; init; }

	/// <summary>Gets what the device does when a part of the edit fails.</summary>
	/// <value><see langword="null"/> (the default) to leave the choice to the client.</value>
	public NetConfErrorOption? ErrorOption { get; init; }

	/// <summary>Gets a value indicating whether the datastore is validated before it is committed.</summary>
	/// <value><see langword="false"/> by default. It needs the <c>:validate</c> capability.</value>
	public bool Validate { get; init; }

	/// <summary>Gets a value indicating whether the running configuration is copied to the startup one after the change.</summary>
	/// <value><see langword="false"/> by default. It needs the <c>:startup</c> capability; without the copy such a device loses the change when it restarts.</value>
	public bool SaveToStartup { get; init; }

	/// <summary>Gets a value indicating whether the call is only planned.</summary>
	/// <value><see langword="true"/> sends nothing and returns the plan in <see cref="NetConfResult.PlannedText"/>.</value>
	public bool DryRun { get; init; }

	/// <summary>Gets the persist token of a confirmed commit, chosen by the caller.</summary>
	/// <value>16 to 256 ASCII letters, digits, <c>.</c>, <c>_</c>, <c>~</c> or <c>-</c>, hard to guess; <see langword="null"/> (the default) for one that the client makes. Only a confirmed commit uses it.</value>
	public string? PersistToken { get; init; }

	/// <summary>
	/// Gets whether a confirmed commit that is pending under <see cref="PersistToken"/> is continued, so that a request can be delivered again.
	/// </summary>
	/// <value><see langword="false"/> by default. It needs <see cref="PersistToken"/>, and only <see cref="INetConfClient.ApplyConfirmedAsync"/> reads it.</value>
	/// <remarks>
	/// <para>Specification: RFC 6241 sections 7.2 and 8.4.1. When the device refuses the commit, or refuses the edit because the data was already created or deleted, the client sends a follow-up commit that names the token with <c>persist-id</c>.
	/// The device accepts it only for the commit that is pending under the token, and restarts its timer; otherwise the refusal stands and nothing changes. Give one token to one change only: a continued request whose edit was refused commits no edit.</para>
	/// </remarks>
	public bool ContinuePending { get; init; }

	/// <inheritdoc/>
	public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"NetConfEditRequest {{ Target = {Target}, Length = {ConfigXml.Length}, DryRun = {DryRun} }}");
}
