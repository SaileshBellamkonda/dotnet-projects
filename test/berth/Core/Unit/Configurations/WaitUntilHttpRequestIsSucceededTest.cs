// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Unit.Configurations;

[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "Nested classes group the tests of one subject.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WaitUntilHttpRequestIsSucceededTest : IClassFixture<WaitUntilHttpRequestIsSucceededTest.HttpFixture>
{
	private const ushort HTTP_PORT = 80;

	private readonly IContainer _container;

	public WaitUntilHttpRequestIsSucceededTest(HttpFixture httpFixture)
	{
		ArgumentNullException.ThrowIfNull(httpFixture);

		_container = httpFixture.Container;
	}

	public static TheoryData<HttpWaitStrategy> HttpWaitStrategies { get; }
		=
		[
			new HttpWaitStrategy(),
			new HttpWaitStrategy().ForPort(HTTP_PORT),
			new HttpWaitStrategy().ForStatusCode(HttpStatusCode.OK),
			new HttpWaitStrategy().ForStatusCodeMatching(statusCode => HttpStatusCode.OK.Equals(statusCode)),
			new HttpWaitStrategy().ForResponseMessageMatching(response => Task.FromResult(response.IsSuccessStatusCode)),
			new HttpWaitStrategy().ForStatusCode(HttpStatusCode.MovedPermanently).ForStatusCodeMatching(statusCode => HttpStatusCode.OK.Equals(statusCode)),
		];

	[Theory]
	[MemberData(nameof(HttpWaitStrategies))]
	public async Task HttpWaitStrategyReceivesStatusCode(HttpWaitStrategy httpWaitStrategy)
	{
		ArgumentNullException.ThrowIfNull(httpWaitStrategy);

		bool succeeded = await httpWaitStrategy.UntilAsync(_container)
			.ConfigureAwait(true);

		Assert.True(succeeded);
	}

	[Fact]
	public async Task HttpWaitStrategySendsHeaders()
	{
		// Given
		const string username = "Aladdin";

		const string password = "open sesame";

		var httpHeaders = new Dictionary<string, string> { { "Connection", "keep-alive" } };

		HttpWaitStrategy httpWaitStrategy = new HttpWaitStrategy().WithBasicAuthentication(username, password).WithHeaders(httpHeaders);

		// When
		bool succeeded = await httpWaitStrategy.UntilAsync(_container)
			.ConfigureAwait(true);

		await Task.Delay(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		(string _, string? stderr) = await _container.GetLogsAsync(ct: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.True(succeeded);
		Assert.Contains("Authorization", stderr, StringComparison.Ordinal);
		Assert.Contains("QWxhZGRpbjpvcGVuIHNlc2FtZQ==", stderr, StringComparison.Ordinal);
		Assert.Contains(httpHeaders.First().Key, stderr, StringComparison.Ordinal);
		Assert.Contains(httpHeaders.First().Value, stderr, StringComparison.Ordinal);
	}

	[Fact]
	public async Task HttpWaitStrategySendsQueryString()
	{
		// Given
		const string path = "/health?ready=1&probe=startup";

		HttpWaitStrategy httpWaitStrategy = new HttpWaitStrategy().ForPath(path);

		// When
		bool succeeded = await httpWaitStrategy.UntilAsync(_container)
			.ConfigureAwait(true);

		await Task.Delay(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		(string _, string? stderr) = await _container.GetLogsAsync(ct: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.True(succeeded);
		Assert.Contains($"GET {path} HTTP/1.1", stderr, StringComparison.Ordinal);
	}

	[Fact]
	public async Task HttpWaitStrategyUsesCustomHttpClientHandler()
	{
		// Given
		var cookieContainer = new CookieContainer();
		cookieContainer.Add(new Cookie("Key1", "Value1", "/", _container.Hostname));

		using var httpMessageHandler = new HttpClientHandler();
		httpMessageHandler.CookieContainer = cookieContainer;

		HttpWaitStrategy httpWaitStrategy = new HttpWaitStrategy().UsingHttpMessageHandler(httpMessageHandler);

		// When
		bool succeeded = await httpWaitStrategy.UntilAsync(_container)
			.ConfigureAwait(true);

		await Task.Delay(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		(string _, string? stderr) = await _container.GetLogsAsync(ct: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.True(succeeded);
		Assert.Contains("Cookie", stderr, StringComparison.Ordinal);
		Assert.Contains("Key1=Value1", stderr, StringComparison.Ordinal);
	}

	[Fact]
	public async Task HttpWaitStrategyReusesCustomHttpClientHandler()
	{
		// Given
		using var httpMessageHandler = new HttpClientHandler();

		HttpWaitStrategy httpWaitStrategy = new HttpWaitStrategy().UsingHttpMessageHandler(httpMessageHandler);

		// When
		await httpWaitStrategy.UntilAsync(_container)
			.ConfigureAwait(true);

		Exception? exceptionOnSubsequentCall = await Record.ExceptionAsync(() => httpWaitStrategy.UntilAsync(_container))
			.ConfigureAwait(true);

		// Then
		Assert.Null(exceptionOnSubsequentCall);
	}

	[UsedImplicitly]
	public sealed class HttpFixture : IAsyncLifetime
	{
		public IContainer Container { get; } = new ContainerBuilder(CommonImages.Socat)
			.WithCommand("-v")
			.WithCommand($"TCP-LISTEN:{HTTP_PORT},crlf,reuseaddr,fork")
			.WithCommand("SYSTEM:'while read line; do [ -z \"$line\" ] && break; done; printf \"HTTP/1.1 200 OK\\nContent-Length: 0\\n\\n\"'")
			.WithPortBinding(HTTP_PORT, true)
			.WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request => request))
			.Build();

		public ValueTask InitializeAsync() => new(Container.StartAsync());

		public ValueTask DisposeAsync() => Container.DisposeAsync();
	}
}
