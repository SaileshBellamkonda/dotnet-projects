// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Http;

/// <summary>A service that the Refit test calls.</summary>
internal interface IShapes
{
	[Post("/shapes")]
	Task Send([Body] Drawing drawing, CancellationToken cancellationToken);

	[Get("/shapes")]
	Task<Drawing> Read(CancellationToken cancellationToken);
}

/// <summary>
/// Tests of the Refit serializer and of the registration.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RegistrationTests
{
	/// <summary>Refit sends the compact text and binds the response.</summary>
	[Fact]
	[Trait("Case", "TC-HTTP-010")]
	public async Task Refit_ShouldSendAndBind()
	{
		using FakeHandler handler = new(() => FakeHandler.Answer(ClientTests.TEXT));
		using HttpClient client = handler.Client();
		IShapes shapes = RestService.ForGenerated<IShapes>(client, new RefitSettings(new LodeContentSerializer(new SampleContext())));
		Drawing drawing = new("wheel", new Circle(2.5));

		await shapes.Send(drawing, TestContext.Current.CancellationToken);
		Drawing read = await shapes.Read(TestContext.Current.CancellationToken);

		Assert.Equal((ClientTests.TEXT, "application/vnd.goldbull.lode"), (handler.Requests[0].Body, handler.Requests[0].ContentType));
		Assert.Equal(drawing, read);
	}

	/// <summary>No level of the log of a registered client holds a credential.</summary>
	[Fact]
	[Trait("Case", "TC-HTTP-011")]
	public async Task RegisteredClient_ShouldNotLogCredentials()
	{
		List<string> log = [];
		using FakeHandler handler = new(() =>
		{
			HttpResponseMessage response = FakeHandler.Answer(ClientTests.TEXT);
			response.Headers.TryAddWithoutValidation("Set-Cookie", "secret-set-cookie");
			return response;
		});
		ServiceCollection services = [];
		services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(new ListLoggerProvider(log)));
		services.AddHttpClient("shapes", client => client.BaseAddress = new Uri("https://api.example/"))
			.AddLode(new SampleContext())
			.ConfigurePrimaryHttpMessageHandler(() => handler);
		await using ServiceProvider provider = services.BuildServiceProvider();
		using HttpClient client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("shapes");
		using HttpRequestMessage request = new(HttpMethod.Get, "shapes");
		request.Headers.TryAddWithoutValidation("Authorization", "Bearer secret-authorization");
		request.Headers.TryAddWithoutValidation("Cookie", "secret-cookie");
		request.Headers.TryAddWithoutValidation("Proxy-Authorization", "Basic secret-proxy");

		using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken);

		Assert.NotEmpty(log);
		Assert.DoesNotContain(log, line => line.Contains("secret", StringComparison.Ordinal));
		Assert.Contains("application/vnd.goldbull.lode", handler.Requests[0].Accept, StringComparison.Ordinal);
		Assert.Equal(16777216, client.MaxResponseContentBufferSize);
	}

	/// <summary>What the client buffers is bounded by the limit of the context.</summary>
	[Fact]
	[Trait("Case", "TC-HTTP-007")]
	public async Task RegisteredClient_ShouldBufferNoMoreThanTheContextAllows()
	{
		ServiceCollection services = [];
		services.AddHttpClient("shapes").AddLode(new SampleContext(new LodeSerializerOptions { Limits = new LodeLimits { MaxDocumentBytes = 100 } }));
		await using ServiceProvider provider = services.BuildServiceProvider();

		using HttpClient client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("shapes");

		Assert.Equal(100, client.MaxResponseContentBufferSize);
	}

	/// <summary>A request names the Lode type once, however often the client was registered and whatever sends it.</summary>
	[Fact]
	[Trait("Case", "TC-HTTP-002")]
	public async Task RegisteredClient_ShouldAskForLodeOnce()
	{
		using FakeHandler handler = new(() => FakeHandler.Answer(ClientTests.TEXT));
		ServiceCollection services = [];
		SampleContext context = new();
		services.AddHttpClient("shapes", client => client.BaseAddress = new Uri("https://api.example/")).AddLode(context);
		services.AddHttpClient("shapes").AddLode(context).ConfigurePrimaryHttpMessageHandler(() => handler);
		await using ServiceProvider provider = services.BuildServiceProvider();
		using HttpClient client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("shapes");

		using HttpResponseMessage plain = await client.GetAsync(new Uri("shapes", UriKind.Relative), TestContext.Current.CancellationToken);
		await client.GetFromLodeAsync<Drawing>("shapes", context, TestContext.Current.CancellationToken);

		Assert.Equal(["application/vnd.goldbull.lode", "application/vnd.goldbull.lode"], handler.Requests.Select(r => r.Accept));
	}

	private sealed class ListLoggerProvider(List<string> log) : ILoggerProvider, ILogger
	{
		/// <inheritdoc/>
		public ILogger CreateLogger(string categoryName)
			=> this;

		/// <inheritdoc/>
		public void Dispose()
		{
		}

		/// <inheritdoc/>
		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull
		{
			lock (log)
			{
				log.Add(state.ToString() ?? string.Empty);
			}

			return null;
		}

		/// <inheritdoc/>
		public bool IsEnabled(LogLevel logLevel)
			=> true;

		/// <inheritdoc/>
		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
			lock (log)
			{
				log.Add(formatter(state, exception) + " " + state);
			}
		}
	}
}
