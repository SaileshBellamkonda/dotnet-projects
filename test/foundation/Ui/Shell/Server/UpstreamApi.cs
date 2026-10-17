// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Logging;

namespace GoldBull.Ui.Shell.Server;

/// <summary>
/// A downstream API on a local port that records what reaches it.
/// </summary>
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The returned API owns the application.")]
internal sealed class UpstreamApi : IAsyncDisposable
{
	private readonly WebApplication _app;

	private UpstreamApi(WebApplication app) => _app = app;

	/// <summary>Gets the base address of the API.</summary>
	public Uri Address { get; private set; } = new("http://127.0.0.1/");

	/// <summary>Gets the requests that arrived: their path with query and their headers.</summary>
	public ConcurrentQueue<(string Target, Dictionary<string, string> Headers)> Requests { get; } = new();

	/// <summary>Gets or sets how long a stream waits between its two events; without a value it waits for <see cref="Release"/>.</summary>
	public TimeSpan? StreamPause { get; set; }

	/// <summary>Gets what lets a stream send its second event.</summary>
	public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

	/// <summary>Starts the API.</summary>
	/// <returns>The started API.</returns>
	public static async Task<UpstreamApi> StartAsync()
	{
		WebApplicationBuilder builder = WebApplication.CreateBuilder();
		builder.WebHost.UseUrls("http://127.0.0.1:0");
		builder.Logging.ClearProviders();

		WebApplication app = builder.Build();
		UpstreamApi api = new(app);

		app.Use(async (context, next) =>
		{
			api.Requests.Enqueue((
				context.Features.Get<IHttpRequestFeature>()!.RawTarget,
				context.Request.Headers.ToDictionary(static header => header.Key, static header => header.Value.ToString(), StringComparer.OrdinalIgnoreCase)));
			await next(context).ConfigureAwait(false);
		});

		app.Map("/api/page", static (HttpContext context) =>
		{
			context.Response.Headers["X-Total-Count"] = "42";
			context.Response.Headers["X-Next-Sequence"] = "7";
			context.Response.Headers.Location = "/api/items/1";
			context.Response.Headers.SetCookie = "stolen=1; path=/";
			context.Response.Headers.AccessControlAllowOrigin = "*";
			context.Response.Headers["Clear-Site-Data"] = "\"cookies\"";
			return Results.Text("page", statusCode: StatusCodes.Status201Created);
		});

		// A redirect that names an address only the host of the application can reach.
		app.Map("/api/moved", static (HttpContext context) =>
		{
			context.Response.StatusCode = StatusCodes.Status302Found;
			context.Response.Headers.Location = "http://internal.example/x";
			context.Response.Headers["Refresh"] = "0; url=http://internal.example/x";
			context.Response.Headers.ContentLocation = "http://internal.example/x";
			context.Response.Headers.ETag = "\"v1\"";
			context.Response.ContentType = "text/plain";
			return context.Response.WriteAsync("moved", context.RequestAborted);
		});

		app.Map("/api/stream", async (HttpContext context) =>
		{
			context.Response.ContentType = "text/event-stream";
			await context.Response.WriteAsync("data: first\n\n", context.RequestAborted).ConfigureAwait(false);
			await context.Response.Body.FlushAsync(context.RequestAborted).ConfigureAwait(false);

			Task pause = api.StreamPause is { } delay ? Task.Delay(delay, context.RequestAborted) : api.Release.Task.WaitAsync(context.RequestAborted);
			await pause.ConfigureAwait(false);

			await context.Response.WriteAsync("data: second\n\n", context.RequestAborted).ConfigureAwait(false);
		});

		// Answers nothing, not even headers, until it is released.
		app.Map("/api/silent", async (HttpContext context) =>
		{
			await api.Release.Task.WaitAsync(context.RequestAborted).ConfigureAwait(false);
			return Results.Text("ok");
		});
		app.Map("/api/{**rest}", static () => Results.Text("ok"));

		await app.StartAsync(Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
		api.Address = new Uri(new Uri(app.Urls.First()), "/api/");

		return api;
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		Release.TrySetResult();
		await _app.DisposeAsync().ConfigureAwait(true);
	}
}
