// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;
using System.Net.Sockets;

namespace GoldBull.Lode.Schema;

/// <summary>
/// Loads schemas from <c>https</c> addresses of allowed hosts.
/// </summary>
/// <remarks>
/// <para>
/// A host is looked up and its addresses are checked before the request, and again when the connection is opened, which
/// goes to an address that was checked. No proxy, cookie or credential is used. A redirect is followed only within the
/// same scheme, host and port. A response is cached as its <c>Cache-Control</c> and <c>ETag</c> say. One instance serves
/// any number of requests at the same time, and those for one address that come together ask once. An entry of the list
/// is a host name or an IP address, without a port.
/// </para>
/// </remarks>
public sealed partial class HttpSchemaResolver : ILodeSchemaResolver, IDisposable
{
	private const int MAX_REDIRECTS = 4;
	private const string MEDIA_TYPE = "application/vnd.goldbull.lode";

	private readonly SchemaCache _cache = new();
	private readonly Lock _gate = new();
	private readonly Dictionary<(string Key, int MaxBytes), Flight> _flights = [];
	private readonly HashSet<string> _names = new(StringComparer.OrdinalIgnoreCase);
	private readonly HashSet<IPAddress> _addresses = [];
	private readonly bool _loopbackHttp;
	private readonly Func<string, CancellationToken, ValueTask<IPAddress[]>> _lookup;
	private readonly Func<IPEndPoint, CancellationToken, ValueTask<Stream>> _open;
	private readonly HttpMessageInvoker _invoker;

	/// <summary>Initializes a resolver.</summary>
	/// <param name="options">The policy, which is copied.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when an allowed host is not a host name or an IP address alone.</exception>
	public HttpSchemaResolver(HttpSchemaResolverOptions options)
		: this(options, null, null)
	{
	}

	internal HttpSchemaResolver(
		HttpSchemaResolverOptions options,
		HttpMessageHandler? handler,
		Func<IPEndPoint, CancellationToken, ValueTask<Stream>>? open)
	{
		ArgumentNullException.ThrowIfNull(options);
		foreach (string host in options.AllowedHosts)
		{
			if (!TryAllow(host))
			{
				throw new ArgumentException("An allowed host is a host name or an IP address alone.", nameof(options));
			}
		}

		_loopbackHttp = options.AllowLoopbackHttp;
		_lookup = options.ResolveHost ?? (static async (host, token) => await Dns.GetHostAddressesAsync(host, token).ConfigureAwait(false));
		_open = open ?? OpenSocketAsync;
#pragma warning disable CA2000 // The invoker disposes the handler.
		_invoker = new HttpMessageInvoker(handler ?? CreateHandler(), disposeHandler: true);
#pragma warning restore CA2000
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="reference"/> is <see langword="null"/>.</exception>
	public async ValueTask<LodeSchemaResolveResult> ResolveAsync(
		string reference,
		string? documentSource,
		int maxBytes,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(reference);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);
		if (!TryLocate(reference, documentSource, out Uri? address))
		{
			return LodeSchemaResolveResult.NotFound;
		}

		if (address is null || !IsAllowed(address))
		{
			return LodeSchemaResolveResult.Blocked;
		}

		string key = address.GetLeftPart(UriPartial.Query);
		CachedSchema? cached = _cache.Find(key);
		if (cached is not null && cached.FreshUntil > TimeProvider.System.GetUtcNow())
		{
			return Answer(cached.Content, key, maxBytes);
		}

		return await JoinAsync(address, key, maxBytes, cancellationToken).ConfigureAwait(false);
	}

	// The callers of one address that come together wait for one request.
	private async Task<LodeSchemaResolveResult> JoinAsync(Uri address, string key, int maxBytes, CancellationToken cancellationToken)
	{
		Flight? flight;
		lock (_gate)
		{
			if (!_flights.TryGetValue((key, maxBytes), out flight))
			{
				Flight started = new();
				flight = started;
				_flights.Add((key, maxBytes), started);
				started.Answer = Task.Run(() => RequestAsync(started, address, key, maxBytes, started.Token), CancellationToken.None);
			}

			flight.Waiting++;
		}

		try
		{
			return await flight.Answer.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			lock (_gate)
			{
				if (--flight.Waiting == 0)
				{
					Land(flight, (key, maxBytes));
					flight.Cancel();
				}
			}
		}
	}

	private void Land(Flight flight, (string Key, int MaxBytes) id)
	{
		lock (_gate)
		{
			if (_flights.TryGetValue(id, out Flight? current) && ReferenceEquals(current, flight))
			{
				_flights.Remove(id);
			}
		}
	}

	private async Task<LodeSchemaResolveResult> RequestAsync(Flight flight, Uri address, string key, int maxBytes, CancellationToken cancellationToken)
	{
		try
		{
			if (LiteralOf(address) is null)
			{
				IPAddress[] found = await _lookup(address.IdnHost, cancellationToken).ConfigureAwait(false);
				if (found.Length == 0)
				{
					return LodeSchemaResolveResult.NotFound;
				}

				if (!Array.TrueForAll(found, candidate => Permits(candidate, address.Scheme == Uri.UriSchemeHttp)))
				{
					return LodeSchemaResolveResult.Blocked;
				}
			}

			return await FetchAsync(address, key, _cache.Find(key), maxBytes, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is HttpRequestException or IOException or SocketException or ArgumentException)
		{
			return IsBlocked(exception) ? LodeSchemaResolveResult.Blocked : LodeSchemaResolveResult.NotFound;
		}
		finally
		{
			// Whoever comes from here on asks again, or finds what was kept.
			Land(flight, (key, maxBytes));
		}
	}

	/// <inheritdoc/>
	public void Dispose()
		=> _invoker.Dispose();

	private static bool IsBlocked(Exception? exception)
	{
		for (; exception is not null; exception = exception.InnerException)
		{
			if (exception is BlockedAddressException)
			{
				return true;
			}
		}

		return false;
	}

	private static LodeSchemaResolveResult Answer(byte[] content, string source, int maxBytes)
		=> content.Length > maxBytes ? LodeSchemaResolveResult.TooLarge : LodeSchemaResolveResult.Loaded(content, source);

	// False for a relative reference without a base; a null address for one that is no address.
	private static bool TryLocate(string reference, string? documentSource, out Uri? address)
	{
		int colon = reference.IndexOf(':', StringComparison.Ordinal);
		int slash = reference.IndexOf('/', StringComparison.Ordinal);
		if (colon > 0 && (slash < 0 || colon < slash))
		{
			Uri.TryCreate(reference, UriKind.Absolute, out address);
			return true;
		}

		address = null;
		if (!Uri.TryCreate(documentSource, UriKind.Absolute, out Uri? location)
			|| (location.Scheme != Uri.UriSchemeHttps && location.Scheme != Uri.UriSchemeHttp))
		{
			return false;
		}

		Uri.TryCreate(location, reference, out address);
		return true;
	}

	private static IPAddress? LiteralOf(Uri address)
		=> address.HostNameType is UriHostNameType.IPv4 or UriHostNameType.IPv6 && IPAddress.TryParse(address.IdnHost, out IPAddress? literal)
			? AddressPolicy.Normalize(literal)
			: null;

	// An entry is a name or an address alone: with a port, path or user it would allow less than it seems to say.
	private bool TryAllow(string entry)
	{
		bool bracketed = entry.StartsWith('[');
		if (bracketed || entry.EndsWith(']'))
		{
			if (bracketed && entry.EndsWith(']') && IPAddress.TryParse(entry[1..^1], out IPAddress? inner)
				&& inner.AddressFamily == AddressFamily.InterNetworkV6 && !entry[1..^1].Contains(']', StringComparison.Ordinal))
			{
				_addresses.Add(AddressPolicy.Normalize(inner));
				return true;
			}
		}
		else if (IPAddress.TryParse(entry, out IPAddress? address))
		{
			_addresses.Add(AddressPolicy.Normalize(address));
			return true;
		}
		else if (Uri.CheckHostName(entry) == UriHostNameType.Dns && Uri.TryCreate("https://" + entry, UriKind.Absolute, out Uri? named))
		{
			_names.Add(named.IdnHost);
			return true;
		}

		return false;
	}

	private bool IsAllowed(Uri address)
	{
		bool plain = address.Scheme == Uri.UriSchemeHttp;
		if ((address.Scheme != Uri.UriSchemeHttps && !(plain && _loopbackHttp)) || address.UserInfo.Length > 0)
		{
			return false;
		}

		return LiteralOf(address) is { } literal
			? _addresses.Contains(literal) && Permits(literal, plain)
			: _names.Contains(address.IdnHost);
	}

	// An address that is not public has to be on the list itself; plain http reaches nothing but a listed loopback one.
	private bool Permits(IPAddress address, bool plain)
	{
		IPAddress normal = AddressPolicy.Normalize(address);
		return plain
			? _loopbackHttp && IPAddress.IsLoopback(normal) && _addresses.Contains(normal)
			: AddressPolicy.IsPublic(normal) || _addresses.Contains(normal);
	}

	private async ValueTask<LodeSchemaResolveResult> FetchAsync(Uri address, string key, CachedSchema? cached, int maxBytes, CancellationToken cancellationToken)
	{
		Uri current = address;
		for (int hop = 0; hop <= MAX_REDIRECTS; hop++)
		{
			using HttpRequestMessage request = new(HttpMethod.Get, current);
			request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(MEDIA_TYPE));
			if (hop == 0 && cached?.ETag is { } condition)
			{
				request.Headers.IfNoneMatch.Add(condition);
			}

			using HttpResponseMessage response = await _invoker.SendAsync(request, cancellationToken).ConfigureAwait(false);
			if (response.StatusCode is HttpStatusCode.MovedPermanently or HttpStatusCode.Found or HttpStatusCode.SeeOther
				or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect)
			{
				if (response.Headers.Location is not { } location || !Uri.TryCreate(current, location, out Uri? next))
				{
					return LodeSchemaResolveResult.NotFound;
				}

				if (next.Scheme != current.Scheme || next.Authority != current.Authority || next.UserInfo.Length > 0)
				{
					return LodeSchemaResolveResult.Blocked;
				}

				current = next;
				continue;
			}

			if (response.StatusCode == HttpStatusCode.NotModified && hop == 0 && cached is not null)
			{
				Keep(key, cached.Content, response, cached.ETag);
				return Answer(cached.Content, key, maxBytes);
			}

			if (response.StatusCode != HttpStatusCode.OK || !IsLode(response.Content.Headers.ContentType?.MediaType))
			{
				return LodeSchemaResolveResult.NotFound;
			}

			byte[]? content = await ReadAsync(response.Content, maxBytes, cancellationToken).ConfigureAwait(false);
			if (content is null)
			{
				return LodeSchemaResolveResult.TooLarge;
			}

			// Only what was not redirected is kept, so that a kept response always is that of its own address.
			if (hop == 0)
			{
				Keep(key, content, response, null);
			}

			return LodeSchemaResolveResult.Loaded(content, current.GetLeftPart(UriPartial.Query));
		}

		return LodeSchemaResolveResult.NotFound;
	}

	private static bool IsLode(string? mediaType)
		=> mediaType is not null
			&& (mediaType.Equals(MEDIA_TYPE, StringComparison.OrdinalIgnoreCase) || mediaType.EndsWith("+lode", StringComparison.OrdinalIgnoreCase));

	// Null above the limit; no more than one byte above it is read.
	[SuppressMessage("Usage", "RCS1261:Resource can be disposed asynchronously", Justification = "The stream is in memory, so disposing it has nothing to wait for.")]
	private static async ValueTask<byte[]?> ReadAsync(HttpContent body, int maxBytes, CancellationToken cancellationToken)
	{
		if (body.Headers.ContentLength > maxBytes)
		{
			return null;
		}

		Stream stream = await body.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
		using MemoryStream content = new();
		byte[] chunk = new byte[(int)Math.Min(16384L, maxBytes + 1L)];
		while (true)
		{
			int wanted = (int)Math.Min(chunk.Length, maxBytes + 1L - content.Length);
			int read = await stream.ReadAsync(chunk.AsMemory(0, wanted), cancellationToken).ConfigureAwait(false);
			if (read == 0)
			{
				return content.ToArray();
			}

			await content.WriteAsync(chunk.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
			if (content.Length > maxBytes)
			{
				return null;
			}
		}
	}

	private void Keep(string key, byte[] content, HttpResponseMessage response, EntityTagHeaderValue? known)
	{
		CacheControlHeaderValue? control = response.Headers.CacheControl;
		EntityTagHeaderValue? tag = response.Headers.ETag ?? known;
		DateTimeOffset now = TimeProvider.System.GetUtcNow();
		TimeSpan fresh = control is { NoCache: false, MaxAge: { } age } ? age - (response.Headers.Age ?? TimeSpan.Zero) : TimeSpan.Zero;
		if (control?.NoStore == true || (tag is null && fresh <= TimeSpan.Zero))
		{
			_cache.Remove(key);
			return;
		}

		TimeSpan longest = TimeSpan.FromDays(365);
		_cache.Keep(key, new CachedSchema(content, tag, now + (fresh > longest ? longest : fresh)));
	}
}
