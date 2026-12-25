// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;

namespace GoldBull.Ssh.Certificates.X509;

/// <summary>
/// The OCSP client used unless another is set. It posts the request over HTTP and reads a response of limited size.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 6960 appendix A.1.
/// </para>
/// </remarks>
public sealed class SshX509HttpOcspClient : ISshX509OcspClient
{
	private const int MAXIMUM_RESPONSE_LENGTH = 65536;

	private readonly HttpClient _client;

	/// <summary>Initializes a new instance of the <see cref="SshX509HttpOcspClient"/> class.</summary>
	/// <param name="client">The HTTP client, which the caller keeps and disposes.</param>
	public SshX509HttpOcspClient(HttpClient client)
	{
		ArgumentNullException.ThrowIfNull(client);
		_client = client;
	}

	/// <inheritdoc />
	/// <exception cref="ArgumentException">Thrown when the responder's address is not an HTTP or HTTPS one.</exception>
	/// <exception cref="HttpRequestException">Thrown when no response of at most 65536 bytes comes back.</exception>
	public async ValueTask<ReadOnlyMemory<byte>> QueryAsync(Uri responder, ReadOnlyMemory<byte> request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(responder);

		if (!responder.IsAbsoluteUri || (responder.Scheme != Uri.UriSchemeHttp && responder.Scheme != Uri.UriSchemeHttps))
		{
			throw new ArgumentException("The responder is not reached over HTTP.", nameof(responder));
		}

		using ReadOnlyMemoryContent body = new(request);
		body.Headers.ContentType = new MediaTypeHeaderValue("application/ocsp-request");
		using HttpRequestMessage message = new(HttpMethod.Post, responder) { Content = body };
		using HttpResponseMessage response = await _client
			.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
			.ConfigureAwait(false);
		response.EnsureSuccessStatusCode();

		Stream content = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable disposal = content.ConfigureAwait(false);
		byte[] buffer = new byte[MAXIMUM_RESPONSE_LENGTH + 1];
		int length = await content.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);

		return length <= MAXIMUM_RESPONSE_LENGTH
			? buffer.AsMemory(0, length)
			: throw new HttpRequestException("The OCSP response is larger than the limit.");
	}
}
