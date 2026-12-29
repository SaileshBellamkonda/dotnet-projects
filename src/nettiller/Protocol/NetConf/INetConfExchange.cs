// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>The seam between the rpc layer of a session and its framing: one request goes out and one message comes back. A recording can stand in for a device behind it.</summary>
internal interface INetConfExchange
{
	/// <summary>Sends a request and returns the message that follows it.</summary>
	/// <param name="request">The <c>rpc</c> element.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the message, not yet checked against the request.</returns>
	Task<byte[]> SendAsync(ReadOnlyMemory<byte> request, CancellationToken cancellationToken = default);
}
