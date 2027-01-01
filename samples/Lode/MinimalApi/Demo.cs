// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;

namespace GoldBull.Lode.Sample.MinimalApi;

/// <summary>
/// Sends good and bad requests to the running server and prints what comes back.
/// </summary>
internal static class Demo
{
	private const string LODE = "application/vnd.goldbull.lode";

	private const string JSON = "application/json";

	/// <summary>Runs the requests of the demonstration.</summary>
	/// <param name="address">The address that the server listens on.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that represents the operation.</returns>
	public static async Task RunAsync(string address, CancellationToken cancellationToken = default)
	{
		using HttpClient client = new() { BaseAddress = new Uri(address) };

		await SendAsync(client, HttpMethod.Get, "/books/1", LODE, cancellationToken: cancellationToken).ConfigureAwait(false);
		await SendAsync(client, HttpMethod.Get, "/books/1", JSON, cancellationToken: cancellationToken).ConfigureAwait(false);
		await SendAsync(client, HttpMethod.Post, "/books", LODE, LODE, "id: 2; title: \"Emma\"; published: 1815-12-23; tags: [\"fiction\"]", cancellationToken).ConfigureAwait(false);
		await SendAsync(client, HttpMethod.Post, "/books", JSON, JSON, """{"id":3,"title":"Kim","published":"1901-10-01","tags":[]}""", cancellationToken).ConfigureAwait(false);

		// Errors: a value of the wrong kind, broken JSON, an unknown media type, a taken identifier, a missing book and an Accept header that allows nothing.
		await SendAsync(client, HttpMethod.Post, "/books", LODE, LODE, "id: \"four\"; title: \"Ulysses\"; published: 1922-02-02; tags: []", cancellationToken).ConfigureAwait(false);
		await SendAsync(client, HttpMethod.Post, "/books", JSON, JSON, "{\"id\":4,", cancellationToken).ConfigureAwait(false);
		await SendAsync(client, HttpMethod.Post, "/books", LODE, "text/plain", "id: 4", cancellationToken).ConfigureAwait(false);
		await SendAsync(client, HttpMethod.Post, "/books", JSON, JSON, """{"id":1,"title":"Dune","published":"1965-08-01","tags":[]}""", cancellationToken).ConfigureAwait(false);
		await SendAsync(client, HttpMethod.Get, "/books/99", JSON, cancellationToken: cancellationToken).ConfigureAwait(false);
		await SendAsync(client, HttpMethod.Get, "/books/1", "text/plain", cancellationToken: cancellationToken).ConfigureAwait(false);
	}

	private static async Task SendAsync(HttpClient client, HttpMethod method, string path, string accept, string? contentType = null, string? body = null, CancellationToken cancellationToken = default)
	{
		using HttpRequestMessage request = new(method, path);
		request.Headers.Accept.ParseAdd(accept);
		if (body is not null && contentType is not null)
		{
			request.Content = new StringContent(body);
			request.Content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
		}

		Console.WriteLine($"> {method} {path}  Accept: {accept}{(contentType is null ? string.Empty : "  Content-Type: " + contentType)}");
		if (body is not null)
		{
			Console.WriteLine(body);
		}

		using HttpResponseMessage response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
		string answer = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
		Console.WriteLine($"< {(int)response.StatusCode} {response.Content.Headers.ContentType?.MediaType}");
		Console.WriteLine(answer.TrimEnd());
		Console.WriteLine();
	}
}
