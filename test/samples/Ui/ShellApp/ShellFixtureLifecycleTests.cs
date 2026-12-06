// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.NetworkInformation;

namespace GoldBull.Ui.ShellApp.Selenium;

/// <summary>
/// What the fixtures of the browser tests leave behind when a test is over, or when the start of one fails.
/// </summary>
/// <remarks>
/// The configuration of the sample is process-wide, so a host that does not give its variables back changes the next test,
/// and a stack that fails half way and is never disposed keeps its database container and its API running. The tests ask
/// the operating system which ports listen, which needs no browser.
/// </remarks>
[Collection(nameof(ShellBrowserCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class ShellFixtureLifecycleTests
{
	private const string PREVIOUS_VALUE = "left-by-another-test";

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ADisposedHost_GivesTheVariablesBackAsTheyWere()
	{
		Environment.SetEnvironmentVariable("Ui__UseFontCdn", PREVIOUS_VALUE);

		try
		{
			ShellAppHost host = ShellAppHost.Start(UiRenderMode.Server);
			await host.DisposeAsync().ConfigureAwait(true);

			Assert.Equal(PREVIOUS_VALUE, Environment.GetEnvironmentVariable("Ui__UseFontCdn"));
			Assert.Null(Environment.GetEnvironmentVariable("Ui__RenderMode"));
		}
		finally
		{
			Environment.SetEnvironmentVariable("Ui__UseFontCdn", null);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AHostThatFailsToStart_GivesTheVariablesBack_AndLeavesNothingListening()
	{
		Environment.SetEnvironmentVariable("Ui__UseFontCdn", PREVIOUS_VALUE);
		Environment.SetEnvironmentVariable("WorkflowUi__BasePath", "not-a-path?");

		try
		{
			HashSet<string> before = Listening();

			Assert.ThrowsAny<Exception>(() => ShellAppHost.Start(UiRenderMode.Server));

			Assert.Equal(PREVIOUS_VALUE, Environment.GetEnvironmentVariable("Ui__UseFontCdn"));
			Assert.Null(Environment.GetEnvironmentVariable("Ui__RenderMode"));
			await AssertNothingNewListeningAsync(before).ConfigureAwait(true);
		}
		finally
		{
			Environment.SetEnvironmentVariable("Ui__UseFontCdn", null);
			Environment.SetEnvironmentVariable("WorkflowUi__BasePath", null);
		}
	}

	[Fact]
	[Trait("Category", "Docker")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AStackThatFailsToStart_StopsTheDatabaseAndTheApi()
	{
		DockerEngineStatus engine = await DockerEngineProbe.CheckAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.SkipUnless(engine.IsAvailable, engine.Reason ?? "No Docker engine answers.");

		// The first container of a process also starts the resource reaper of the container library, whose published port
		// stays open until the process ends. One is started before the ports are counted.
		PostgreSqlContainerFixture first = new();
		await using (first.ConfigureAwait(true))
		{
			await first.InitializeAsync().ConfigureAwait(true);
		}

		await using ShellIdentityProvider provider = ShellIdentityProvider.Start();
		HashSet<string> before = Listening();
		using CancellationTokenSource canceled = new();
		await canceled.CancelAsync().ConfigureAwait(true);

		// The database and the API are up by the time the token is asked for.
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SampleWorkflowStack.StartAsync(provider, canceled.Token)).ConfigureAwait(true);

		await AssertNothingNewListeningAsync(before).ConfigureAwait(true);
	}

	private static HashSet<string> Listening()
		=> [.. IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Select(static endpoint => endpoint.ToString())];

	// A port that was closed a moment ago may still be listed for a moment.
	private static async Task AssertNothingNewListeningAsync(HashSet<string> before)
	{
		HashSet<string> added = [];

		for (int attempt = 0; attempt < 20; attempt++)
		{
			added = [.. Listening().Except(before)];

			if (added.Count == 0)
			{
				return;
			}

			await Task.Delay(TimeSpan.FromMilliseconds(250), TestContext.Current.CancellationToken).ConfigureAwait(true);
		}

		Assert.Empty(added);
	}
}
