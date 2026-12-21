// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using GoldBull.NetTiller.Protocol.RestConf.Loopback;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;

namespace GoldBull.NetTiller.Protocol.RestConf.Kestrel;

/// <summary>
/// Puts the loopback device behind HTTP: what Kestrel receives is handed to it, and its answer is written back.
/// </summary>
/// <param name="server">The device.</param>
/// <param name="presented">Told the thumbprint of the client certificate of a request that has one.</param>
/// <param name="headers">Told the names of the headers of each request.</param>
internal sealed class RestConfKestrelApp(RestConfLoopbackServer server, Action<string?> presented, Action<string[]> headers) : IDisposable
{
	// One handler for each connection, so that the device records which requests shared one.
	private readonly ConcurrentDictionary<string, HttpMessageInvoker> _connections = new(StringComparer.Ordinal);

	/// <summary>Answers every request in place of the device, as a hostile service would; null leaves it to the device.</summary>
	public Func<HttpContext, Task>? Respond { get; set; }

	public async Task HandleAsync(HttpContext context)
	{
		if (context.Connection.ClientCertificate is { } certificate)
		{
			presented(certificate.Thumbprint);
		}

		headers([.. context.Request.Headers.Keys]);
		try
		{
			if (Respond is { } respond)
			{
				await respond(context).ConfigureAwait(false);
				return;
			}

			using HttpRequestMessage request = await ReadAsync(context).ConfigureAwait(false);
			HttpMessageInvoker device = _connections.GetOrAdd(context.Connection.Id, _ => new(server.CreateHandler()));
			using HttpResponseMessage response = await device.SendAsync(request, context.RequestAborted).ConfigureAwait(false);
			await WriteAsync(context, response).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException)
		{
			// A fault of the device: the connection ends without an answer, or in the middle of one.
			context.Abort();
		}
	}

	public void Dispose()
	{
		foreach (HttpMessageInvoker device in _connections.Values)
		{
			device.Dispose();
		}
	}

	private static async Task<HttpRequestMessage> ReadAsync(HttpContext context)
	{
		MemoryStream body = new();
		await context.Request.Body.CopyToAsync(body, context.RequestAborted).ConfigureAwait(false);

		// The target as it was sent: the decoded path would lose what a key encodes.
		string target = context.Features.GetRequiredFeature<IHttpRequestFeature>().RawTarget;
		HttpRequestMessage request = new(new HttpMethod(context.Request.Method), new Uri($"https://{context.Request.Host.Value}{target}"));
		if (body.Length > 0 || context.Request.ContentType is not null)
		{
			request.Content = new ByteArrayContent(body.ToArray());
		}

		foreach ((string name, Microsoft.Extensions.Primitives.StringValues values) in context.Request.Headers)
		{
			if (!request.Headers.TryAddWithoutValidation(name, (IEnumerable<string?>)values))
			{
				_ = request.Content?.Headers.TryAddWithoutValidation(name, (IEnumerable<string?>)values);
			}
		}

		return request;
	}

	private static async Task WriteAsync(HttpContext context, HttpResponseMessage response)
	{
		context.Response.StatusCode = (int)response.StatusCode;
		foreach ((string name, IEnumerable<string> values) in response.Headers.Concat(response.Content.Headers))
		{
			if (!name.Equals("Content-Length", StringComparison.OrdinalIgnoreCase))
			{
				context.Response.Headers.Append(name, values.ToArray());
			}
		}

		// A streamed body goes without a length, so that one that stops half way is not taken for a whole one.
		if (response.Content is ByteArrayContent && response.Content.Headers.ContentLength is > 0 and long length)
		{
			context.Response.ContentLength = length;
		}

		// The head leaves before a slow body is ready.
		await context.Response.Body.FlushAsync(context.RequestAborted).ConfigureAwait(false);
		await response.Content.CopyToAsync(context.Response.Body, context.RequestAborted).ConfigureAwait(false);
	}
}
