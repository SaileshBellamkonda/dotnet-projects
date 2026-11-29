// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

namespace GoldBull.Ui.ShellApp.Selenium;

/// <summary>
/// Stands in for the workflow API: it answers the discovery document of the hub <c>default</c> with every screen
/// available, and records the credential of each call. Or, as <see cref="StartUnavailable"/>, an API that refuses every
/// call at once.
/// </summary>
internal sealed class StubWorkflowApi : IAsyncDisposable
{
	private readonly WebApplication _app;
	private readonly ConcurrentQueue<string> _authorizations;

	private StubWorkflowApi(WebApplication app, ConcurrentQueue<string> authorizations)
	{
		_app = app;
		_authorizations = authorizations;
		BaseAddress = new Uri(app.Urls.First());
	}

	/// <summary>Gets the address of the stub.</summary>
	public Uri BaseAddress { get; }

	/// <summary>Gets the <c>Authorization</c> header of every call so far, empty for a call without one.</summary>
	public IReadOnlyCollection<string> Authorizations => _authorizations;

	/// <summary>Starts the stub on a port of its own. Start it before the host, whose settings are process-wide.</summary>
	/// <returns>The running stub.</returns>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The returned stub owns the application.")]
	public static StubWorkflowApi Start()
	{
		WebApplicationBuilder builder = WebApplication.CreateBuilder();
		builder.WebHost.UseUrls("http://127.0.0.1:0");
		builder.Logging.ClearProviders();
		WebApplication app = builder.Build();
		ConcurrentQueue<string> authorizations = new();

		app.MapGet("/v1/api/default", (HttpRequest request) =>
		{
			authorizations.Enqueue(request.Headers.Authorization.ToString());

			return Results.Json(new
			{
				taskHub = "default",
				features = new Dictionary<string, bool>(StringComparer.Ordinal) { ["workflow.query"] = true, ["entity.query"] = true },
				authorized = new Dictionary<string, bool>(StringComparer.Ordinal) { ["workflow.workflows.list"] = true, ["workflow.entities.read"] = true },
			});
		});

		app.Start();

		return new StubWorkflowApi(app, authorizations);
	}

	/// <summary>
	/// Starts a stub that answers every call with <c>503</c> at once: an API that is down, without the wait that a
	/// connection to an address nobody listens on can mean (some networks drop such packets instead of refusing them).
	/// </summary>
	/// <returns>The running stub.</returns>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The returned stub owns the application.")]
	public static StubWorkflowApi StartUnavailable()
	{
		WebApplicationBuilder builder = WebApplication.CreateBuilder();
		builder.WebHost.UseUrls("http://127.0.0.1:0");
		builder.Logging.ClearProviders();
		WebApplication app = builder.Build();
		app.MapFallback(static () => Results.StatusCode(StatusCodes.Status503ServiceUnavailable));
		app.Start();

		return new StubWorkflowApi(app, new ConcurrentQueue<string>());
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => _app.DisposeAsync();
}
