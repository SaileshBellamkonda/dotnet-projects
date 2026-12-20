// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// The connection of an endpoint lease: the exchange with one device and the path of its RESTCONF root resource (RFC 8040 section 3.1).
/// </summary>
/// <param name="exchange">The exchange, which the connection disposes.</param>
/// <param name="origin">The scheme, host and port of the device.</param>
/// <param name="rootPath">The path of the root resource.</param>
internal sealed class RestConfConnection(IRestConfExchange exchange, string origin, string rootPath) : IAsyncDisposable
{
	/// <summary>Gets the path of the root resource.</summary>
	/// <value>The <see cref="RestConfOptions.RootPath"/> of the domain.</value>
	internal string RootPath => rootPath;

	/// <summary>Sends a request to the device.</summary>
	/// <param name="method">The method.</param>
	/// <param name="resource">The path of the resource from the root of the server, percent-encoded, with the query when there is one.</param>
	/// <param name="headers">The headers.</param>
	/// <param name="body">The body, or empty.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the answer, whatever its status.</returns>
	/// <inheritdoc cref="IRestConfExchange.SendAsync" path="/exception"/>
	internal Task<RestConfMessage> SendAsync(HttpMethod method, string resource, IReadOnlyDictionary<string, string> headers, ReadOnlyMemory<byte> body, CancellationToken cancellationToken) =>
		exchange.SendAsync(new() { Method = method, Address = new Uri(origin + resource), Headers = headers, Body = body }, cancellationToken);

	/// <inheritdoc/>
	public ValueTask DisposeAsync()
	{
		exchange.Dispose();
		return ValueTask.CompletedTask;
	}
}
