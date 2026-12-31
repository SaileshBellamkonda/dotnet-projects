// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.IO.Compression;
using System.Net;

namespace GoldBull.Lode.Http;

/// <summary>
/// A message handler that records the requests and answers with what a test makes.
/// </summary>
internal sealed class FakeHandler(Func<HttpResponseMessage> answer) : HttpMessageHandler
{
	/// <summary>Gets the requests that were sent through this handler.</summary>
	/// <value>The address, content type, body and Accept header of each request.</value>
	public List<(Uri? Uri, string? ContentType, string Body, string Accept)> Requests { get; } = [];

	/// <inheritdoc/>
	protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		string body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
		Requests.Add((request.RequestUri, request.Content?.Headers.ContentType?.ToString(), body, request.Headers.Accept.ToString()));
		return answer();
	}

	/// <summary>Makes a client that sends through this handler.</summary>
	/// <returns>A client with a base address.</returns>
	public HttpClient Client()
		=> new(this) { BaseAddress = new Uri("https://api.example/") };

	/// <summary>Makes a response with a text body.</summary>
	/// <param name="body">The text of the body.</param>
	/// <param name="contentType">The content type of the response.</param>
	/// <param name="status">The status of the response.</param>
	/// <returns>The response.</returns>
	public static HttpResponseMessage Answer(string body, string contentType = "application/vnd.goldbull.lode", HttpStatusCode status = HttpStatusCode.OK)
		=> Answer(new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(body))), contentType, status);

	/// <summary>Makes a response around a body.</summary>
	/// <param name="content">The body.</param>
	/// <param name="contentType">The content type of the response.</param>
	/// <param name="status">The status of the response.</param>
	/// <returns>The response.</returns>
	public static HttpResponseMessage Answer(HttpContent content, string contentType = "application/vnd.goldbull.lode", HttpStatusCode status = HttpStatusCode.OK)
	{
		content.Headers.TryAddWithoutValidation("Content-Type", contentType);
		return new HttpResponseMessage(status) { Content = content };
	}

	/// <summary>Makes a body that decompresses while it is read.</summary>
	/// <param name="text">The text that the body holds compressed.</param>
	/// <returns>The content over the decompressing stream.</returns>
	public static StreamContent Gzipped(string text)
	{
		MemoryStream compressed = new();
		using (GZipStream zip = new(compressed, CompressionLevel.Fastest, leaveOpen: true))
		{
			zip.Write(Encoding.UTF8.GetBytes(text));
		}

		compressed.Position = 0;
		return new StreamContent(new GZipStream(compressed, CompressionMode.Decompress));
	}
}
