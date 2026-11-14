// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The address, host key and login of an SSH server a scenario runs against: an in-process server or a container.
/// </summary>
/// <param name="Host">The host to connect to.</param>
/// <param name="Port">The port to connect to.</param>
/// <param name="FingerprintSha256">The fingerprint of the host key the server presents, unpadded base64 SHA-256.</param>
/// <param name="User">The user that can log in.</param>
/// <param name="Password">The password of the user.</param>
internal sealed record SshScenarioEndpoint(string Host, int Port, string FingerprintSha256, string User, string Password)
{
	/// <summary>Gets the pin key of this endpoint.</summary>
	/// <value>The <c>host:port</c> form.</value>
	internal string PinKey => HostKeyPins.EndpointKey(Host, Port);

	/// <summary>Describes an in-process server.</summary>
	/// <param name="server">The server.</param>
	/// <returns>The endpoint, with the default user.</returns>
	internal static SshScenarioEndpoint For(CarrierServer server) =>
		new(CarrierServer.HOST, server.Port, server.FingerprintSha256, CarrierServerOptions.DEFAULT_USER, CarrierServerOptions.DEFAULT_PASSWORD);

	/// <summary>Creates options that pin this endpoint strictly.</summary>
	/// <returns>The options.</returns>
	internal SshOptions Pinned() => SshHarness.Pinned(Host, Port, FingerprintSha256);

	/// <summary>Creates a request for a password login to this endpoint.</summary>
	/// <param name="password">The password; <see langword="null"/> to use the endpoint's.</param>
	/// <param name="privateKey">A private key, or <see langword="null"/> for none.</param>
	/// <param name="passphrase">The passphrase of the key, or <see langword="null"/>.</param>
	/// <param name="withPassword">Whether the request carries a password at all.</param>
	/// <returns>The request.</returns>
	internal DeviceTransportRequest Request(string? password = null, string? privateKey = null, string? passphrase = null, bool withPassword = true) =>
		SshHarness.Request(Host, Port, User, withPassword ? password ?? Password : null, privateKey, passphrase);
}
