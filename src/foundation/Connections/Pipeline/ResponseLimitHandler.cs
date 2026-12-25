// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Http.Headers;

using GoldBull.Http;

namespace GoldBull.Connections.Pipeline;

/// <summary>Takes a response into memory up to the limit of its connection or of the request, and stops reading one that is larger.</summary>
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

		// A request can lower the limit of the connection and never raise it
		int limit = request.Options.TryGetValue(ConnectionRequestOptions.MaxResponseBytes, out long own) ? (int)Math.Clamp(own, 0, maxBytes) : maxBytes;
		int status = (int)response.StatusCode;
		try
		{
			if (request.Options.TryGetValue(ConnectionRequestOptions.Streaming, out bool streaming) && streaming)
			{
				await LimitWhileReadAsync(response, limit, status, cancellationToken).ConfigureAwait(false);
			}
			else
			{
				await response.Content.LoadIntoBufferAsync(limit, cancellationToken).ConfigureAwait(false);
			}

			return response;
		}
		catch (HttpRequestException exception) when (exception.HttpRequestError == HttpRequestError.ConfigurationLimitExceeded)
		{
			response.Dispose();
			throw TooLarge(status);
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

	private async Task LimitWhileReadAsync(HttpResponseMessage response, int limit, int status, CancellationToken cancellationToken)
	{
		HttpContent content = response.Content;
		if (content.Headers.ContentLength > limit)
		{
			throw TooLarge(status);
		}

		Stream body = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
		StreamContent limited = new(new LimitedStream(body, limit, () => TooLarge(status)));
		foreach (KeyValuePair<string, HeaderStringValues> header in content.Headers.NonValidated)
		{
			_ = limited.Headers.TryAddWithoutValidation(header.Key, header.Value);
		}

		response.Content = limited;
	}

	private ConnectionException TooLarge(int status) => new(connectionName, ConnectionFailureReason.ResponseTooLarge) { StatusCode = status };
}
