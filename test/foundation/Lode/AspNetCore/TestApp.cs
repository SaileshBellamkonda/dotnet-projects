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
	/// <summary>The media type of a Lode document.</summary>
	public const string LODE = "application/vnd.goldbull.lode";

	private readonly WebApplication _app;

	private TestApp(WebApplication app)
	{
		_app = app;
	}

	/// <summary>Gets the client that talks to the in-memory server.</summary>
	/// <value>A client bound to this application.</value>
	// StartAsync, the only way to make an application, sets this before it returns the instance.
	public HttpClient Client { get; private set; } = null!;

	/// <summary>Gets what the handlers were given.</summary>
	/// <value>The bound values and diagnostics, in the order of arrival.</value>
	public List<object> Received { get; } = [];

	/// <summary>Builds the application with its recording endpoints and starts it.</summary>
	/// <param name="configure">Changes the Lode options, or null.</param>
	/// <param name="map">Maps further endpoints, or null.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the running application.</returns>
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

	/// <summary>Gets the messages logged at warning level or above.</summary>
	/// <value>The formatted messages.</value>
	public IReadOnlyList<string> Logged => _log;

	/// <summary>Posts a text as the body of a request.</summary>
	/// <param name="path">The path of the endpoint.</param>
	/// <param name="body">The text of the body.</param>
	/// <param name="contentType">The content type, or null to send none.</param>
	/// <param name="accept">The Accept header, or null to send none.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response.</returns>
	public Task<HttpResponseMessage> PostAsync(string path, string body, string? contentType = LODE, string? accept = null)
		=> SendAsync(HttpMethod.Post, path, Content(Encoding.UTF8.GetBytes(body), contentType), accept);

	/// <summary>Sends a request to the application.</summary>
	/// <param name="method">The method of the request.</param>
	/// <param name="path">The path of the endpoint.</param>
	/// <param name="content">The body, or null.</param>
	/// <param name="accept">The Accept header, or null to send none.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the response.</returns>
	public async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, HttpContent? content = null, string? accept = null)
	{
		using HttpRequestMessage request = new(method, path) { Content = content };
		if (accept is not null)
		{
			request.Headers.TryAddWithoutValidation("Accept", accept);
		}

		return await Client.SendAsync(request, Xunit.TestContext.Current.CancellationToken);
	}

	/// <summary>Makes a body from bytes.</summary>
	/// <param name="body">The bytes to send.</param>
	/// <param name="contentType">The content type, or null to send none.</param>
	/// <returns>The body with its content type.</returns>
	public static ByteArrayContent Content(byte[] body, string? contentType)
	{
		ByteArrayContent content = new(body);
		if (contentType is not null)
		{
			content.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);
		}

		return content;
	}

	/// <inheritdoc/>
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
			=> null;

		/// <inheritdoc/>
		public bool IsEnabled(LogLevel logLevel)
			=> logLevel >= LogLevel.Warning;

		/// <inheritdoc/>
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
