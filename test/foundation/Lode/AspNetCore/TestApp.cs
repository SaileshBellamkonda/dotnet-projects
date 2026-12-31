// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;

using Microsoft.Extensions.Logging;

namespace GoldBull.Lode.AspNetCore;

/// <summary>
/// An application in an in-memory server, with endpoints that record what their handlers received.
/// </summary>
internal sealed class TestApp : IAsyncDisposable
{
	public const string LODE = "application/vnd.goldbull.lode";

	private readonly WebApplication _app;

	private TestApp(WebApplication app)
	{
		_app = app;
	}

	// Set by StartAsync, the only way to make an application, once the server runs.
	public HttpClient Client { get; private set; } = null!;

	public List<object> Received { get; } = [];

	public static async Task<TestApp> StartAsync(Action<LodeAspNetCoreOptions>? configure = null, Action<WebApplication, TestApp>? map = null)
	{
		WebApplicationBuilder builder = WebApplication.CreateBuilder();
		builder.WebHost.UseTestServer();
		builder.Logging.ClearProviders();
		List<string> log = [];
		builder.Logging.AddProvider(new ListLoggerProvider(log));
		builder.Services.AddLode(new SampleContext(), configure);
		WebApplication app = builder.Build();
		TestApp test = new(app);
		app.MapPost("/drawings", (LodeBody<Drawing> body) => test.Handle(body.Value, body.Diagnostics));
		app.MapPost("/full", (LodeBody<Number> body) => test.Handle(body.Value, body.Diagnostics))
			.WithLodeOptions(o => o.Profile = LodeProfile.Full);
		app.MapPost("/numbers", (LodeBody<Numbers> body) => test.Handle(body.Value, body.Diagnostics));
		app.MapPost("/small", (LodeBody<Number> body) => test.Handle(body.Value, body.Diagnostics))
			.WithLodeOptions(o => o.Limits = new LodeLimits { MaxDocumentBytes = 16 });
		app.MapGet("/drawing", () => LodeResults.Ok(new Drawing("wheel", new Circle(2.5))));
		app.MapPost("/fewer", (LodeBody<Numbers> body) => test.Handle(body.Value, body.Diagnostics))
			.WithLodeOptions(o => o.Limits = new LodeLimits { MaxNodes = 1000000, MaxDocumentBytes = 2000000 });
		app.MapPost("/larger", (LodeBody<Numbers> body) => test.Handle(body.Value, body.Diagnostics))
			.WithLodeOptions(o =>
			{
				o.Limits = new LodeLimits { MaxNodes = 200000, MaxDocumentBytes = 2000000 };
				o.AllowLargerRequests = true;
			});
		map?.Invoke(app, test);
		await app.StartAsync(Xunit.TestContext.Current.CancellationToken);
		test._log = log;
		test.Client = app.GetTestClient();
		return test;
	}

	private List<string> _log = [];

	public IReadOnlyList<string> Logged => _log;

	public Task<HttpResponseMessage> PostAsync(string path, string body, string? contentType = LODE, string? accept = null)
		=> SendAsync(HttpMethod.Post, path, Content(Encoding.UTF8.GetBytes(body), contentType), accept);

	public async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, HttpContent? content = null, string? accept = null)
	{
		using HttpRequestMessage request = new(method, path) { Content = content };
		if (accept is not null)
		{
			request.Headers.TryAddWithoutValidation("Accept", accept);
		}

		return await Client.SendAsync(request, Xunit.TestContext.Current.CancellationToken);
	}

	public static ByteArrayContent Content(byte[] body, string? contentType)
	{
		ByteArrayContent content = new(body);
		if (contentType is not null)
		{
			content.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);
		}

		return content;
	}

	public async ValueTask DisposeAsync()
	{
		Client.Dispose();
		await _app.DisposeAsync();
	}

	private string Handle(object value, IReadOnlyList<LodeDiagnostic> diagnostics)
	{
		Received.Add(value);
		Received.AddRange(diagnostics.Cast<object>());
		return "handled";
	}

	private sealed class ListLoggerProvider(List<string> log) : ILoggerProvider, ILogger
	{
		public ILogger CreateLogger(string categoryName)
			=> this;

		public void Dispose()
		{
		}

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull
			=> null;

		public bool IsEnabled(LogLevel logLevel)
			=> logLevel >= LogLevel.Warning;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
			if (IsEnabled(logLevel))
			{
				lock (log)
				{
					log.Add(formatter(state, exception));
				}
			}
		}
	}
}
