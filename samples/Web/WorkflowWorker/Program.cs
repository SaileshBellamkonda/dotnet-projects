// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Json;
using Microsoft.Extensions.FileProviders;

namespace GoldBull.Web.WorkflowWorker;

/// <summary>
/// A worker process's entry point: dispatches real workflows entirely over a remote <c>Workflow.Api</c>
/// deployment's store plane via <see cref="AddHttpWorkflowStore"/> — closing the loop <c>Web.WorkflowApi</c>
/// starts, with an API key rather than direct database access.
/// </summary>
internal sealed class Program
{
	[SuppressMessage("Style", "VSTHRD200:Use \"Async\" suffix for async methods", Justification = "Cannot suffix a Main function with Async")]
	private static async Task Main(string[] args)
	{
		IHost host = BuildHost(args);
		await host.RunAsync().ConfigureAwait(false);
	}

	/// <summary>Builds the worker from its configuration, without starting it, so that a test can run it too.</summary>
	/// <param name="args">The command line, which is a source of configuration.</param>
	/// <returns>The worker's host.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="args"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">A needed setting is missing.</exception>
	internal static IHost BuildHost(string[] args)
	{
		ArgumentNullException.ThrowIfNull(args);

		HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);

		WorkflowWorkerHostOptions options = builder.Configuration
			.GetSection(WorkflowWorkerHostOptions.SECTION_NAME)
			.Get<WorkflowWorkerHostOptions>() ?? new WorkflowWorkerHostOptions();

		if (options.BaseAddress is null || string.IsNullOrWhiteSpace(options.HubName) || string.IsNullOrWhiteSpace(options.ApiKey))
		{
			throw new InvalidOperationException(
				$"{WorkflowWorkerHostOptions.SECTION_NAME}:BaseAddress, :HubName, and :ApiKey are all required.");
		}

		// The worker creates its task hub at startup. That is on the admin plane, which takes a bearer token and not the
		// API key.
		string? adminToken = options.AdminToken;
		Action<HttpClient>? attachAdminToken = string.IsNullOrWhiteSpace(adminToken)
			? null
			: client => client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

		builder.Services.AddHttpWorkflowStore(
			store =>
			{
				store.BaseAddress = options.BaseAddress;
				store.HubName = options.HubName;
				store.ApiKey = options.ApiKey;
			},
			configureClient: attachAdminToken);
		builder.Services.AddWorkflowClient();

		// The connections of connections.json, whose tokens are read from environment variables when they are used. The file is put under every
		// other source, so that each of its settings can be overridden.
		using PhysicalFileProvider output = new(AppContext.BaseDirectory);
		builder.Configuration.Sources.Insert(0, new JsonConfigurationSource { FileProvider = output, Path = "connections.json", Optional = true });
		builder.Services.AddConnections(builder.Configuration);

		builder.Services.AddWorkflowWorker(worker => worker
			.AddAnnotatedWorkflowsFrom(typeof(EchoWorkflow))
			.AddAnnotatedWorkflowsFrom(typeof(PurchaseApprovalWorkflow))
			.AddConnectionSteps()
			.AddConnectionTestWorkflow()
			// The steps Rest/parcels/... of the embedded document, and RestPublished/... of what is published to the hub. Nothing
			// is published unless the API enables it (WorkflowApi:EnableConnectors and :EnableConnectorPublishing).
			.AddRestConnector(typeof(Program).Assembly, "Web.WorkflowWorker.parcels.json")
			.AddRestPublishedConnectors());
		builder.Services.AddHealthChecks().AddWorkflowWorkerHealthCheck("workflow-worker");

		return builder.Build();
	}
}
