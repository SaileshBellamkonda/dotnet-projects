// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Tests.Unit
{
	using System;
	using System.Collections.Generic;
	using System.Diagnostics.CodeAnalysis;
	using System.Linq;
	using System.Net;
	using System.Net.Http;
	using System.Threading.Tasks;

	using GoldBull.Berth.Builders;
	using GoldBull.Berth.Configurations;
	using GoldBull.Berth.Containers;
	using GoldBull.Berth.Testing;

	using JetBrains.Annotations;

	using Xunit;

	[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "Nested classes group the tests of one subject.")]
	[SuppressMessage("Design", "CA1062:Validate arguments of public methods", Justification = "xUnit and the code under test pass the arguments.")]
	[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
	public sealed class WaitUntilHttpRequestIsSucceededTest : IClassFixture<WaitUntilHttpRequestIsSucceededTest.HttpFixture>
	{
		private const ushort HttpPort = 80;

		private readonly IContainer _container;

		public WaitUntilHttpRequestIsSucceededTest(HttpFixture httpFixture)
		{
			_container = httpFixture.Container;
		}

		public static TheoryData<HttpWaitStrategy> HttpWaitStrategies { get; }
			= new TheoryData<HttpWaitStrategy>
			{
				new HttpWaitStrategy(),
				new HttpWaitStrategy().ForPort(HttpPort),
				new HttpWaitStrategy().ForStatusCode(HttpStatusCode.OK),
				new HttpWaitStrategy().ForStatusCodeMatching(statusCode => HttpStatusCode.OK.Equals(statusCode)),
				new HttpWaitStrategy().ForResponseMessageMatching(response => Task.FromResult(response.IsSuccessStatusCode)),
				new HttpWaitStrategy().ForStatusCode(HttpStatusCode.MovedPermanently).ForStatusCodeMatching(statusCode => HttpStatusCode.OK.Equals(statusCode)),
			};

		[Theory]
		[MemberData(nameof(HttpWaitStrategies))]
		public async Task HttpWaitStrategyReceivesStatusCode(HttpWaitStrategy httpWaitStrategy)
		{
			var succeeded = await httpWaitStrategy.UntilAsync(_container)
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

			var httpWaitStrategy = new HttpWaitStrategy().WithBasicAuthentication(username, password).WithHeaders(httpHeaders);

			// When
			var succeeded = await httpWaitStrategy.UntilAsync(_container)
				.ConfigureAwait(true);

			await Task.Delay(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken)
				.ConfigureAwait(true);

			var (_, stderr) = await _container.GetLogsAsync(ct: TestContext.Current.CancellationToken)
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

			var httpWaitStrategy = new HttpWaitStrategy().ForPath(path);

			// When
			var succeeded = await httpWaitStrategy.UntilAsync(_container)
				.ConfigureAwait(true);

			await Task.Delay(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken)
				.ConfigureAwait(true);

			var (_, stderr) = await _container.GetLogsAsync(ct: TestContext.Current.CancellationToken)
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

			var httpWaitStrategy = new HttpWaitStrategy().UsingHttpMessageHandler(httpMessageHandler);

			// When
			var succeeded = await httpWaitStrategy.UntilAsync(_container)
				.ConfigureAwait(true);

			await Task.Delay(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken)
				.ConfigureAwait(true);

			var (_, stderr) = await _container.GetLogsAsync(ct: TestContext.Current.CancellationToken)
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

			var httpWaitStrategy = new HttpWaitStrategy().UsingHttpMessageHandler(httpMessageHandler);

			// When
			await httpWaitStrategy.UntilAsync(_container)
				.ConfigureAwait(true);

			var exceptionOnSubsequentCall = await Record.ExceptionAsync(() => httpWaitStrategy.UntilAsync(_container))
				.ConfigureAwait(true);

			// Then
			Assert.Null(exceptionOnSubsequentCall);
		}

		[UsedImplicitly]
		public sealed class HttpFixture : IAsyncLifetime
		{
			public IContainer Container { get; } = new ContainerBuilder(CommonImages.Socat)
				.WithCommand("-v")
				.WithCommand($"TCP-LISTEN:{HttpPort},crlf,reuseaddr,fork")
				.WithCommand("SYSTEM:'while read line; do [ -z \"$line\" ] && break; done; printf \"HTTP/1.1 200 OK\\nContent-Length: 0\\n\\n\"'")
				.WithPortBinding(HttpPort, true)
				.WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request => request))
				.Build();

			public ValueTask InitializeAsync()
			{
				return new ValueTask(Container.StartAsync());
			}

			public ValueTask DisposeAsync()
			{
				return Container.DisposeAsync();
			}
		}
	}
}
