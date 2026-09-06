// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Identifies a network device that an <see cref="INetTillerClient"/> operation is addressed to.
/// </summary>
/// <param name="Host">The hostname or IP address of the device.</param>
/// <param name="Port">The TCP port, or <see langword="null"/> to use <see cref="NetTillerOptions.Port"/>.</param>
/// <param name="DeviceType">The device type key (for example <c>cisco_ios</c>), or <see langword="null"/> to use <see cref="NetTillerOptions.DeviceType"/>.</param>
/// <param name="Name">An optional display name used only for diagnostics; never used as a metric tag.</param>
/// <param name="Credentials">Optional in-process credentials overriding the credential provider and <see cref="NetTillerOptions"/>. Never serialized by the workflow layer.</param>
/// <param name="DeviceKey">
/// Optional identity of the device that is stable across addresses (an inventory or CMDB key). The sessions to a device are counted under this key when it is set, so two targets that name the same
/// device by different addresses share its limit; without it the identity is the resolved <c>host:port</c>. Never used as a metric tag. At most 512 characters.
/// </param>
/// <remarks>
/// Credential precedence is <see cref="Credentials"/>, then a registered <see cref="IDeviceCredentialProvider"/>, then <see cref="NetTillerOptions"/>.
/// </remarks>
public sealed record DeviceTarget(
	string Host,
	int? Port = null,
	string? DeviceType = null,
	string? Name = null,
	DeviceCredentials? Credentials = null,
	string? DeviceKey = null)
{
	/// <summary>Gets the actor that the call is made for: the identity and the roles that the caller asserts.</summary>
	/// <value>The actor, or <see langword="null"/> to let the client look further: the ambient <see cref="ActorScope"/>, then the <see cref="IActorProvider"/> of the container, and no actor (an anonymous caller) when neither names one.</value>
	/// <remarks>
	/// The actor is asserted by the caller and not verified. It travels on the context of the call to the command policies, the approval hooks, the filters and the session, so a rule or an audit event can tell who asked. Like
	/// <see cref="Credentials"/> it is in-process data: the workflow layer never serializes it, and a product step is attributed through the <see cref="IActorProvider"/> only. It takes part in the value equality of the target (two actors are
	/// equal when they have the same identity and the same roles in the same order), and the text of the target shows the identity of the actor and not its roles.
	/// </remarks>
	public OperationActor? Actor { get; init; }

	/// <summary>Gets the key that the sessions of this device send for Enter.</summary>
	/// <value>One or two carriage returns or line feeds, or one of the names <c>CR</c>, <c>LF</c> and <c>CRLF</c> (<see cref="EnterSequenceText"/>), which is stored as the characters; <see langword="null"/> (the default) to use the settings of the domain and the driver.</value>
	/// <exception cref="ArgumentException">Thrown when the value is empty, is longer than two characters, or is not made of carriage returns and line feeds or one of the names; the message holds no part of the value.</exception>
	/// <remarks>
	/// The setting of one device, for a router that does not take a line feed for Enter. It wins over <see cref="NetTillerOptions.EnterSequences"/>, <see cref="NetTillerOptions.EnterSequence"/> and the setting of the driver, and loses to
	/// <see cref="DeviceConnectionOptions.EnterSequence"/>. Device type detection uses it too: the probe session is a generic one, which would otherwise send a line feed.
	/// </remarks>
	public string? EnterSequence
	{
		get;
		init => field = value is null ? null : EnterSequenceText.Parse(value, nameof(EnterSequence));
	}
}
