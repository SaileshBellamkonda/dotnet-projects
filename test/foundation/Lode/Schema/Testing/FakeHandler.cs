// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Http.Headers;
using System.Text;

namespace GoldBull.Lode.Schema.Testing;

/// <summary>
/// Answers requests from a function and keeps what was asked, without a connection.
/// </summary>
/// <param name="answer">Gives the response of a request.</param>
internal sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
{
	/// <summary>The media type of a schema.</summary>
	public const string LODE = "application/vnd.goldbull.lode";

	/// <summary>Gets the addresses that were asked, in order.</summary>
	/// <value>The requests.</value>
	public List<string> Asked { get; } = [];

	/// <summary>Gets the conditions of the requests, in order.</summary>
	/// <value>The <c>If-None-Match</c> header of each, or an empty string.</value>
	public List<string> Conditions { get; } = [];

	/// <summary>Makes a response that carries a document.</summary>
	/// <param name="body">The text.</param>
	/// <param name="mediaType">The media type, or null for none.</param>
	/// <returns>The response.</returns>
	public static HttpResponseMessage Ok(string body = "type T: {a: int}", string? mediaType = LODE)
		=> Response(new ByteArrayContent(Encoding.UTF8.GetBytes(body)), mediaType);

	/// <summary>Makes a successful response around content.</summary>
	/// <param name="content">The content.</param>
	/// <param name="mediaType">The media type, or null for none.</param>
	/// <returns>The response.</returns>
	public static HttpResponseMessage Response(HttpContent content, string? mediaType = LODE)
	{
		content.Headers.ContentType = mediaType is null ? null : new MediaTypeHeaderValue(mediaType);
		return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
	}

	/// <summary>Makes a redirect.</summary>
	/// <param name="target">Where to.</param>
	/// <returns>The response.</returns>
	public static HttpResponseMessage Redirect(string target)
	{
		HttpResponseMessage response = new(HttpStatusCode.Redirect);
		response.Headers.Location = new Uri(target, UriKind.RelativeOrAbsolute);
		return response;
	}

	/// <summary>Gets or sets what every answer waits for.</summary>
	/// <value>A task, or null to answer at once.</value>
	public Task? Gate { get; set; }

	/// <inheritdoc/>
	protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		lock (Asked)
		{
			Asked.Add(request.RequestUri?.AbsoluteUri ?? string.Empty);
			Conditions.Add(request.Headers.IfNoneMatch.ToString());
		}

		if (Gate is { } gate)
		{
			await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
		}

		return answer(request);
	}
}
