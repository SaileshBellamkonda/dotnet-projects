// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.NetworkInformation;

namespace GoldBull.Apps.Workflow.Server.Selenium;

/// <summary>
/// What the host of the browser tests leaves behind when its start fails.
/// </summary>
/// <remarks>
/// The configuration of both hosts is process-wide, so a start that fails half way and is never disposed keeps the API
/// running and changes every test after it. The test asks the operating system which ports listen, which needs no browser.
/// </remarks>
[Collection(nameof(SeleniumWorkflowCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WorkflowHostLifecycleTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AHostThatFailsToStart_StopsTheApi_AndRemovesItsVariables()
	{
		Environment.SetEnvironmentVariable("WorkflowUi__BasePath", "not-a-path?");

		try
		{
			HashSet<string> before = Listening();

			Assert.ThrowsAny<Exception>(() => WorkflowHost.Start(new FakeWorkflowStore(), new FakeWorkflowClient()));

			Assert.Null(Environment.GetEnvironmentVariable("Ui__RenderMode"));
			await AssertNothingNewListeningAsync(before).ConfigureAwait(true);
		}
		finally
		{
			Environment.SetEnvironmentVariable("WorkflowUi__BasePath", null);
		}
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
