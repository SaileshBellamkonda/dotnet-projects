// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.Http;

namespace GoldBull.Connections.Pipeline;

/// <summary>Takes a response into memory up to the limit of its connection, and stops reading one that is larger.</summary>
/// <param name="connectionName">The name of the connection.</param>
/// <param name="maxBytes">The most bytes of a response body.</param>
internal sealed class ResponseLimitHandler(string connectionName, int maxBytes) : DelegatingHandler
{
	/// <inheritdoc />
	protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		HttpResponseMessage response;
		try
		{
			response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
		}
		catch (OutboundAddressBlockedException)
		{
			throw new ConnectionException(connectionName, ConnectionFailureReason.AddressBlocked);
		}

		// These name the length of a body that they do not carry
		if (request.Method == HttpMethod.Head || response.StatusCode == HttpStatusCode.NotModified)
		{
			return response;
		}

		try
		{
			await response.Content.LoadIntoBufferAsync(maxBytes, cancellationToken).ConfigureAwait(false);
			return response;
		}
		catch (HttpRequestException exception) when (exception.HttpRequestError == HttpRequestError.ConfigurationLimitExceeded)
		{
			int status = (int)response.StatusCode;
			response.Dispose();
			throw new ConnectionException(connectionName, ConnectionFailureReason.ResponseTooLarge) { StatusCode = status };
		}
		catch
		{
			response.Dispose();
			throw;
		}
	}

	/// <inheritdoc />
	protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken) =>
		throw new NotSupportedException("The client of a connection sends asynchronously only.");
}
