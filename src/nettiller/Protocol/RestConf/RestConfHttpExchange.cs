// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Http.Headers;
using System.Net.Security;
using System.Runtime.CompilerServices;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// The <see cref="IRestConfExchange"/> over HTTPS: one <see cref="HttpClient"/> for one connection, which follows no redirect, keeps only the headers of the closed set, stops reading a body at
/// <see cref="RestConfOptions.MaxResponseBytes"/> and gives each request <see cref="RestConfOptions.RequestTimeout"/>.
/// </summary>
/// <remarks>
/// Specification: RFC 8040 section 2 (TLS only). The server is judged by <see cref="RestConfTlsOptions"/>. The options are read when the connection is created.
/// </remarks>
internal sealed class RestConfHttpExchange : IRestConfExchange
{
	private const string CONTENT_TYPE = "Content-Type";

	private const string FAILED = "The connection to the device failed.";

	private const string UNTRUSTED = "Server identity not trusted.";

	private const int MAX_CAUSES = 8;

	private const string TIMED_OUT = "The device did not answer within RestConfOptions.RequestTimeout.";

	private static readonly string[] _requestHeaders = ["Accept", "Authorization", CONTENT_TYPE, "If-Match", "If-Unmodified-Since"];

	private static readonly string[] _responseHeaders = ["Accept-Patch", "Allow", CONTENT_TYPE, "ETag", "Last-Modified", "Location"];

	private readonly HttpClient _client;

	private readonly RestConfAuthentication? _authentication;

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
	/// <param name="authentication">What authenticates the requests, which the exchange disposes; <see langword="null"/> for none.</param>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The HttpClient of the exchange owns the handler and disposes it.")]
	internal RestConfHttpExchange(RestConfOptions options, TimeProvider time, RestConfAuthentication? authentication = null)
		: this(CreateHandler(options), options, time, authentication)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="RestConfHttpExchange"/> class over a given handler, such as that of a test server.</summary>
	/// <param name="handler">The handler, which the exchange disposes.</param>
	/// <param name="options">The options of the credential domain.</param>
	/// <param name="time">The clock of the deadline.</param>
	/// <param name="authentication">What authenticates the requests, which the exchange disposes; <see langword="null"/> for none.</param>
	internal RestConfHttpExchange(HttpMessageHandler handler, RestConfOptions options, TimeProvider time, RestConfAuthentication? authentication = null)
	{
		_authentication = authentication;
		_timeout = options.RequestTimeout;
		_maxResponseBytes = options.MaxResponseBytes;
		_http2 = options.AllowHttp2;
		_time = time;

		// The filter runs once a connection is made and secured, before the first byte of a request is written to it.
		if (handler is SocketsHttpHandler sockets)
		{
			sockets.SslOptions.ClientCertificateContext = authentication?.CertificateContext();

			_watched = true;
			sockets.PlaintextStreamFilter = (context, _) =>
			{
				_established = true;
				return ValueTask.FromResult(context.PlaintextStream);
			};

			// A test server brings a callback of its own.
			sockets.SslOptions.RemoteCertificateValidationCallback ??= (sender, certificate, chain, errors) =>
			{
				bool trusted = sender is SslStream stream
					&& RestConfServerTrust.IsTrusted(options.Tls, stream.TargetHostName, certificate as X509Certificate2, chain, errors);

				// The verdict travels in the failure of the handshake that it ended, so that no other request, before or beside it, can take it for its own.
				return trusted ? true : throw new DeviceHostKeyException(UNTRUSTED);
			};

			// Not with a proxy: the callback then connects to the proxy, and the handler has more to say on that stream. A test brings a way to connect of its own.
			if (!options.AllowHttp2 && !sockets.UseProxy)
			{
				sockets.ConnectCallback ??= (context, token) => RestConfHttp11Connector.OpenAsync(context, sockets.SslOptions, token);
			}
		}

		// The deadline of a request is the only time limit: it covers the body too.
		_client = new HttpClient(handler, disposeHandler: true) { Timeout = Timeout.InfiniteTimeSpan };
		_client.DefaultRequestHeaders.UserAgent.ParseAdd("GoldBull-NetTiller");
	}

	/// <summary>Creates the handler of one connection.</summary>
	/// <param name="options">The options of the credential domain.</param>
	/// <returns>The handler.</returns>
	[SuppressMessage("Security", "CA5398:Avoid hardcoded SslProtocols values", Justification = "TLS 1.2 is the oldest version that is spoken, whatever the system still allows.")]
	internal static SocketsHttpHandler CreateHandler(RestConfOptions options) => new()
	{
		// A redirect would carry the credential to another address.
		AllowAutoRedirect = false,
		UseCookies = false,
		UseProxy = options.UseProxy,
		AutomaticDecompression = DecompressionMethods.None,

		// A body that is refused is not read to its end to save the connection.
		MaxResponseDrainSize = 0,

		// The built-in diagnostics send trace and baggage headers to the device, and name the path of the resource in a span.
		ActivityHeadersPropagator = null,

		// The exchange is shared by the calls of one credential; an old connection would keep an address that the name no longer has.
		PooledConnectionLifetime = TimeSpan.FromMinutes(5),

		SslOptions = new SslClientAuthenticationOptions
		{
			EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,

			// A certificate can name an address to fetch its issuer from, and the peer that sent it is not trusted yet.
			CertificateChainPolicy = new X509ChainPolicy
			{
				DisableCertificateDownloads = true,
				// With the pins alone the result of a check is ignored, and it would ask the addresses that a certificate names before anything vouches for it.
				RevocationMode = options.Tls.CheckRevocation && options.Tls.TrustMode != RestConfTrustMode.PinnedOnly ? X509RevocationMode.Online : X509RevocationMode.NoCheck,
				ApplicationPolicy = { new Oid("1.3.6.1.5.5.7.3.1") },
				UrlRetrievalTimeout = RestConfServerTrust.RevocationTimeout,
			},
		},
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
			catch (Exception ex) when (IsDecidedBy(status, ex) && !cancellationToken.IsCancellationRequested)
			{
				// The status says what failed; only what the device said about it is lost.
				return new() { StatusCode = status, Headers = headers };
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

	// An error status says enough without a body over the limit. A refused credential has to count, however the answer ends.
	private static bool IsDecidedBy(int status, Exception failure) => failure is DeviceOutputLimitExceededException
		? status >= 300
		: status is 401 or 403 && failure is OperationCanceledException or HttpRequestException or IOException;

	// Nothing left the client only when no connection was ever ready for a request; an error alone does not prove it, since a reset of a used connection can report the same one.
	// The cause is not kept: the texts of the framework quote what the peer sent.
	private NetTillerException Failure(Exception failure, CancellationTokenSource deadline)
	{
		if (deadline.IsCancellationRequested)
		{
			if (_watched && !_established)
			{
				return new DeviceConnectTimeoutException(TIMED_OUT) { DeviceStateImpact = DeviceStateImpact.None };
			}

			return new DeviceReadTimeoutException(TIMED_OUT);
		}

		// The handler names the failure of its own handshake a secure connection error, and that of ours a connection error.
		if (failure is HttpRequestException && IsTrustRejection(failure))
		{
			return new DeviceHostKeyException(UNTRUSTED) { DeviceStateImpact = DeviceStateImpact.None };
		}

		return _watched && !_established
			? new DeviceConnectionException(FAILED) { DeviceStateImpact = DeviceStateImpact.None }
			: new DeviceConnectionException(FAILED);
	}

	// The exception that the validation of the certificate threw, which is never shown, is among the causes of the failed handshake.
	private static bool IsTrustRejection(Exception failure)
	{
		Exception? cause = failure;
		for (int depth = 0; cause is not null && depth < MAX_CAUSES; depth++)
		{
			if (cause is DeviceHostKeyException)
			{
				return true;
			}

			cause = cause.InnerException;
		}

		return false;
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		_client.Dispose();
		_authentication?.Dispose();
	}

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

		// The credential is set on each message, never as a default of the client.
		if (_authentication?.Authorization is { } authorization)
		{
			_ = message.Headers.Remove("Authorization");
			_ = message.Headers.TryAddWithoutValidation("Authorization", authorization);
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
