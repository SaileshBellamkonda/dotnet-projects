// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.AspNetCore.TestHost;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Tests what disposing the two API factories does to the environment variables they configure their host with.
/// </summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ApiFactoryEnvironmentRestoreTests
{
	private const string ENVIRONMENT_VARIABLE = "ASPNETCORE_ENVIRONMENT";
	private const string SETTING_VARIABLE = "WorkflowApi__Authentication__DisableAuthorization";

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Dispose_RestoresTheValuesTheVariablesHadBefore(bool kestrel)
	{
		string? environment = Environment.GetEnvironmentVariable(ENVIRONMENT_VARIABLE);
		string? setting = Environment.GetEnvironmentVariable(SETTING_VARIABLE);
		try
		{
			Environment.SetEnvironmentVariable(ENVIRONMENT_VARIABLE, "Staging");
			Environment.SetEnvironmentVariable(SETTING_VARIABLE, "false");

			using (WebApplicationFactory<Program> factory = CreateFactory(kestrel))
			{
				Assert.Equal("Development", Environment.GetEnvironmentVariable(ENVIRONMENT_VARIABLE));
				Assert.Equal("true", Environment.GetEnvironmentVariable(SETTING_VARIABLE));
			}

			Assert.Equal("Staging", Environment.GetEnvironmentVariable(ENVIRONMENT_VARIABLE));
			Assert.Equal("false", Environment.GetEnvironmentVariable(SETTING_VARIABLE));
		}
		finally
		{
			Environment.SetEnvironmentVariable(ENVIRONMENT_VARIABLE, environment);
			Environment.SetEnvironmentVariable(SETTING_VARIABLE, setting);
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Dispose_StopsTheHostBeforeItRestoresTheVariables(bool kestrel)
	{
		using WebApplicationFactory<Program> factory = CreateFactory(kestrel);
		string? seenWhileStopping = null;
		StopObserver observer = new(() => seenWhileStopping = Environment.GetEnvironmentVariable(SETTING_VARIABLE));
		WebApplicationFactory<Program> hosted = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(
			services => services.AddSingleton<IHostedService>(observer)));
		using HttpClient client = hosted.CreateClient();

		factory.Dispose();

		Assert.Equal("true", seenWhileStopping);
	}

	private static WebApplicationFactory<Program> CreateFactory(bool kestrel) => kestrel
		? new KestrelApiFactory(new IdRecordingWorkflowStore(), new FakeWorkflowClient(), HttpProtocols.Http1)
		: new WorkflowApiFactory(WorkflowApiFactory.UnsecuredSettings());

	/// <summary>Runs an action when the host stops.</summary>
	private sealed class StopObserver(Action observe) : IHostedService
	{
		public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

		public Task StopAsync(CancellationToken cancellationToken)
		{
			observe();
			return Task.CompletedTask;
		}
	}
}
