// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Tunnels.X11;

/// <summary>
/// The local X display that programs on the server are connected to.
/// </summary>
/// <remarks>
/// <para>
/// The <see cref="Cookie"/> never leaves this computer. The server is given a random value of the same length, and the
/// client puts the real value in its place in what a program sends to the display.
/// </para>
/// <para>
/// The client connects only for a program that has shown the substitute value, and then sends the <see cref="Cookie"/> to
/// whatever answered. An implementation makes sure of who that is.
/// </para>
/// <para>
/// Specification: RFC 4254 section 6.3.
/// </para>
/// </remarks>
public interface ISshX11Display
{
	/// <summary>Gets the name of the authentication protocol of the display.</summary>
	/// <value>Such as <c>MIT-MAGIC-COOKIE-1</c>.</value>
	string AuthenticationProtocol { get; }

	/// <summary>Gets the secret that the display asks for.</summary>
	/// <value>The bytes of it, not their hexadecimal text.</value>
	ReadOnlyMemory<byte> Cookie { get; }

	/// <summary>Gets the screen number that is sent with the request.</summary>
	/// <value>0 for the default screen.</value>
	int Screen { get; }

	/// <summary>Opens a connection to the display.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the connection, which the caller owns.</returns>
	ValueTask<ISshDuplex> ConnectAsync(CancellationToken cancellationToken = default);
}
