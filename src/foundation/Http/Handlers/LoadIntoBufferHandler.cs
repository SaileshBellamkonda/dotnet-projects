// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Http.Handlers;

/// <summary>
/// HTTP message handler that ensures request content is fully loaded into buffer memory before transmission.
/// </summary>
/// <remarks>
/// <para>
/// Buffers <see cref="HttpContent"/> to prevent stream disposal issues and enable content reuse for retry logic and diagnostics.
/// Stateless and safe for concurrent use. Compatible with <see cref="IHttpClientFactory"/> pipelines.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// services.AddHttpClient(&quot;ApiClient&quot;)
///     .AddHttpMessageHandler&lt;LoadIntoBufferHandler&gt;();
/// </code>
/// </example>
/// <seealso cref="DelegatingHandler"/>
/// <seealso cref="HttpContent.LoadIntoBufferAsync()"/>
/// <seealso cref="IHttpClientFactory"/>
public sealed class LoadIntoBufferHandler : DelegatingHandler
{
	/// <inheritdoc/>
	/// <remarks>
	/// <para>
	/// The synchronous path blocks the calling thread on <see cref="SendAsync"/>, and sends the request on through the asynchronous
	/// path of the inner handler. It exists only because <see cref="HttpClient.Send(HttpRequestMessage)"/> needs it:
	/// <see cref="HttpContent"/> has no public synchronous way to load itself into a buffer. Prefer the asynchronous send.
	/// </para>
	/// </remarks>
	protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken)
		=> SendAsync(request, cancellationToken).GetAwaiter().GetResult();

	/// <summary>
	/// Asynchronously sends an HTTP request after loading the request content into buffer memory.
	/// </summary>
	/// <param name="request">The <see cref="HttpRequestMessage"/> to send.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns the <see cref="HttpResponseMessage"/> from the server.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// <para>
	/// Buffers request content to enable retry logic, logging, and diagnostics scenarios by fully loading
	/// the content into memory before transmission.
	/// </para>
	/// </remarks>
	protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		// Validate that the request is not null
		ArgumentNullException.ThrowIfNull(request);

		// If the request has content, load it fully into buffer memory using LoadIntoBufferAsync
		if (request.Content is not null)
		{
			await request.Content.LoadIntoBufferAsync(cancellationToken).ConfigureAwait(false);
		}

		// Call the base handler to send the request through the pipeline
		return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
	}
}
