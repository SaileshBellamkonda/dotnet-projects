// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Ssh.Testing;

/// <summary>
/// Joins a client and a server of the libraries in memory: the client connects through it and the server listens on it.
/// </summary>
/// <remarks>
/// <para>
/// An application under test registers the network as the client's carrier connector and as the server's listener.
/// The address a client asks for is not looked at.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshTestNetwork : ISshCarrierConnector, ISshServerListenerFactory, IAsyncDisposable
{
	/// <summary>Initializes a new instance of the <see cref="SshTestNetwork"/> class.</summary>
	/// <param name="options">How each connection treats the bytes; <see langword="null"/> for the defaults.</param>
	public SshTestNetwork(SshTestLinkOptions? options = null) => throw new NotImplementedException();

	/// <summary>Gets the connections made so far.</summary>
	/// <value>In the order they were made.</value>
	public IReadOnlyList<SshTestLink> Links { get; } = [];

	/// <inheritdoc />
	public ValueTask<ISshCarrier> ConnectAsync(EndPoint target, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <inheritdoc />
	public ValueTask<ISshServerListener> ListenAsync(CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <summary>Closes every connection made.</summary>
	/// <returns>A <see cref="ValueTask"/> that represents the asynchronous operation.</returns>
#pragma warning disable CA1065 // Unimplemented, like every member here.
	public ValueTask DisposeAsync() => throw new NotImplementedException();
#pragma warning restore CA1065
}
