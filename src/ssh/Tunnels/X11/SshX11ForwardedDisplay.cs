// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Tunnels.X11;

/// <summary>The display a server listens on for the X programs of one session.</summary>
/// <remarks>
/// <para>
/// Specification: RFC 4254 section 6.3.1.
/// </para>
/// </remarks>
public sealed class SshX11ForwardedDisplay
{
	/// <summary>Gets the name of the display, as the <c>DISPLAY</c> variable holds it.</summary>
	/// <value>Such as <c>127.0.0.1:10.0</c>.</value>
	public required string Name { get; init; }

	/// <summary>Gets the authentication protocol the client named.</summary>
	/// <value>Such as <c>MIT-MAGIC-COOKIE-1</c>.</value>
	public required string AuthenticationProtocol { get; init; }

	/// <summary>Gets the cookie the programs show.</summary>
	/// <value>
	/// The bytes of the cookie the client sent, which stands in for the one of its own display. It is a secret: it is
	/// given to the programs of the session and is not logged.
	/// </value>
	public required ReadOnlyMemory<byte> Cookie { get; init; }

	/// <summary>Gets the screen number.</summary>
	/// <value>0 for the default screen.</value>
	public required uint Screen { get; init; }
}
