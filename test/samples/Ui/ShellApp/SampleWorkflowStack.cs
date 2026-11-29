// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.Ui.ShellApp.Selenium;

/// <summary>
/// The workflow side of the approval demo, as it is run by hand: PostgreSQL with the workflow schema, the sample workflow
/// API on a local port, set up as by its "approvals demo" launch profile, and the sample worker running over that API.
/// The API checks every token, those of the given identity provider; the worker holds an API key for the store and a
/// token of that provider to create its task hub.
/// </summary>
internal sealed class SampleWorkflowStack : IAsyncDisposable
{
	// Not the user who signs in: whoever decides an approval must be told apart from what provisioned the hub.
	private const string WORKER_SUBJECT = "workflow-worker-service";

	private readonly PostgreSqlContainerFixture _database;
	private readonly WebApplicationFactory<Web.WorkflowApi.Program> _api;
	private readonly IHost _worker;

	private SampleWorkflowStack(PostgreSqlContainerFixture database, WebApplicationFactory<Web.WorkflowApi.Program> api, IHost worker)
	{
		_database = database;
		_api = api;
		_worker = worker;
	}

	/// <summary>Gets the address of the sample workflow API.</summary>
	public Uri ApiAddress => _api.ClientOptions.BaseAddress;

	/// <summary>Gets a client of the task hub the sample worker serves.</summary>
	public IWorkflowClient Client => _worker.Services.GetRequiredService<IWorkflowClient>();

	/// <summary>Gets the approvals of the task hub, read as the worker reaches them.</summary>
	public IWorkflowApprovalStore Approvals => (IWorkflowApprovalStore)_worker.Services.GetRequiredService<IWorkflowStore>();

	/// <summary>Starts the database, the API and the worker.</summary>
	/// <param name="identityProvider">The provider whose tokens the API accepts.</param>
	/// <param name="cancellationToken">A token to stop waiting.</param>
	/// <returns>The running stack.</returns>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The returned stack owns what is created here.")]
	public static async Task<SampleWorkflowStack> StartAsync(ShellIdentityProvider identityProvider, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(identityProvider);

		PostgreSqlContainerFixture database = new();
		WebApplicationFactory<Web.WorkflowApi.Program>? api = null;
		IHost? worker = null;

		try
		{
			await database.InitializeAsync().ConfigureAwait(false);

			string apiKey = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
			api = StartApi(database.ConnectionString, identityProvider.Authority, apiKey);

			string adminToken = await identityProvider.RequestServiceTokenAsync(WORKER_SUBJECT, "workflow.admin", cancellationToken).ConfigureAwait(false);
			worker = Web.WorkflowWorker.Program.BuildHost(
			[
				$"--WorkflowWorker:BaseAddress={api.ClientOptions.BaseAddress.AbsoluteUri}",
				"--WorkflowWorker:HubName=default",
				$"--WorkflowWorker:ApiKey={apiKey}",
				$"--WorkflowWorker:AdminToken={adminToken}",
			]);
			// Starting creates the task hub, through the API, and then takes up work.
			await worker.StartAsync(cancellationToken).ConfigureAwait(false);

			return new SampleWorkflowStack(database, api, worker);
		}
		catch
		{
			// What a start that failed began is stopped, the container last, before the failure goes on.
			worker?.Dispose();

			if (api is not null)
			{
				await api.DisposeAsync().ConfigureAwait(false);
			}

			await database.DisposeAsync().ConfigureAwait(false);
			throw;
		}
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		try
		{
			await _worker.StopAsync(CancellationToken.None).ConfigureAwait(false);
		}
		finally
		{
			_worker.Dispose();

			try
			{
				await _api.DisposeAsync().ConfigureAwait(false);
			}
			finally
			{
				await _database.DisposeAsync().ConfigureAwait(false);
			}
		}
	}

	// The sample reads its configuration before a factory can add a source of its own, so it arrives as environment
	// variables. They are removed once the API has read them: the shell sample reads a section of the same name.
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The returned stack owns the factory.")]
	private static WebApplicationFactory<Web.WorkflowApi.Program> StartApi(string connectionString, Uri authority, string apiKey)
	{
		Dictionary<string, string> variables = new(StringComparer.Ordinal)
		{
			["ASPNETCORE_ENVIRONMENT"] = "Development",
			["WorkflowApi__TaskHubs__default__ConnectionString"] = connectionString,
			["WorkflowApi__Authentication__Authority"] = authority.AbsoluteUri,
			["WorkflowApi__Authentication__Audience"] = ShellIdentityProvider.AUDIENCE,
			// The local provider speaks plain HTTP.
			["WorkflowApi__Authentication__RequireHttpsMetadata"] = "false",
			["WorkflowApi__Authentication__ApiKeys__0__Key"] = apiKey,
			["WorkflowApi__Authentication__ApiKeys__0__Scopes"] = "workflow.store",
			["WorkflowApi__EnableStore"] = "true",
			["WorkflowApi__EnableAdmin"] = "true",
			["WorkflowApi__EnableApprovals"] = "true",
			["Approvals__DemoGroup"] = "demo-approvers",
		};

		foreach ((string name, string value) in variables)
		{
			Environment.SetEnvironmentVariable(name, value);
		}

		try
		{
			WebApplicationFactory<Web.WorkflowApi.Program> api = new();
			api.UseKestrel(0);
			api.StartServer();

			return api;
		}
		finally
		{
			foreach (string name in variables.Keys)
			{
				Environment.SetEnvironmentVariable(name, null);
			}
		}
	}
}
