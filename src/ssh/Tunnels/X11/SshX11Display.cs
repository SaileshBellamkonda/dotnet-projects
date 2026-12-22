// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable CA1065 // The stub has no behaviour yet, so its properties throw.

namespace GoldBull.Ssh.Tunnels.X11;

/// <summary>
/// An X display named as in the <c>DISPLAY</c> variable, with its <c>MIT-MAGIC-COOKIE-1</c> secret.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4254 section 6.3.
/// </para>
/// </remarks>
public sealed class SshX11Display : ISshX11Display
{
	/// <summary>Initializes a new instance of the <see cref="SshX11Display"/> class.</summary>
	/// <param name="display">The name of the display, such as <c>:0</c> or <c>localhost:10.1</c>.</param>
	/// <param name="cookie">The secret of the display.</param>
	/// <exception cref="ArgumentException">Thrown when the name cannot be read or the secret is empty.</exception>
	public SshX11Display(string display, ReadOnlyMemory<byte> cookie) => throw new NotImplementedException();

	/// <inheritdoc/>
	public string AuthenticationProtocol => throw new NotImplementedException();

	/// <inheritdoc/>
	public ReadOnlyMemory<byte> Cookie => throw new NotImplementedException();

	/// <inheritdoc/>
	public int Screen => throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask<ISshDuplex> ConnectAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();
}
