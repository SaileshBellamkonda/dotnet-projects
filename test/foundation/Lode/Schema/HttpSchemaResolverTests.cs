// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;

using GoldBull.Lode.Reading;
using GoldBull.Lode.Schema.Testing;

namespace GoldBull.Lode.Schema;

/// <summary>
/// Tests loading schemas from addresses, with a fake handler and a fake name lookup.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HttpSchemaResolverTests
{
	private const string ADDRESS = "https://schemas.example.com/o.lode";

	/// <summary>A schema served with a Lode media type loads.</summary>
	/// <param name="mediaType">The media type.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-RESOLVE-009")]
	[InlineData("application/vnd.goldbull.lode")]
	[InlineData("application/x+lode")]
	public async Task ResolveAsync_ShouldLoadASchema(string mediaType)
	{
		using FakeHandler handler = new(_ => FakeHandler.Ok("type T: int", mediaType));
		using HttpSchemaResolver resolver = Web.Resolver(handler);

		LodeSchemaResolveResult result = await Web.AskAsync(resolver, ADDRESS).ConfigureAwait(true);

		Assert.Equal(LodeSchemaResolveStatus.Loaded, result.Status);
		Assert.Equal("type T: int", Encoding.UTF8.GetString(result.Content.Span));
		Assert.Equal(ADDRESS, result.Source);
	}

	/// <summary>A relative reference is read against the address of the document.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-RESOLVE-009")]
	public async Task ResolveAsync_ShouldReadARelativeReferenceAgainstTheDocument()
	{
		using FakeHandler handler = new(_ => FakeHandler.Ok());
		using HttpSchemaResolver resolver = Web.Resolver(handler);

		LodeSchemaResolveResult result = await Web.AskAsync(resolver, "o.lode", "https://schemas.example.com/data/d.lode").ConfigureAwait(true);
		LodeSchemaResolveResult nowhere = await Web.AskAsync(resolver, "o.lode").ConfigureAwait(true);

		Assert.Equal("https://schemas.example.com/data/o.lode", result.Source);
		Assert.Equal(LodeSchemaResolveStatus.NotFound, nowhere.Status);
	}

	/// <summary>Content of another media type is not taken for a schema.</summary>
	/// <param name="mediaType">The media type, or null.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-RESOLVE-010")]
	[InlineData("text/plain")]
	[InlineData(null)]
	public async Task ResolveAsync_ShouldRefuseAnotherMediaType(string? mediaType)
	{
		using FakeHandler handler = new(_ => FakeHandler.Ok("type T: int", mediaType));
		using HttpSchemaResolver resolver = Web.Resolver(handler);

		LodeSchemaResolveResult result = await Web.AskAsync(resolver, ADDRESS).ConfigureAwait(true);

		Assert.Equal(LodeSchemaResolveStatus.NotFound, result.Status);
		Assert.Single(handler.Asked);
	}

	/// <summary>Another scheme or host is blocked before anything is asked.</summary>
	/// <param name="reference">The reference.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-RESOLVE-011")]
	[InlineData("http://schemas.example.com/o.lode")]
	[InlineData("ftp://schemas.example.com/o.lode")]
	[InlineData("file:///etc/passwd")]
	[InlineData("https://other.example.com/o.lode")]
	[InlineData("https://schemas.example.com@other.example.com/o.lode")]
	[InlineData("https://user:secret@schemas.example.com/o.lode")]
	[InlineData("https://schemas.example.com.other.example.com/o.lode")]
	[InlineData("//other.example.com/o.lode")]
	public async Task ResolveAsync_ShouldBlockAnotherSchemeOrHost(string reference)
	{
		using FakeHandler handler = new(_ => FakeHandler.Ok());
		using HttpSchemaResolver resolver = Web.Resolver(handler);

		LodeSchemaResolveResult result = await Web.AskAsync(resolver, reference, "https://schemas.example.com/d.lode").ConfigureAwait(true);

		Assert.Equal(LodeSchemaResolveStatus.Blocked, result.Status);
		Assert.Empty(handler.Asked);
	}

	/// <summary>A resolver without hosts blocks every reference.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-RESOLVE-007")]
	public async Task ResolveAsync_ShouldBlockEverythingWithoutHosts()
	{
		using FakeHandler handler = new(_ => FakeHandler.Ok());
		using HttpSchemaResolver resolver = Web.Resolver(handler, []);

		LodeSchemaResolveResult result = await Web.AskAsync(resolver, ADDRESS).ConfigureAwait(true);

		Assert.Equal(LodeSchemaResolveStatus.Blocked, result.Status);
		Assert.Empty(handler.Asked);
	}

	/// <summary>A literal address that is not public is blocked, although it is an allowed host name.</summary>
	/// <param name="host">The host of the address.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-RESOLVE-012")]
	[InlineData("127.0.0.1")]
	[InlineData("[::1]")]
	[InlineData("10.0.0.1")]
	[InlineData("172.16.0.1")]
	[InlineData("192.168.0.1")]
	[InlineData("169.254.169.254")]
	[InlineData("[fe80::1]")]
	[InlineData("[fd00::1]")]
	[InlineData("[::ffff:127.0.0.1]")]
	[InlineData("[::ffff:10.0.0.1]")]
	[InlineData("0.0.0.0")]
	[InlineData("2130706433")]
	[InlineData("0x7f.1")]
	[InlineData("100.64.0.1")]
	[InlineData("255.255.255.255")]
	[InlineData("224.0.0.1")]
	[InlineData("[64:ff9b::7f00:1]")]
	[InlineData("[2002:7f00:1::]")]
	[InlineData("[::]")]
	[InlineData("[ff02::1]")]
	public async Task ResolveAsync_ShouldBlockALocalAddress(string host)
	{
		using FakeHandler handler = new(_ => FakeHandler.Ok());
		using HttpSchemaResolver resolver = Web.Resolver(handler);

		LodeSchemaResolveResult result = await Web.AskAsync(resolver, "https://" + host + "/o.lode").ConfigureAwait(true);

		Assert.Equal(LodeSchemaResolveStatus.Blocked, result.Status);
		Assert.Empty(handler.Asked);
	}

	/// <summary>A local address that the list names is asked.</summary>
	/// <param name="listed">The entry of the list.</param>
	/// <param name="host">The host of the address.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-RESOLVE-012")]
	[InlineData("10.0.0.1", "10.0.0.1")]
	[InlineData("::1", "[::1]")]
	[InlineData("10.0.0.1", "[::ffff:10.0.0.1]")]
	public async Task ResolveAsync_ShouldAskAListedLocalAddress(string listed, string host)
	{
		using FakeHandler handler = new(_ => FakeHandler.Ok());
		using HttpSchemaResolver resolver = Web.Resolver(handler, [listed]);

		LodeSchemaResolveResult result = await Web.AskAsync(resolver, "https://" + host + "/o.lode").ConfigureAwait(true);

		Assert.Equal(LodeSchemaResolveStatus.Loaded, result.Status);
	}

	/// <summary>Plain http reaches a listed loopback address once it is turned on, and nothing else.</summary>
	/// <param name="host">The listed host.</param>
	/// <param name="on">Whether plain http is turned on.</param>
	/// <param name="expected">The status.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-RESOLVE-014")]
	[InlineData("127.0.0.1", false, LodeSchemaResolveStatus.Blocked)]
	[InlineData("127.0.0.1", true, LodeSchemaResolveStatus.Loaded)]
	[InlineData("10.0.0.1", true, LodeSchemaResolveStatus.Blocked)]
	[InlineData(Web.PUBLIC, true, LodeSchemaResolveStatus.Blocked)]
	public async Task ResolveAsync_ShouldAllowPlainHttpToLoopbackOnly(string host, bool on, LodeSchemaResolveStatus expected)
	{
		using FakeHandler handler = new(_ => FakeHandler.Ok());
		using HttpSchemaResolver resolver = Web.Resolver(handler, [host], on);

		LodeSchemaResolveResult result = await Web.AskAsync(resolver, "http://" + host + "/o.lode").ConfigureAwait(true);

		Assert.Equal(expected, result.Status);
	}

	/// <summary>A redirect to another host or to plain http is not followed.</summary>
	/// <param name="target">The target of the redirect.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-RESOLVE-015")]
	[InlineData("https://other.example.com/o.lode")]
	[InlineData("http://schemas.example.com/o.lode")]
	[InlineData("https://schemas.example.com:8443/o.lode")]
	[InlineData("//127.0.0.1/o.lode")]
	[InlineData("file:///etc/passwd")]
	public async Task ResolveAsync_ShouldNotFollowARedirectElsewhere(string target)
	{
		using FakeHandler handler = new(_ => FakeHandler.Redirect(target));
		using HttpSchemaResolver resolver = Web.Resolver(handler, [Web.HOST, "other.example.com", "127.0.0.1"]);

		LodeSchemaResolveResult result = await Web.AskAsync(resolver, ADDRESS).ConfigureAwait(true);

		Assert.Equal(LodeSchemaResolveStatus.Blocked, result.Status);
		Assert.Equal([ADDRESS], handler.Asked);
	}

	/// <summary>A redirect on the same host is followed, and endless ones end.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-RESOLVE-015")]
	public async Task ResolveAsync_ShouldFollowRedirectsOnTheSameHostUpToALimit()
	{
		using FakeHandler once = new(request => request.RequestUri?.AbsolutePath == "/o.lode" ? FakeHandler.Redirect("/next.lode") : FakeHandler.Ok());
		using FakeHandler always = new(_ => FakeHandler.Redirect("/o.lode"));
		using HttpSchemaResolver followed = Web.Resolver(once);
		using HttpSchemaResolver looped = Web.Resolver(always);

		LodeSchemaResolveResult result = await Web.AskAsync(followed, ADDRESS).ConfigureAwait(true);
		LodeSchemaResolveResult loop = await Web.AskAsync(looped, ADDRESS).ConfigureAwait(true);

		Assert.Equal("https://schemas.example.com/next.lode", result.Source);
		Assert.Equal(LodeSchemaResolveStatus.NotFound, loop.Status);
		Assert.InRange(always.Asked.Count, 2, 6);
	}

	/// <summary>No more than one byte above the limit is read, with or without a stated length.</summary>
	/// <param name="statedLength">The stated length, or -1 for none.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-RESOLVE-016")]
	[InlineData(-1)]
	[InlineData(10)]
	[InlineData(5000)]
	public async Task ResolveAsync_ShouldStopAtTheSizeLimit(int statedLength)
	{
		EndlessContentStream body = new();
		await using ConfiguredAsyncDisposable disposal = body.ConfigureAwait(true);
		using FakeHandler handler = new(_ =>
		{
			StreamContent content = new(body);
			content.Headers.ContentLength = statedLength < 0 ? null : statedLength;
			return FakeHandler.Response(content);
		});
		using HttpSchemaResolver resolver = Web.Resolver(handler);

		LodeSchemaResolveResult result = await Web.AskAsync(resolver, ADDRESS).ConfigureAwait(true);

		Assert.Equal(LodeSchemaResolveStatus.TooLarge, result.Status);
		Assert.InRange(body.BytesRead, 0, 1025);
	}

	/// <summary>A response that never ends is stopped at the time limit.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-RESOLVE-017")]
	public async Task ValidateReferencedAsync_ShouldEndAResponseThatStalls()
	{
		EndlessContentStream body = new(stalls: true);
		await using ConfiguredAsyncDisposable disposal = body.ConfigureAwait(true);
		using FakeHandler handler = new(_ => FakeHandler.Response(new StreamContent(body)));
		using HttpSchemaResolver resolver = Web.Resolver(handler);
		LodeSchemaOptions options = new() { SchemaResolver = resolver, Limits = new LodeLimits { ResolveTimeout = TimeSpan.FromMilliseconds(100) } };

		Task<LodeReadResult> validation = LodeSchema.ValidateReferencedAsync(
			"%schema \"https://schemas.example.com/o.lode#T\"\na: 1"u8.ToArray(), options, null, TestContext.Current.CancellationToken).AsTask();
		LodeReadResult result = await validation.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(["GBLD0025@1:9"], Schemas.Where(result.Diagnostics));
	}

	/// <summary>A fresh response is not asked for again, and a stale one is revalidated.</summary>
	/// <param name="cacheControl">The Cache-Control of the response.</param>
	/// <param name="requests">The requests of three loads.</param>
	/// <param name="condition">The condition of the second request, when there is one.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-RESOLVE-019")]
	[InlineData("max-age=60", 1, "")]
	[InlineData("no-cache", 3, "\"v1\"")]
	[InlineData("max-age=0", 3, "\"v1\"")]
	[InlineData("no-store, max-age=60", 3, "")]
	public async Task ResolveAsync_ShouldCacheAsTheResponseSays(string cacheControl, int requests, string condition)
	{
		using FakeHandler handler = new(request => Cacheable(request, cacheControl));
		using HttpSchemaResolver resolver = Web.Resolver(handler);

		LodeSchemaResolveResult first = await Web.AskAsync(resolver, ADDRESS).ConfigureAwait(true);
		LodeSchemaResolveResult second = await Web.AskAsync(resolver, ADDRESS).ConfigureAwait(true);
		LodeSchemaResolveResult small = await Web.AskAsync(resolver, ADDRESS, maxBytes: 4).ConfigureAwait(true);

		string sent = handler.Conditions.ElementAtOrDefault(1) ?? string.Empty;
		Assert.Equal(first.Content.ToArray(), second.Content.ToArray());
		Assert.Equal(condition, sent);
		Assert.Equal(requests, handler.Asked.Count);
		Assert.Equal(LodeSchemaResolveStatus.TooLarge, small.Status);
	}

	/// <summary>An entry of the list that is more than a host is refused.</summary>
	/// <param name="entry">The entry.</param>
	[Theory]
	[Trait("Case", "TC-RESOLVE-007")]
	[InlineData("schemas.example.com:443")]
	[InlineData("schemas.example.com/o.lode")]
	[InlineData("user@schemas.example.com")]
	[InlineData("https://schemas.example.com")]
	[InlineData("[::1]:80")]
	[InlineData("10.0.0.1:80")]
	[InlineData("*.example.com")]
	[InlineData("[10.0.0.1]")]
	[InlineData("")]
	public void Constructor_ShouldRefuseAnEntryThatIsNoHost(string entry)
	{
		HttpSchemaResolverOptions options = new();
		options.AllowedHosts.Add(entry);

		Assert.Throws<ArgumentException>(() => new HttpSchemaResolver(options));
	}

	/// <summary>A listed IPv6 address works with and without brackets.</summary>
	/// <param name="listed">The entry of the list.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-RESOLVE-012")]
	[InlineData("::1")]
	[InlineData("[::1]")]
	public async Task ResolveAsync_ShouldConnectToAListedIPv6Literal(string listed)
	{
		List<IPEndPoint> opened = [];
		using HttpSchemaResolver resolver = new(
			Web.Options([listed], static (_, _) => ValueTask.FromResult(Array.Empty<IPAddress>())),
			null,
			(endPoint, _) =>
			{
				opened.Add(endPoint);
				throw new System.Net.Sockets.SocketException();
			});

		await Web.AskAsync(resolver, "https://[::1]/o.lode").ConfigureAwait(true);

		Assert.Equal(new IPEndPoint(IPAddress.IPv6Loopback, 443), Assert.Single(opened));
	}

	/// <summary>Requests for one address that come together ask once.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-RESOLVE-019")]
	[SuppressMessage("Reliability", "CA2025:Ensure tasks using 'IDisposable' instances complete before the instances are disposed", Justification = "Every task is awaited before the resolver is disposed.")]
	public async Task ResolveAsync_ShouldAskOnceForRequestsThatComeTogether()
	{
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		using FakeHandler handler = new(_ => FakeHandler.Ok("type T: int")) { Gate = gate.Task };
		using HttpSchemaResolver resolver = Web.Resolver(handler);
		using CancellationTokenSource leaving = new();

		Task<LodeSchemaResolveResult> left = resolver.ResolveAsync(ADDRESS, null, 1024, leaving.Token).AsTask();
		Task<LodeSchemaResolveResult>[] staying = [.. Enumerable.Range(0, 4).Select(_ => Web.AskAsync(resolver, ADDRESS))];
		await leaving.CancelAsync().ConfigureAwait(true);
		gate.SetResult();
		LodeSchemaResolveResult[] results = await Task.WhenAll(staying).ConfigureAwait(true);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => left).ConfigureAwait(true);
		Assert.All(results, static result => Assert.Equal(LodeSchemaResolveStatus.Loaded, result.Status));
		Assert.Single(handler.Asked);
	}

	/// <summary>A request that all of its callers left is cancelled, and the next one asks again.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-RESOLVE-019")]
	public async Task ResolveAsync_ShouldAskAgainAfterEveryCallerLeft()
	{
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		using FakeHandler handler = new(_ => FakeHandler.Ok("type T: int")) { Gate = gate.Task };
		using HttpSchemaResolver resolver = Web.Resolver(handler);
		using CancellationTokenSource leaving = new();

		Task<LodeSchemaResolveResult> left = resolver.ResolveAsync(ADDRESS, null, 1024, leaving.Token).AsTask();
		await leaving.CancelAsync().ConfigureAwait(true);
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => left).ConfigureAwait(true);
		gate.SetResult();
		LodeSchemaResolveResult result = await Web.AskAsync(resolver, ADDRESS).ConfigureAwait(true);

		Assert.Equal(LodeSchemaResolveStatus.Loaded, result.Status);
	}

	/// <summary>The cache has a size in bytes.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-RESOLVE-019")]
	public async Task ResolveAsync_ShouldBoundTheBytesThatItKeeps()
	{
		byte[] body = new byte[4 * 1024 * 1024];
		using FakeHandler handler = new(_ =>
		{
			HttpResponseMessage response = FakeHandler.Response(new ByteArrayContent(body));
			response.Headers.CacheControl = CacheControlHeaderValue.Parse("max-age=60");
			return response;
		});
		using HttpSchemaResolver resolver = Web.Resolver(handler);

		await AskForAsync(resolver, addresses: 5, body.Length).ConfigureAwait(true);
		await Web.AskAsync(resolver, ADDRESS + "?0", maxBytes: body.Length).ConfigureAwait(true);

		Assert.Equal(6, handler.Asked.Count);
	}

	// Answers a conditional request with "not modified", and any other with a tagged schema.
	private static HttpResponseMessage Cacheable(HttpRequestMessage request, string cacheControl)
	{
		if (request.Headers.IfNoneMatch.Count > 0)
		{
			return new HttpResponseMessage(HttpStatusCode.NotModified);
		}

		HttpResponseMessage response = FakeHandler.Ok("type T: int");
		response.Headers.CacheControl = CacheControlHeaderValue.Parse(cacheControl);
		response.Headers.ETag = new EntityTagHeaderValue("\"v1\"");
		return response;
	}

	// Asks once for each of a number of addresses that differ in their query.
	private static async Task AskForAsync(HttpSchemaResolver resolver, int addresses, int maxBytes)
	{
		for (int index = 0; index < addresses; index++)
		{
			await Web.AskAsync(resolver, FormattableString.Invariant($"{ADDRESS}?{index}"), maxBytes: maxBytes).ConfigureAwait(true);
		}
	}
}
