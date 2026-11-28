// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Workflow.Wasm.Selenium;

/// <summary>
/// What the host of the browser tests leaves behind when its start fails.
/// </summary>
/// <remarks>
/// The configuration of both hosts is process-wide, so a start that fails half way and is never disposed keeps the API
/// running and changes every test after it. The test watches the lifetime of the API it started, so no other process on the machine can change its result, and it needs no browser.
/// </remarks>
[Collection(nameof(WasmSeleniumCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WasmWorkflowHostLifecycleTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AHostThatFailsToStart_StopsTheApi_AndRemovesItsVariables()
	{
		Environment.SetEnvironmentVariable("WorkflowUi__BasePath", "not-a-path?");

		try
		{
			IHostApplicationLifetime? apiLifetime = null;

			Assert.ThrowsAny<Exception>(() => WasmWorkflowHost.Start(
				new FakeWorkflowStore(),
				new FakeWorkflowClient(),
				api => apiLifetime = api.Services.GetRequiredService<IHostApplicationLifetime>()));

			Assert.NotNull(apiLifetime);
			Assert.True(apiLifetime.ApplicationStopped.IsCancellationRequested, "The API that the failed start began is still running.");
			Assert.Null(Environment.GetEnvironmentVariable("Ui__RenderMode"));
		}
		finally
		{
			Environment.SetEnvironmentVariable("WorkflowUi__BasePath", null);
		}
	}
}
