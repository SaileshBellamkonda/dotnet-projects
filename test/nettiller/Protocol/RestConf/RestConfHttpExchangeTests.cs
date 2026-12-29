// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Http.Headers;
using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;

using GoldBull.NetTiller.Protocol.RestConf.Loopback;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Tests of the HTTP exchange seam over a fake handler and over the loopback server: no redirect is followed, only the closed set of headers passes, the body is bounded while it is read and each request has a deadline.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The exchange owns and disposes the handler, and a response belongs to the caller of the handler.")]
[SuppressMessage("Reliability", "CA2025:Ensure tasks using 'IDisposable' instances complete before the instances are disposed", Justification = "Each test awaits the request before the exchange is disposed.")]
public sealed class RestConfHttpExchangeTests
{
	private const string JSON = "application/yang-data+json";

	private static readonly Uri _address = new("https://device.invalid/restconf/data");

	private readonly ManualTimeProvider _time = new(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));

	private RestConfHttpExchange Exchange(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> answer, RestConfOptions? options = null) =>
		new(new FakeHandler(answer), options ?? new RestConfOptions(), _time);

	private RestConfHttpExchange Exchange(HttpResponseMessage answer, RestConfOptions? options = null) => Exchange((_, _) => Task.FromResult(answer), options);

	private static RestConfMessage Get(Uri? address = null) => new() { Method = HttpMethod.Get, Address = address ?? _address };

	/// <summary>
	/// Verifies that the method, the address, the headers and the body of a request reach the handler, over HTTP 1.1, with a user agent that names only the library.
	/// </summary>
	[Fact]
	public async Task ARequest_IsSentAsGiven()
	{
		List<string> seen = [];
		using RestConfHttpExchange exchange = Exchange(async (request, token) =>
		{
			seen.Add($"{request.Method} {request.RequestUri} HTTP/{request.Version} {request.VersionPolicy}");
			seen.Add($"{request.Headers.Accept} | {request.Headers.Authorization} | {request.Headers.IfMatch} | {request.Content!.Headers.ContentType}");
			seen.Add(request.Headers.UserAgent.ToString());
			seen.Add(await request.Content.ReadAsStringAsync(token));
			return new HttpResponseMessage(HttpStatusCode.NoContent);
		});

		RestConfMessage answer = await exchange.SendAsync(
			new()
			{
				Method = HttpMethod.Put,
				Address = _address,
				Headers = RestConfMessage.HeadersOf(("Accept", JSON), ("authorization", "Bearer t"), ("If-Match", "\"a\""), ("Content-Type", JSON)),
				Body = Encoding.UTF8.GetBytes("{}"),
			},
			TestContext.Current.CancellationToken);

		Assert.Equal(204, answer.StatusCode);
		Assert.Equal(0, answer.Body.Length);
		Assert.Equal(
			[$"PUT {_address} HTTP/1.1 {HttpVersionPolicy.RequestVersionExact}", $"{JSON} | Bearer t | \"a\" | {JSON}", "GoldBull-NetTiller", "{}"],
			seen);
	}

	/// <summary>
	/// Verifies that the option that allows HTTP/2 asks for it and accepts a lower version.
	/// </summary>
	[Fact]
	public async Task Http2_IsAskedForOnlyWhenAllowed()
	{
		string? version = null;
		using RestConfHttpExchange exchange = Exchange(
			(request, _) =>
			{
				version = $"{request.Version} {request.VersionPolicy}";
				return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
			},
			new() { AllowHttp2 = true });

		_ = await exchange.SendAsync(Get(), TestContext.Current.CancellationToken);

		Assert.Equal($"2.0 {HttpVersionPolicy.RequestVersionOrLower}", version);
	}

	/// <summary>
	/// Verifies that the handler of a connection follows no redirect, keeps no cookie, uses no proxy, decompresses nothing and does not read an unwanted body to its end.
	/// </summary>
	[Fact]
	public void TheHandler_IsClosedByDefault()
	{
		using SocketsHttpHandler handler = RestConfHttpExchange.CreateHandler(new RestConfOptions());

		Assert.False(handler.AllowAutoRedirect);
		Assert.False(handler.UseCookies);
		Assert.False(handler.UseProxy);
		Assert.Equal(DecompressionMethods.None, handler.AutomaticDecompression);
		Assert.Equal(0, handler.MaxResponseDrainSize);
		Assert.Null(handler.SslOptions.RemoteCertificateValidationCallback);
		using SocketsHttpHandler proxied = RestConfHttpExchange.CreateHandler(new RestConfOptions { UseProxy = true });
		Assert.True(proxied.UseProxy);
	}

	/// <summary>
	/// Verifies that a certificate cannot make the handler fetch another one from an address of its choosing, that TLS 1.2 is the oldest version and that revocation is asked about only when the option says so and the platform
	/// judges the certificate. With the pins alone, a check would ask the addresses that a certificate names before anything vouches for it, and its result would be ignored.
	/// </summary>
	/// <param name="trust">The trust mode.</param>
	/// <param name="check">The option.</param>
	/// <param name="mode">The revocation mode that is expected.</param>
	[Theory]
	[InlineData(RestConfTrustMode.System, false, X509RevocationMode.NoCheck)]
	[InlineData(RestConfTrustMode.System, true, X509RevocationMode.Online)]
	[InlineData(RestConfTrustMode.SystemAndPinned, true, X509RevocationMode.Online)]
	[InlineData(RestConfTrustMode.PinnedOnly, false, X509RevocationMode.NoCheck)]
	[InlineData(RestConfTrustMode.PinnedOnly, true, X509RevocationMode.NoCheck)]
	[SuppressMessage("Security", "CA5398:Avoid hardcoded SslProtocols values", Justification = "The test pins the versions that are spoken.")]
	public void TheHandler_DownloadsNoCertificates(RestConfTrustMode trust, bool check, X509RevocationMode mode)
	{
		RestConfOptions options = new();
		options.Tls.TrustMode = trust;
		options.Tls.CheckRevocation = check;

		using SocketsHttpHandler handler = RestConfHttpExchange.CreateHandler(options);

		Assert.True(handler.SslOptions.CertificateChainPolicy!.DisableCertificateDownloads);
		Assert.Equal(mode, handler.SslOptions.CertificateChainPolicy.RevocationMode);
		Assert.Equal(TimeSpan.FromSeconds(10), handler.SslOptions.CertificateChainPolicy.UrlRetrievalTimeout);
		Assert.Equal(SslProtocols.Tls12 | SslProtocols.Tls13, handler.SslOptions.EnabledSslProtocols);
		Assert.Null(handler.ActivityHeadersPropagator);

		// A connection that is kept is made anew after a while, so that a new address of the name is found.
		Assert.Equal(TimeSpan.FromMinutes(5), handler.PooledConnectionLifetime);
	}

	/// <summary>
	/// Verifies that a redirect comes back as the answer and is not followed.
	/// </summary>
	[Fact]
	public async Task ARedirect_IsReturnedAsItIs()
	{
		int calls = 0;
		using RestConfHttpExchange exchange = Exchange((_, _) =>
		{
			calls++;
			HttpResponseMessage moved = new(HttpStatusCode.Found);
			moved.Headers.Location = new Uri("https://elsewhere.invalid/x");
			return Task.FromResult(moved);
		});

		RestConfMessage answer = await exchange.SendAsync(Get(), TestContext.Current.CancellationToken);

		Assert.Equal((302, "https://elsewhere.invalid/x", 1), (answer.StatusCode, answer.Headers["Location"], calls));
	}

	/// <summary>
	/// Verifies that only the headers of the closed set pass, with names that are compared without case.
	/// </summary>
	[Fact]
	public async Task HeadersOutsideTheSet_AreDropped()
	{
		HttpResponseMessage response = new(HttpStatusCode.OK) { Content = new StringContent("{}", Encoding.UTF8, JSON) };
		response.Headers.ETag = new EntityTagHeaderValue("\"v1\"");
		response.Content.Headers.LastModified = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
		response.Content.Headers.Allow.Add("GET");
		response.Content.Headers.Allow.Add("PUT");
		response.Headers.TryAddWithoutValidation("Accept-Patch", JSON);
		response.Headers.Server.ParseAdd("vendor/1.0");
		response.Headers.TryAddWithoutValidation("Set-Cookie", "session=1");
		response.Headers.TryAddWithoutValidation("X-Device-Secret", "s");
		using RestConfHttpExchange exchange = Exchange(response);

		RestConfMessage answer = await exchange.SendAsync(Get(), TestContext.Current.CancellationToken);

		Assert.Equal(["Accept-Patch", "Allow", "Content-Type", "ETag", "Last-Modified"], answer.Headers.Keys.Order(StringComparer.Ordinal));
		Assert.Equal("GET, PUT", answer.Headers["allow"]);
		Assert.Equal("\"v1\"", answer.Headers["etag"]);
		Assert.Equal("Thu, 01 Jan 2026 00:00:00 GMT", answer.Headers["Last-Modified"]);
		Assert.Equal("{}", Encoding.UTF8.GetString(answer.Body.Span));
	}

	/// <summary>
	/// Verifies that a body one byte over the limit is refused as soon as that byte arrives, and that a body at the limit passes.
	/// </summary>
	[Fact]
	public async Task ABodyOverTheLimit_IsRefusedWhileItIsRead()
	{
		using CountingStream endless = new(long.MaxValue);
		using RestConfHttpExchange over = Exchange(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(endless) }, new() { MaxResponseBytes = 100 });
		using RestConfHttpExchange at = Exchange(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new CountingStream(100)) }, new() { MaxResponseBytes = 100 });

		_ = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => over.SendAsync(Get(), TestContext.Current.CancellationToken));

		Assert.Equal(101, endless.Count);
		Assert.Equal(100, (await at.SendAsync(Get(), TestContext.Current.CancellationToken)).Body.Length);
	}

	/// <summary>
	/// Verifies that the time limit of a request covers the body, which stalls.
	/// </summary>
	[Fact]
	public async Task ADeadline_EndsAStalledBody()
	{
		RestConfLoopbackServer server = new(_time);
		server.Faults.Add(RestConfFault.SlowBody(TimeSpan.FromHours(1)));
		using RestConfHttpExchange exchange = new(server.CreateHandler(), new() { RequestTimeout = TimeSpan.FromSeconds(5) }, _time);

		Task<RestConfMessage> sent = exchange.SendAsync(Get(), TestContext.Current.CancellationToken);
		_time.Advance(TimeSpan.FromSeconds(4));
		Assert.False(sent.IsCompleted);
		_time.Advance(TimeSpan.FromSeconds(1));

		DeviceReadTimeoutException failure = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => sent.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));
		Assert.DoesNotContain("device.invalid", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the token of the caller ends a stalled request at once, as a cancellation and not as a time-out.
	/// </summary>
	[Fact]
	public async Task TheCallersToken_EndsAStalledBody()
	{
		RestConfLoopbackServer server = new(_time);
		server.Faults.Add(RestConfFault.SlowBody(TimeSpan.FromHours(1)));
		using RestConfHttpExchange exchange = new(server.CreateHandler(), new(), _time);
		using CancellationTokenSource caller = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

		Task<RestConfMessage> sent = exchange.SendAsync(Get(), caller.Token);
		await caller.CancelAsync();

		OperationCanceledException cancelled = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => sent.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));
		Assert.Equal(caller.Token, cancelled.CancellationToken);
	}

	/// <summary>
	/// Verifies that a failed connection and a body that is cut are connection failures of the device.
	/// </summary>
	/// <param name="cut">Whether the body is cut, or else the request fails.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ABrokenConnection_IsADeviceConnectionFailure(bool cut)
	{
		RestConfLoopbackServer server = new(_time);
		server.Faults.Add(cut ? RestConfFault.CutBody : RestConfFault.ConnectionFailure);
		using RestConfHttpExchange exchange = new(server.CreateHandler(), new(), _time);

		DeviceConnectionException failure = await Assert.ThrowsAsync<DeviceConnectionException>(() => exchange.SendAsync(Get(), TestContext.Current.CancellationToken));

		Assert.Equal("The connection to the device failed.", failure.Message);
	}

	/// <summary>
	/// Verifies that nothing is sent without TLS (RFC 8040 section 2), with a header outside the set or with a header value that holds a control character.
	/// </summary>
	/// <param name="address">The address.</param>
	/// <param name="header">The name of a header.</param>
	/// <param name="value">Its value.</param>
	[Theory]
	[InlineData("http://device.invalid/restconf", "Accept", JSON)]
	[InlineData("https://device.invalid/restconf", "Cookie", "a=b")]
	[InlineData("https://device.invalid/restconf", "If-Match", "\"a\"\r\nX-Injected: 1")]
	public async Task ARefusedRequest_IsNotSent(string address, string header, string value)
	{
		int calls = 0;
		using RestConfHttpExchange exchange = Exchange((_, _) =>
		{
			calls++;
			return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
		});
		RestConfMessage request = new() { Method = HttpMethod.Get, Address = new Uri(address), Headers = RestConfMessage.HeadersOf((header, value)) };

		ArgumentException refusal = await Assert.ThrowsAsync<ArgumentException>(() => exchange.SendAsync(request, TestContext.Current.CancellationToken));

		Assert.DoesNotContain("Injected", refusal.Message, StringComparison.Ordinal);
		Assert.Equal(0, calls);
	}

	/// <summary>
	/// Verifies that the text of a message holds neither a header value nor the body or the address.
	/// </summary>
	[Fact]
	public void TheTextOfAMessage_HoldsNoValue()
	{
		RestConfMessage message = new() { Method = HttpMethod.Put, Address = _address, Headers = RestConfMessage.HeadersOf(("Authorization", "Bearer canary")), Body = "canary"u8.ToArray() };

		Assert.Equal("RestConfMessage { Method = PUT, StatusCode = 0, Headers = Authorization, BodyLength = 6 }", message.ToString());
	}

	private sealed class FakeHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> answer) : HttpMessageHandler
	{
		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => answer(request, cancellationToken);
	}

	// A body of a given number of spaces and of unknown length, which counts what is taken from it.
	private sealed class CountingStream(long length) : Stream
	{
		public long Count { get; private set; }

		public override bool CanRead => true;

		public override bool CanSeek => false;

		public override bool CanWrite => false;

		public override long Length => throw new NotSupportedException();

		public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

		public override int Read(byte[] buffer, int offset, int count)
		{
			int read = (int)Math.Min(count, length - Count);
			buffer.AsSpan(offset, read).Fill((byte)' ');
			Count += read;
			return read;
		}

		public override void Flush() => throw new NotSupportedException();

		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

		public override void SetLength(long value) => throw new NotSupportedException();

		public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
	}
}
