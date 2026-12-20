// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// The <see cref="IRestConfExchange"/> over HTTPS: one <see cref="HttpClient"/> for one connection, which follows no redirect, keeps only the headers of the closed set, stops reading a body at
/// <see cref="RestConfOptions.MaxResponseBytes"/> and gives each request <see cref="RestConfOptions.RequestTimeout"/>.
/// </summary>
/// <remarks>
/// Specification: RFC 8040 section 2 (TLS only). The options are read when the connection is created.
/// </remarks>
internal sealed class RestConfHttpExchange : IRestConfExchange
{
	private const string CONTENT_TYPE = "Content-Type";

	private const string FAILED = "The connection to the device failed.";

	private const string TIMED_OUT = "The device did not answer within RestConfOptions.RequestTimeout.";

	private static readonly string[] _requestHeaders = ["Accept", "Authorization", CONTENT_TYPE, "If-Match", "If-Unmodified-Since"];

	private static readonly string[] _responseHeaders = ["Accept-Patch", "Allow", CONTENT_TYPE, "ETag", "Last-Modified", "Location"];

	private readonly HttpClient _client;

	private readonly TimeSpan _timeout;

	private readonly int _maxResponseBytes;

	private readonly bool _http2;

	private readonly TimeProvider _time;

	// Whether the connections of the handler can be watched, and whether one of them ever carried more than its handshake.
	private readonly bool _watched;

	private volatile bool _established;

	/// <summary>Initializes a new instance of the <see cref="RestConfHttpExchange"/> class with a handler of its own.</summary>
	/// <param name="options">The options of the credential domain.</param>
	/// <param name="time">The clock of the deadline.</param>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The HttpClient of the exchange owns the handler and disposes it.")]
	internal RestConfHttpExchange(RestConfOptions options, TimeProvider time)
		: this(CreateHandler(options), options, time)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="RestConfHttpExchange"/> class over a given handler, such as that of a test server.</summary>
	/// <param name="handler">The handler, which the exchange disposes.</param>
	/// <param name="options">The options of the credential domain.</param>
	/// <param name="time">The clock of the deadline.</param>
	internal RestConfHttpExchange(HttpMessageHandler handler, RestConfOptions options, TimeProvider time)
	{
		_timeout = options.RequestTimeout;
		_maxResponseBytes = options.MaxResponseBytes;
		_http2 = options.AllowHttp2;
		_time = time;

		// The filter runs once a connection is made and secured, before the first byte of a request is written to it.
		if (handler is SocketsHttpHandler sockets)
		{
			_watched = true;
			sockets.PlaintextStreamFilter = (context, _) =>
			{
				_established = true;
				return ValueTask.FromResult(context.PlaintextStream);
			};
		}

		// The deadline of a request is the only time limit: it covers the body too.
		_client = new HttpClient(handler, disposeHandler: true) { Timeout = Timeout.InfiniteTimeSpan };
		_client.DefaultRequestHeaders.UserAgent.ParseAdd("GoldBull-NetTiller");
	}

	/// <summary>Creates the handler of one connection.</summary>
	/// <param name="options">The options of the credential domain.</param>
	/// <returns>The handler.</returns>
	internal static SocketsHttpHandler CreateHandler(RestConfOptions options) => new()
	{
		// A redirect would carry the credential to another address.
		AllowAutoRedirect = false,
		UseCookies = false,
		UseProxy = options.UseProxy,
		AutomaticDecompression = DecompressionMethods.None,

		// A body that is refused is not read to its end to save the connection.
		MaxResponseDrainSize = 0,
	};

	/// <inheritdoc/>
	public async Task<RestConfMessage> SendAsync(RestConfMessage request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		cancellationToken.ThrowIfCancellationRequested();
		using HttpRequestMessage message = ToHttp(request);
		using CancellationTokenSource deadline = new(_timeout, _time);
		using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline.Token);
		try
		{
			using HttpResponseMessage response = await _client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, either.Token).ConfigureAwait(false);

			// The answer to HEAD declares the length of a body that it does not send.
			long? declared = message.Method == HttpMethod.Head ? null : response.Content.Headers.ContentLength;
			int status = (int)response.StatusCode;
			Dictionary<string, string> headers = HeadersOf(response);
			try
			{
				Stream body = await response.Content.ReadAsStreamAsync(either.Token).ConfigureAwait(false);
				await using ConfiguredAsyncDisposable disposal = body.ConfigureAwait(false);
				return new() { StatusCode = status, Headers = headers, Body = await RestConfPayloadCodec.ReadAsync(body, declared, _maxResponseBytes, either.Token).ConfigureAwait(false) };
			}
			catch (Exception ex) when (IsApplied(message.Method, status) && ex is DeviceOutputLimitExceededException or OperationCanceledException or HttpRequestException or IOException
				&& !cancellationToken.IsCancellationRequested)
			{
				// The device applied the change; only what it said about it is lost.
				return new() { StatusCode = status, Headers = headers, BodyFailure = ex as DeviceOutputLimitExceededException ?? Failure(ex, deadline) };
			}
		}
		catch (Exception ex) when (ex is OperationCanceledException or HttpRequestException or IOException)
		{
			cancellationToken.ThrowIfCancellationRequested();
			throw Failure(ex, deadline);
		}
	}

	// A 2xx answer to a method that changes the device.
	private static bool IsApplied(HttpMethod method, int status) => status is >= 200 and < 300 && method != HttpMethod.Get && method != HttpMethod.Head;

	// Nothing left the client only when no connection was ever ready for a request; an error alone does not prove it, since a reset of a used connection can report the same one.
	private NetTillerException Failure(Exception failure, CancellationTokenSource deadline) => deadline.IsCancellationRequested
		? new DeviceReadTimeoutException(TIMED_OUT)
		: _watched && !_established
			? new DeviceConnectionException(FAILED, failure) { DeviceStateImpact = DeviceStateImpact.None }
			: new DeviceConnectionException(FAILED, failure);

	/// <inheritdoc/>
	public void Dispose() => _client.Dispose();

	private HttpRequestMessage ToHttp(RestConfMessage request)
	{
		if (request.Method is null || request.Address is not { IsAbsoluteUri: true } address || address.Scheme != Uri.UriSchemeHttps)
		{
			throw new ArgumentException("A request has a method and an https address.", nameof(request));
		}

		foreach ((string name, string value) in request.Headers)
		{
			// The value is not repeated: it can be a credential.
			if (!_requestHeaders.Contains(name, StringComparer.OrdinalIgnoreCase) || value.Any(character => char.IsControl(character) && character != '\t'))
			{
				throw new ArgumentException("A header of the request is not one that is sent, or its value holds a control character.", nameof(request));
			}
		}

		HttpRequestMessage message = new(request.Method, address)
		{
			Version = _http2 ? HttpVersion.Version20 : HttpVersion.Version11,
			VersionPolicy = _http2 ? HttpVersionPolicy.RequestVersionOrLower : HttpVersionPolicy.RequestVersionExact,
		};
		if (request.Body.Length > 0 || request.Headers.Keys.Contains(CONTENT_TYPE, StringComparer.OrdinalIgnoreCase))
		{
			message.Content = new ReadOnlyMemoryContent(request.Body);
		}

		foreach ((string name, string value) in request.Headers)
		{
			HttpHeaders headers = name.Equals(CONTENT_TYPE, StringComparison.OrdinalIgnoreCase) ? message.Content!.Headers : message.Headers;
			_ = headers.TryAddWithoutValidation(name, value);
		}

		return message;
	}

	private static Dictionary<string, string> HeadersOf(HttpResponseMessage response)
	{
		Dictionary<string, string> headers = new(StringComparer.OrdinalIgnoreCase);
		foreach (string name in _responseHeaders)
		{
			if (response.Headers.NonValidated.TryGetValues(name, out HeaderStringValues values) || response.Content.Headers.NonValidated.TryGetValues(name, out values))
			{
				headers.Add(name, values.ToString());
			}
		}

		return headers;
	}
}
