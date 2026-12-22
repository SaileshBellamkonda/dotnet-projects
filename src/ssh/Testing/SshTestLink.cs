// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Testing;

/// <summary>An in-memory connection: a client end and a server end that no socket is behind.</summary>
/// <remarks>
/// <para>
/// Each direction is an ordered and complete byte stream, unless the test says otherwise.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshTestLink : IAsyncDisposable
{
	/// <summary>Initializes a new instance of the <see cref="SshTestLink"/> class.</summary>
	/// <param name="options">How the connection treats the bytes; <see langword="null"/> for the defaults.</param>
	public SshTestLink(SshTestLinkOptions? options = null) => throw new NotImplementedException();

	/// <summary>Gets the client's end.</summary>
	/// <value>The carrier a client transport runs over.</value>
#pragma warning disable CA1065 // Unimplemented, like every member here.
	public ISshCarrier Client => throw new NotImplementedException();

	/// <summary>Gets the server's end.</summary>
	/// <value>The carrier a server transport runs over.</value>
	public ISshCarrier Server => throw new NotImplementedException();
#pragma warning restore CA1065

	/// <summary>Gets what was delivered so far.</summary>
	/// <value>The pieces in the order the readers got them.</value>
	public IReadOnlyList<SshTestDelivery> Deliveries { get; } = [];

	/// <summary>Inverts the bits of one byte that is still to be sent.</summary>
	/// <param name="direction">The direction.</param>
	/// <param name="offset">How many bytes are sent from now on before the one that changes.</param>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="offset"/> is negative.</exception>
	public void ChangeByte(SshTestDirection direction, long offset) => throw new NotImplementedException();

	/// <summary>Stops delivering in one direction. What is sent stays undelivered.</summary>
	/// <param name="direction">The direction.</param>
	public void Stall(SshTestDirection direction) => throw new NotImplementedException();

	/// <summary>Closes both ends; pending reads and writes fail.</summary>
	/// <returns>A <see cref="ValueTask"/> that represents the asynchronous operation.</returns>
#pragma warning disable CA1065 // Unimplemented, like every member here.
	public ValueTask DisposeAsync() => throw new NotImplementedException();
#pragma warning restore CA1065
}
