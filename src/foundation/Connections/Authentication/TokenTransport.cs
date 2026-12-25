// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Connections.Pipeline;
using GoldBull.Http;

namespace GoldBull.Connections.Authentication;

/// <summary>Sends a token request with the network settings of a connection.</summary>
/// <param name="network">The guard and the proxy of the connection.</param>
/// <param name="hidden">Whether the address of the token endpoint is a secret, which keeps it out of traces and metrics.</param>
/// <remarks>
/// <para>
/// Each request gets a guarded handler of its own and is read whole before the handler goes. So this object holds nothing to release, and a token
/// request that runs on after its caller gave up loses nothing it needs. Tokens are requested seldom, so the connection that is not reused costs little.
/// </para>
/// </remarks>
internal sealed class TokenTransport(OutboundAddressGuardOptions network, bool hidden) : HttpMessageHandler
{
	// A token answer is small; more than this is not one
	private const int MAX_RESPONSE_BYTES = 1024 * 1024;

	/// <inheritdoc />
	protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		using HttpMessageHandler guarded = OutboundAddressGuard.CreateHandler(network);
		if (hidden)
		{
			HiddenTelemetry.Apply(guarded, address: true);
		}

		using HttpMessageInvoker transport = new(guarded);
		HttpResponseMessage response = await transport.SendAsync(request, cancellationToken).ConfigureAwait(false);
		try
		{
			await response.Content.LoadIntoBufferAsync(MAX_RESPONSE_BYTES, cancellationToken).ConfigureAwait(false);
			return response;
		}
		catch
		{
			response.Dispose();
			throw;
		}
	}
}
