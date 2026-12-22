// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Ssh.Carriers.CallHome;

/// <summary>
/// Where the connections of servers that call home arrive.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 8071 section 3.1.
/// </para>
/// </remarks>
public interface ISshCallHomeCarrierListener : IAsyncDisposable
{
	/// <summary>Gets the address that is listened on.</summary>
	/// <value><see langword="null"/> when the listener has none.</value>
	EndPoint? LocalEndPoint { get; }

	/// <summary>Waits for the next connection.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the carrier, which the caller owns.</returns>
	/// <exception cref="ObjectDisposedException">Thrown when the listener is disposed.</exception>
	ValueTask<ISshCarrier> AcceptAsync(CancellationToken cancellationToken = default);
}
