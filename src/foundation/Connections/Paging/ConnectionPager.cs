// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;

using GoldBull.Json.JmesPath;

namespace GoldBull.Connections.Paging;

/// <summary>Reads the pages of a list through the client of a connection, so that every page keeps to what the connection permits.</summary>
/// <param name="clients">The clients of the connections.</param>
/// <param name="expressions">Reads the expressions that select the items and the next page.</param>
internal sealed class ConnectionPager(IConnectionHttpClientProvider clients, IJmesPathEngine expressions) : IConnectionPager
{
	private const int DEFAULT_PAGES = 100;
	private const int DEFAULT_ITEMS = 10_000;
	private const long DEFAULT_BYTES = 10 * 1024 * 1024;

	/// <inheritdoc />
	public async ValueTask<PagedResult> ReadAllAsync(string connectionName, string? stepName, PagedRequest request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(connectionName);
		ArgumentNullException.ThrowIfNull(request);
		Check(request);

		int maxPages = request.MaxPages ?? DEFAULT_PAGES;
		int maxItems = request.MaxItems ?? DEFAULT_ITEMS;
		long maxBytes = request.MaxTotalBytes ?? DEFAULT_BYTES;
		JmesPathExpression? itemsAt = request.ItemsExpression is { } selects ? expressions.Parse(selects) : null;
		JmesPathExpression? nextAt = request.Style is PagingStyle.Cursor or PagingStyle.NextLink ? expressions.Parse(request.NextExpression!) : null;

		HttpClient client = await clients.GetClientAsync(connectionName, stepName, cancellationToken).ConfigureAwait(false);
		Uri address = ConnectionRequestUri.Create(connectionName, client.BaseAddress!, request.Path);

		List<JsonElement> items = [];
		HashSet<string> followed = new(StringComparer.Ordinal) { address.AbsoluteUri };
		long bytes = 0;
		int pages = 0;
		long number = StartNumber(request, address);
		while (true)
		{
			using HttpRequestMessage message = new(HttpMethod.Get, address);
			AddHeaders(message, request);
			using HttpResponseMessage response = await SendAsync(client, message, connectionName, pages, cancellationToken).ConfigureAwait(false);
			int status = (int)response.StatusCode;
			byte[] body = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
			bytes += body.Length;
			if (bytes > maxBytes)
			{
				return Result(items, pages, truncated: true);
			}

			pages++;
			(List<JsonElement> found, string? next) = Read(connectionName, status, body, itemsAt, nextAt, maxItems - items.Count);
			if (found.Count > maxItems - items.Count)
			{
				items.AddRange(found.Take(maxItems - items.Count));
				return Result(items, pages, truncated: true);
			}

			items.AddRange(found);

			Uri? following = null;
			switch (request.Style)
			{
				case PagingStyle.Offset or PagingStyle.PageNumber:
					if (found.Count > 0 && !(found.Count < request.PageSize))
					{
						number += request.Style == PagingStyle.Offset ? found.Count : 1;
						following = WithParameter(connectionName, address, request.ParameterName!, number.ToString(CultureInfo.InvariantCulture));
					}

					break;

				case PagingStyle.Cursor:
					following = next is null ? null : WithParameter(connectionName, address, request.ParameterName!, next);
					break;

				case PagingStyle.LinkHeader:
					following = Resolve(connectionName, address, NextOf(response.Headers));
					break;

				default:
					following = Resolve(connectionName, address, next);
					break;
			}

			if (following is null)
			{
				return Result(items, pages, truncated: false);
			}

			if (pages >= maxPages || items.Count >= maxItems || bytes >= maxBytes)
			{
				return Result(items, pages, truncated: true);
			}

			// A service that names a page again would be read for ever
			if (!followed.Add(following.AbsoluteUri))
			{
				throw new ConnectionException(connectionName, ConnectionFailureReason.RequestRefused);
			}

			address = following;
		}
	}

	// A failure to get a page says how many came before it, whether the status check or the pipeline of the connection raised it.
	private static async Task<HttpResponseMessage> SendAsync(
		HttpClient client, HttpRequestMessage message, string connectionName, int pagesRead, CancellationToken cancellationToken)
	{
		try
		{
			HttpResponseMessage response = await client.SendAsync(message, cancellationToken).ConfigureAwait(false);
			if (response.IsSuccessStatusCode)
			{
				return response;
			}

			using (response)
			{
				ConnectionFailureReason reason = response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
					? ConnectionFailureReason.Unauthorized
					: ConnectionFailureReason.Rejected;
				throw new ConnectionException(connectionName, reason) { StatusCode = (int)response.StatusCode };
			}
		}
		catch (ConnectionException exception) when (pagesRead > 0)
		{
			throw new ConnectionException(connectionName, exception.Reason)
			{
				StatusCode = exception.StatusCode,
				SecretScheme = exception.SecretScheme,
				PagesRead = pagesRead,
			};
		}
	}

	private static PagedResult Result(List<JsonElement> items, int pages, bool truncated) => new() { Items = items, Pages = pages, Truncated = truncated };

	private static void Check(PagedRequest request)
	{
		ArgumentNullException.ThrowIfNull(request.Path, nameof(request));
		if (!Enum.IsDefined(request.Style))
		{
			throw new ArgumentException("The paging style is not known.", nameof(request));
		}

		bool needsParameter = request.Style is PagingStyle.Offset or PagingStyle.PageNumber or PagingStyle.Cursor;
		bool needsNext = request.Style is PagingStyle.Cursor or PagingStyle.NextLink;
		if ((needsParameter && string.IsNullOrEmpty(request.ParameterName)) || (needsNext && string.IsNullOrEmpty(request.NextExpression)))
		{
			throw new ArgumentException($"The paging style {request.Style} needs a parameter name or a next expression that is not there.", nameof(request));
		}

		if (request.PageSize <= 0 || request.MaxPages <= 0 || request.MaxItems <= 0 || request.MaxTotalBytes <= 0)
		{
			throw new ArgumentException("A page size and a limit of a paged request are above zero.", nameof(request));
		}
	}

	private static void AddHeaders(HttpRequestMessage message, PagedRequest request)
	{
		foreach ((string name, string value) in request.Headers)
		{
			if (!message.Headers.TryAddWithoutValidation(name, value))
			{
				throw new ArgumentException("A header of a paged request cannot be a header of a GET request.", nameof(request));
			}
		}
	}

	// The service's words can be in the message of a parser or of an expression, so neither is passed on
	// No more than one item above what may still be returned is copied, which is enough to know that the list was cut
	private static (List<JsonElement> Items, string? Next) Read(
		string connectionName, int status, byte[] body, JmesPathExpression? itemsAt, JmesPathExpression? nextAt, int remaining)
	{
		int most = remaining < int.MaxValue ? remaining + 1 : remaining;
		ReadOnlyMemory<byte> json = body;
		if (json.Span.StartsWith(Encoding.UTF8.Preamble))
		{
			json = json[Encoding.UTF8.Preamble.Length..];
		}

		if (json.IsEmpty)
		{
			return ([], null);
		}

		try
		{
			using JsonDocument document = JsonDocument.Parse(json);
			List<JsonElement> items = [];
			if (itemsAt is null)
			{
				items.AddRange(document.RootElement.ValueKind == JsonValueKind.Array
					? document.RootElement.EnumerateArray().Take(most).Select(static item => item.Clone())
					: throw new JsonException());
			}
			else if (itemsAt.Evaluate(document.RootElement) is { } selected)
			{
				items.AddRange(selected is JsonArray array
					? array.Take(most).Select(static item => JsonElement.Parse(item?.ToJsonString() ?? "null"))
					: throw new JsonException());
			}

			string? next = null;
			if (nextAt?.Evaluate(document.RootElement) is { } node)
			{
				next = node.GetValueKind() switch
				{
					JsonValueKind.String => node.GetValue<string>(),
					JsonValueKind.Number => node.ToJsonString(),
					_ => throw new JsonException(),
				};
			}

			return (items, string.IsNullOrEmpty(next) ? null : next);
		}
		catch (Exception exception) when (exception is JsonException or JmesPathException)
		{
			throw new ConnectionException(connectionName, ConnectionFailureReason.Rejected) { StatusCode = status };
		}
	}

	private static string? NextOf(HttpResponseHeaders headers) =>
		headers.NonValidated.TryGetValues("Link", out HeaderStringValues values)
			? values.Select(LinkHeader.Next).FirstOrDefault(static next => next is not null)
			: null;

	// Where a link leads is checked by the client of the connection, before anything is sent there
	private static Uri? Resolve(string connectionName, Uri page, string? link)
	{
		if (link is null)
		{
			return null;
		}

		return Uri.TryCreate(page, link, out Uri? target)
			? target
			: throw new ConnectionException(connectionName, ConnectionFailureReason.RequestRefused);
	}

	// The number that the path names is where the counting starts
	private static long StartNumber(PagedRequest request, Uri first)
	{
		if (request.Style is not (PagingStyle.Offset or PagingStyle.PageNumber))
		{
			return 0;
		}

		foreach (string pair in first.Query.TrimStart('?').Split('&'))
		{
			if (Names(pair, request.ParameterName!)
				&& long.TryParse(pair.AsSpan(pair.IndexOf('=', StringComparison.Ordinal) + 1), NumberStyles.None, CultureInfo.InvariantCulture, out long number))
			{
				return number;
			}
		}

		return request.Style == PagingStyle.Offset ? 0 : 1;
	}

	private static bool Names(string pair, string parameter)
	{
		int equals = pair.IndexOf('=', StringComparison.Ordinal);
		return Uri.UnescapeDataString(equals < 0 ? pair : pair[..equals]).Equals(parameter, StringComparison.Ordinal);
	}

	private static Uri WithParameter(string connectionName, Uri page, string parameter, string value)
	{
		IEnumerable<string> kept = page.Query.TrimStart('?')
			.Split('&', StringSplitOptions.RemoveEmptyEntries)
			.Where(pair => !Names(pair, parameter));
		string query = string.Join('&', kept.Append($"{Uri.EscapeDataString(parameter)}={Uri.EscapeDataString(value)}"));

		return Uri.TryCreate($"{page.GetLeftPart(UriPartial.Path)}?{query}", UriKind.Absolute, out Uri? next)
			? next
			: throw new ConnectionException(connectionName, ConnectionFailureReason.RequestRefused);
	}
}
