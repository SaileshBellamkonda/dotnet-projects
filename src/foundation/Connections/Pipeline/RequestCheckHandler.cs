// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;

namespace GoldBull.Connections.Pipeline;

/// <summary>
/// Refuses a request that is outside what its connection permits, before any other part of the pipeline sees it. It is the outermost handler of the
/// client of a connection.
/// </summary>
/// <remarks>
/// <para>
/// A request has to stay at the scheme, host and port of the base address, below its path, and hold no dot segment in any encoding. With
/// <c>Limits:AllowedMethods</c> its method has to be one of them, and with <c>Limits:AllowedPathPrefixes</c> its path below the base path has to start,
/// segment by segment and as written, with one of them. <c>TRACE</c>, <c>TRACK</c> and <c>CONNECT</c> are never permitted. The caller sets no <c>Host</c>
/// header, no header that replaces the path, no API key header of the connection and, where methods are limited, no header that replaces the method.
/// </para>
/// <para>
/// What is read as a limit is compared as it is sent. A server that reads an address otherwise is not covered, so the limits guard this pipeline and are
/// not an authorization of their own.
/// </para>
/// </remarks>
internal sealed class RequestCheckHandler : DelegatingHandler
{
	private const string LIMITS = "Limits";

	private const string METHODS = "Limits:AllowedMethods";

	private const string PREFIXES = "Limits:AllowedPathPrefixes";

	// TRACE and TRACK answer with the request, its credentials included; CONNECT opens a tunnel to wherever it names
	private static readonly string[] _neverPermitted = ["TRACE", "TRACK", "CONNECT"];

	// Some servers act on these instead of the method of the request
	private static readonly string[] _methodOverrides = ["X-HTTP-Method-Override", "X-HTTP-Method", "X-Method-Override"];

	// Some servers act on these instead of the path of the request
	private static readonly string[] _pathOverrides = ["X-Original-URL", "X-Rewrite-URL"];

	private readonly string _name;
	private readonly Uri _base;
	private readonly Uri _directory;
	private readonly string[] _methods;
	private readonly string[] _prefixes;
	private readonly HashSet<string> _refusedHeaders = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>Initializes a new instance of the <see cref="RequestCheckHandler"/> class.</summary>
	/// <param name="connection">The connection whose limits apply.</param>
	/// <param name="baseAddress">The resolved base address of the connection, with or without a slash at its end.</param>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">
	/// Thrown when the base address is not an absolute http or https address without user information, or a setting below <c>Limits</c> cannot be read.
	/// </exception>
	public RequestCheckHandler(ConnectionDefinition connection, Uri baseAddress)
	{
		ArgumentNullException.ThrowIfNull(connection);
		ArgumentNullException.ThrowIfNull(baseAddress);

		_name = connection.Name;

		// The address can be a secret, so it is in no message
		if (!baseAddress.IsAbsoluteUri
			|| (baseAddress.Scheme != Uri.UriSchemeHttp && baseAddress.Scheme != Uri.UriSchemeHttps)
			|| baseAddress.UserInfo.Length > 0)
		{
			throw new InvalidOperationException($"The base address of the connection '{_name}' is not an absolute http or https address without user information.");
		}

		_base = baseAddress;

		// Joined as ConnectionRequestUri does it, on the whole address: a path that starts with "//" read on its own would name another host
		string address = baseAddress.GetLeftPart(UriPartial.Path);
		_directory = new Uri(address.EndsWith('/') ? address : address + "/");

		CheckLimitSettings(connection);
		_methods = [.. connection.GetList(METHODS)];
		_prefixes = [.. connection.GetList(PREFIXES).Select(Canonical)];

		_ = _refusedHeaders.Add("Host");
		_refusedHeaders.UnionWith(_pathOverrides);
		if (_methods.Length > 0)
		{
			_refusedHeaders.UnionWith(_methodOverrides);
		}

		if (string.Equals(connection.GetOptional("Auth:Kind"), "ApiKey", StringComparison.OrdinalIgnoreCase)
			&& connection.GetOptional("Auth:Header") is { Length: > 0 } apiKeyHeader)
		{
			_ = _refusedHeaders.Add(Dashed(apiKeyHeader));
		}
	}

	/// <inheritdoc />
	protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		Check(request);
		return base.SendAsync(request, cancellationToken);
	}

	/// <inheritdoc />
	protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		Check(request);
		return base.Send(request, cancellationToken);
	}

	// A limit that is not read as a list is no limit at all, so a setting that would be passed over stops the connection instead
	private static void CheckLimitSettings(ConnectionDefinition connection)
	{
		foreach ((string key, string value) in connection.Settings)
		{
			if (!key.Equals(LIMITS, StringComparison.OrdinalIgnoreCase) && !key.StartsWith(LIMITS + ":", StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}

			int separator = key.LastIndexOf(':');
			string list = separator < 0 ? key : key[..separator];
			bool anEntry = (list.Equals(METHODS, StringComparison.OrdinalIgnoreCase) || list.Equals(PREFIXES, StringComparison.OrdinalIgnoreCase))
				&& int.TryParse(key.AsSpan(separator + 1), NumberStyles.None, CultureInfo.InvariantCulture, out _)
				&& !string.IsNullOrWhiteSpace(value);
			if (!anEntry)
			{
				// A key is whatever was typed, a pasted secret included, so only a known name is repeated
				throw Unreadable(connection.Name, KnownName(key));
			}
		}
	}

	private static string KnownName(string key) =>
		new[] { METHODS, PREFIXES }.FirstOrDefault(known => key.Equals(known, StringComparison.OrdinalIgnoreCase)
			|| key.StartsWith(known + ":", StringComparison.OrdinalIgnoreCase))
		?? LIMITS;

	// The value is left out: a secret can end up under the wrong key
	private static InvalidOperationException Unreadable(string name, string key) =>
		new($"The setting '{key}' of the connection '{name}' is not an entry of the lists '{METHODS}' or '{PREFIXES}', or cannot be read.");

	private static string Dashed(string header) => header.Replace('_', '-');

	// Visible ASCII is what the parser leaves. Anything else is there only in an address that was not canonicalized, which is sent as written.
	private static bool IsAsWritten(string part) => part.AsSpan().IndexOfAnyExceptInRange('!', '~') < 0;

	// A prefix is written the way the parser writes a path, so that a blank in one matches the %20 of a request
	private string Canonical(string prefix, int index)
	{
		if (!prefix.Contains('?', StringComparison.Ordinal))
		{
			try
			{
				return ConnectionRequestUri.Create(_name, _directory, prefix).AbsolutePath[_directory.AbsolutePath.Length..].TrimEnd('/');
			}
			catch (ConnectionException)
			{
				// Refused below as a setting, not as a request
			}
		}

		throw Unreadable(_name, string.Create(CultureInfo.InvariantCulture, $"{PREFIXES}:{index}"));
	}

	private void Check(HttpRequestMessage request)
	{
		ArgumentNullException.ThrowIfNull(request);

		if (request.RequestUri is not { IsAbsoluteUri: true } target
			|| !IsAtTheOrigin(target)
			|| PathBelowTheBase(target) is not { } path
			|| !IsPermitted(request.Method.Method)
			|| !IsUnderAPrefix(path)
			|| HoldsARefusedHeader(request.Headers)
			|| (request.Content is not null && HoldsARefusedHeader(request.Content.Headers)))
		{
			throw new ConnectionException(_name, ConnectionFailureReason.RequestRefused);
		}
	}

	private bool IsAtTheOrigin(Uri target) =>
		target.Scheme == _base.Scheme
		&& target.IdnHost.Equals(_base.IdnHost, StringComparison.OrdinalIgnoreCase)
		&& target.Port == _base.Port
		&& target.UserInfo.Length == 0;

	// The part of the path below the base path, or nothing when the path is not below it
	private string? PathBelowTheBase(Uri target)
	{
		string path = target.AbsolutePath;
		string directory = _directory.AbsolutePath;
		if (!IsAsWritten(path) || !IsAsWritten(target.Query))
		{
			return null;
		}

		// The base path itself may be named without its slash
		if (path.AsSpan().SequenceEqual(directory.AsSpan(0, directory.Length - 1)))
		{
			return string.Empty;
		}

		if (!path.StartsWith(directory, StringComparison.Ordinal))
		{
			return null;
		}

		// The rule for dot segments, encoded and repeatedly encoded ones included, is the one of the helper that builds the addresses; it throws
		string below = path[directory.Length..];
		_ = ConnectionRequestUri.Create(_name, _directory, below.TrimStart('/'));
		return below;
	}

	private bool IsPermitted(string method) =>
		!_neverPermitted.Contains(method, StringComparer.OrdinalIgnoreCase)
		&& (_methods.Length == 0 || _methods.Contains(method, StringComparer.OrdinalIgnoreCase));

	private bool IsUnderAPrefix(string path) =>
		_prefixes.Length == 0
		|| _prefixes.Any(prefix => prefix.Length == 0
			|| (path.StartsWith(prefix, StringComparison.Ordinal) && (path.Length == prefix.Length || path[prefix.Length] == '/')));

	private bool HoldsARefusedHeader(HttpHeaders headers)
	{
		foreach (KeyValuePair<string, HeaderStringValues> header in headers.NonValidated)
		{
			if (_refusedHeaders.Contains(Dashed(header.Key)))
			{
				return true;
			}
		}

		return false;
	}
}
