// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using System.Text.Json;

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// Reads every page of a JSON collection of an inventory server, or fails: a listing is never short without saying so.
/// </summary>
/// <remarks>
/// <para>
/// <b>A page</b> is a JSON object with a <c>results</c> array, and a <c>next</c> member that is absent, <see langword="null"/> or the link of the next page, with a query.
/// </para>
/// <para>
/// <b>Where the credential goes.</b> Every request goes to <see cref="InventoryRestOptions.BaseAddress"/> with the path of the caller. Of a <c>next</c> link
/// and of what the caller gives for the next page only a query is used. A redirect is a failure and is not followed, and so is an answer whose request left
/// the origin of the base address. The options are read when the reader is made; a later change to them has no effect. The reader's own connections use the
/// proxy of the system.
/// </para>
/// <para>
/// <b>Retries.</b> An answer of 429, 502, 503 or 504 is asked for again, at most <see cref="InventoryRestOptions.MaxRetries"/> times, after the time of its
/// <c>Retry-After</c> header and never more than <see cref="InventoryRestOptions.MaxRetryDelay"/>. Every wait and time limit uses the clock of the reader.
/// </para>
/// <para>
/// <b>Limits.</b> Each answer, the answers of one listing together and the number of items are limited. A time limit and a cancellation end the listing also when a supplied handler, its stream or
/// the credential provider does not observe the token it is given; an answer that arrives later is released.
/// </para>
/// <para>
/// <b>Failures.</b> An answer of 401 or 403, and only those, throws <see cref="InventoryAuthenticationException"/>. Any other status that is not a success,
/// and a connection that fails, throws <see cref="HttpRequestException"/>, with <see cref="HttpRequestException.StatusCode"/> when there was an answer. An
/// answer that is not a page, a passed size or entry limit and a page without items that names another page throw <see cref="InvalidDataException"/>. A passed
/// time limit throws <see cref="TimeoutException"/>. A cancelled call throws <see cref="OperationCanceledException"/>. The message of every one of them is
/// fixed text, and none carries an inner exception or text that holds the credential, the address, the path or anything the server sent.
/// </para>
/// </remarks>
public sealed partial class InventoryRestReader : IDisposable
{
	private static readonly TimeSpan _connectionLifetime = TimeSpan.FromMinutes(5);

	// The longest time that a timer takes.
	private static readonly TimeSpan _longestDuration = TimeSpan.FromMilliseconds(uint.MaxValue - 1);

	private readonly Uri _baseAddress;

	private readonly Func<CancellationToken, ValueTask<string>> _authorization;

	private readonly HttpClient _client;

	private readonly TimeProvider _time;

	private readonly int _maxResponseBytes;

	private readonly int _maxEntries;

	private readonly long _maxListingBytes;

	private readonly int _maxRetries;

	private readonly TimeSpan _requestTimeout;

	private readonly TimeSpan _listTimeout;

	private readonly TimeSpan _maxRetryDelay;

	private bool _disposed;

	/// <summary>Initializes a new instance of the <see cref="InventoryRestReader"/> class.</summary>
	/// <param name="options">The server, the credential and the limits.</param>
	/// <param name="handler">
	/// What sends the requests, or <see langword="null"/> for a connection of the reader's own. A supplied handler must not follow redirects, because it would
	/// send the credential along. The reader does not dispose a supplied handler.
	/// </param>
	/// <param name="timeProvider">The clock of the waits and time limits, or <see langword="null"/> for the system clock.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// Thrown when there is no base address or no credential provider, or the base address is not absolute or not <c>https</c> (<c>http</c> with
	/// <see cref="InventoryRestOptions.AllowInsecureHttp"/>) or holds a user name, a query or a fragment. The message does not quote the address.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when a limit of <paramref name="options"/> is out of range.</exception>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The client disposes the handler that the reader made.")]
	public InventoryRestReader(InventoryRestOptions options, HttpMessageHandler? handler = null, TimeProvider? timeProvider = null)
	{
		ArgumentNullException.ThrowIfNull(options);
		_baseAddress = CheckBaseAddress(options.BaseAddress, options.AllowInsecureHttp);
		_authorization = options.AuthorizationProvider ?? throw new ArgumentException("InventoryRestOptions.AuthorizationProvider is required.", nameof(options));

		ArgumentOutOfRangeException.ThrowIfLessThan(options.MaxResponseBytes, 1, nameof(options));
		ArgumentOutOfRangeException.ThrowIfLessThan(options.MaxEntries, 1, nameof(options));
		ArgumentOutOfRangeException.ThrowIfNegative(options.MaxRetries, nameof(options));
		ArgumentOutOfRangeException.ThrowIfLessThan(options.MaxListingBytes, 1, nameof(options));
		CheckDuration(options.RequestTimeout, TimeSpan.FromTicks(1), nameof(options));
		CheckDuration(options.ListTimeout, TimeSpan.FromTicks(1), nameof(options));
		CheckDuration(options.MaxRetryDelay, TimeSpan.Zero, nameof(options));

		_maxResponseBytes = options.MaxResponseBytes;
		_maxEntries = options.MaxEntries;
		_maxListingBytes = options.MaxListingBytes;
		_maxRetries = options.MaxRetries;
		_requestTimeout = options.RequestTimeout;
		_listTimeout = options.ListTimeout;
		_maxRetryDelay = options.MaxRetryDelay;
		_time = timeProvider ?? TimeProvider.System;

		// The reader's time limits run on its own clock, so the one of the client is off.
		_client = new HttpClient(handler ?? CreateHandler(), disposeHandler: handler is null) { Timeout = Timeout.InfiniteTimeSpan };
	}

	/// <summary>Reads every page of a collection.</summary>
	/// <param name="relativePath">The path of the first page below the base address, with its query and without a leading slash.</param>
	/// <param name="nextQuery">
	/// Gives, for each page, the query of the next one, which takes the place of the query of <paramref name="relativePath"/>, or <see langword="null"/> when
	/// this page is the last. A leading question mark is allowed.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the items of all pages in order. They stay usable for as long as the caller keeps them.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="relativePath"/> or <paramref name="nextQuery"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown, before any request, when <paramref name="relativePath"/> is blank, starts with a slash or names a server of its own.</exception>
	/// <exception cref="InventoryAuthenticationException">Thrown when the server refuses the credential.</exception>
	/// <exception cref="HttpRequestException">Thrown when a request fails otherwise.</exception>
	/// <exception cref="InvalidDataException">Thrown when an answer is not a page, names a next page by a link without a query, or a limit is passed.</exception>
	/// <exception cref="TimeoutException">Thrown when a request or the listing takes too long.</exception>
	public async Task<IReadOnlyList<JsonElement>> ReadAllAsync(string relativePath, Func<InventoryRestPage, string?> nextQuery, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(relativePath);
		ArgumentNullException.ThrowIfNull(nextQuery);
		Uri endpoint = EndpointOf(relativePath);
		ObjectDisposedException.ThrowIf(_disposed, this);
		cancellationToken.ThrowIfCancellationRequested();

		using CancellationTokenSource listLimit = new(_listTimeout, _time);
		using CancellationTokenSource listing = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, listLimit.Token);

		List<JsonElement> items = [];
		long received = 0;
		Uri address = endpoint;
		while (true)
		{
			ReadOnlyMemory<byte> body = await GetAsync(address, listing.Token, cancellationToken).ConfigureAwait(false);

			// The items are kept, and few of them can be as large as the answers that bring them.
			received += body.Length;
			if (received > _maxListingBytes)
			{
				throw new InvalidDataException("The answers of the inventory server are together larger than the source takes.");
			}

			InventoryRestPage page = ReadPage(body, _maxEntries - items.Count);
			ThrowIfEnded(listing.Token, cancellationToken);
			items.AddRange(page.Items);
			string? query = nextQuery(page);
			if (query is null)
			{
				return items;
			}

			// Without items the entry limit would never end such a listing.
			if (page.Items.Count == 0)
			{
				throw new InvalidDataException("The inventory server answered with an empty page that names another one.");
			}

			address = WithQuery(endpoint, query);
		}
	}

	/// <summary>Releases the connections of the reader.</summary>
	public void Dispose()
	{
		_disposed = true;
		_client.Dispose();
	}

	/// <summary>Makes the handler of the reader's own connections.</summary>
	internal static SocketsHttpHandler CreateHandler() => new()
	{
		AllowAutoRedirect = false,
		UseCookies = false,
		PooledConnectionLifetime = _connectionLifetime,
	};

	private static Uri CheckBaseAddress(Uri? address, bool allowInsecureHttp)
	{
		if (address is not { IsAbsoluteUri: true }
			|| !(address.Scheme == Uri.UriSchemeHttps || (allowInsecureHttp && address.Scheme == Uri.UriSchemeHttp))
			|| address.UserInfo.Length > 0
			|| address.Query.Length > 0
			|| address.Fragment.Length > 0)
		{
			throw new ArgumentException(
				"InventoryRestOptions.BaseAddress must be an absolute https address (http only with AllowInsecureHttp) without a user name, a query or a fragment.",
				nameof(address));
		}

		// Paths are appended to the whole address, so it ends in a slash.
		return address.AbsolutePath.EndsWith('/') ? address : new Uri(address.AbsoluteUri + "/");
	}

	private static void CheckDuration(TimeSpan value, TimeSpan least, string parameter)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(value, least, parameter);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(value, _longestDuration, parameter);
	}

	// The query takes the place of the one of the endpoint. Nothing in it can change the server or the path.
	private static Uri WithQuery(Uri endpoint, string query)
	{
		string rest = query.StartsWith('?') ? query[1..] : query;
		string path = endpoint.GetLeftPart(UriPartial.Path);

		return !rest.Contains('#', StringComparison.Ordinal) && !rest.Any(char.IsControl)
			&& Uri.TryCreate(rest.Length == 0 ? path : path + "?" + rest, UriKind.Absolute, out Uri? address)
			? address
			: throw new InvalidDataException("The query of the next page of the inventory server cannot be used.");
	}

	// Reads one page. The room is the number of entries that the listing can still take.
	internal static InventoryRestPage ReadPage(ReadOnlyMemory<byte> body, int room)
	{
		if (body.Span.StartsWith(Encoding.UTF8.Preamble))
		{
			body = body[Encoding.UTF8.Preamble.Length..];
		}

		try
		{
			using JsonDocument document = JsonDocument.Parse(body);
			JsonElement parsed = document.RootElement;
			if (parsed.ValueKind != JsonValueKind.Object || !parsed.TryGetProperty("results", out JsonElement listed) || listed.ValueKind != JsonValueKind.Array)
			{
				throw NotAPage();
			}

			// Before anything of the page is copied or kept, because that is what costs memory.
			if (listed.GetArrayLength() > room)
			{
				throw new InvalidDataException("The inventory server lists more entries than the source takes.");
			}

			JsonElement root = parsed.Clone();
			string? nextQuery = null;
			if (root.TryGetProperty("next", out JsonElement next) && next.ValueKind != JsonValueKind.Null)
			{
				string link = next.ValueKind == JsonValueKind.String ? next.GetString()! : throw NotAPage();
				int fragment = link.IndexOf('#', StringComparison.Ordinal);
				link = fragment < 0 ? link : link[..fragment];
				int question = link.IndexOf('?', StringComparison.Ordinal);
				// Only the query is used, so a link without one would ask for the first page again.
				nextQuery = question >= 0 && question < link.Length - 1
					? link[(question + 1)..]
					: throw new InvalidDataException("The inventory server names a next page without a query, so it cannot be asked for.");
			}

			// Each item is copied on its own: an element of the copy of the page would keep the whole page for as long as the item is kept.
			return new InventoryRestPage(root, [.. listed.EnumerateArray().Select(static item => item.Clone())], nextQuery);
		}
		catch (Exception exception) when (exception is JsonException or InvalidOperationException)
		{
			// Their messages quote what the server sent.
			throw NotAPage();
		}
	}

	private static InvalidDataException NotAPage() => new("The answer of the inventory server is not a page of a collection.");

	// The address of the first page, which has to lie below the base address.
	private Uri EndpointOf(string relativePath)
	{
		int end = relativePath.AsSpan().IndexOfAny('/', '?');
		bool namesScheme = relativePath.AsSpan(0, end < 0 ? relativePath.Length : end).Contains(':');

		return !string.IsNullOrWhiteSpace(relativePath) && relativePath[0] is not ('/' or '\\') && !namesScheme
			&& Uri.TryCreate(_baseAddress, relativePath, out Uri? endpoint)
			&& endpoint.AbsoluteUri.StartsWith(_baseAddress.AbsoluteUri, StringComparison.Ordinal)
			? endpoint
			: throw new ArgumentException("The path of a listing must be relative to the base address and stay below it.", nameof(relativePath));
	}
}
