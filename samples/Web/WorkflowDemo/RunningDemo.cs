// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Web.WorkflowDemo;

/// <summary>The started demo.</summary>
/// <param name="api">The started web app of the REST API and the workers.</param>
/// <param name="ui">The started web app of the screens.</param>
internal sealed class RunningDemo(WebApplication api, WebApplication ui) : IAsyncDisposable
{
	/// <summary>Gets the web app of the REST API and the workers.</summary>
	public WebApplication Api { get; } = api;

	/// <summary>Gets the web app of the screens.</summary>
	public WebApplication Ui { get; } = ui;

	/// <summary>Gets the address the UI app listens on.</summary>
	public Uri UiAddress => new(Ui.Urls.First());

	/// <summary>Gets the address the API app listens on.</summary>
	/// <value>With the port it was given when the configured address asked for any.</value>
	public Uri ApiAddress => new(Api.Urls.First());

	/// <summary>Waits until the process is asked to stop, or either app stops by itself, then stops both.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that completes when both apps have stopped.</returns>
	public async Task WaitForShutdownAsync(CancellationToken cancellationToken = default)
	{
		Task apiStopped = Api.WaitForShutdownAsync(cancellationToken);
		Task uiStopped = Ui.WaitForShutdownAsync(cancellationToken);
		await Task.WhenAny(apiStopped, uiStopped).ConfigureAwait(false);
		Ui.Lifetime.StopApplication();
		Api.Lifetime.StopApplication();
		await Task.WhenAll(apiStopped, uiStopped).ConfigureAwait(false);
	}

	/// <summary>Stops the demo and removes the database container it started.</summary>
	/// <returns>A task that completes when everything is gone.</returns>
	public async ValueTask DisposeAsync()
	{
		// The screens first, then the API, whose disposal removes the database.
		await StopAsync(Ui).ConfigureAwait(false);
		await Ui.DisposeAsync().ConfigureAwait(false);
		await StopAsync(Api).ConfigureAwait(false);
		await Api.DisposeAsync().ConfigureAwait(false);
	}

	// Waiting for the shutdown already stops an app, and a hosted service is not stopped twice.
	private static Task StopAsync(WebApplication app)
		=> app.Lifetime.ApplicationStopped.IsCancellationRequested ? Task.CompletedTask : app.StopAsync();
}
