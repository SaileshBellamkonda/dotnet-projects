// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Workflow.Api;
using GoldBull.Workflow.Engine;

using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;

using Npgsql;

namespace GoldBull.Ui.DashboardHost.Selenium;

/// <summary>
/// An identity provider, PostgreSQL, the sample workflow API with two task hubs and name restrictions from the token, a
/// sample worker on each hub and instances whose identifiers say who may see them.
/// </summary>
internal sealed class SecurityStack : IAsyncDisposable
{
	/// <summary>The claim of an access token that names the workflows its holder may see.</summary>
	public const string NAMES_CLAIM = "workflow_names";

	public const string HUB = "default";
	public const string OTHER_HUB = "payroll";
	public const string ALLOWED_INSTANCE = "echo-allowed-1";
	public const string HIDDEN_INSTANCE = "purchase-hidden-1";
	public const string OTHER_HUB_INSTANCE = "payroll-hidden-1";
	public const string ISSUER = "https://local-test-idp";

	private const string AUDIENCE = "default-api";

	private readonly Stack<IAsyncDisposable> _started = new();

	private SecurityStack()
	{
	}

	public LocalTestIdentityProvider IdentityProvider { get; private set; } = null!;

	public Uri Authority { get; private set; } = null!;

	public Uri ApiAddress { get; private set; } = null!;

	public string ConnectionString { get; private set; } = null!;

	/// <summary>Signs the next browser in as a user whose access token names the workflows it may see.</summary>
	/// <param name="subject">The subject.</param>
	/// <param name="names">The name patterns of the token.</param>
	/// <param name="hubs">The task hubs of the token; empty for every hub.</param>
	public void UseUser(string subject, string names, string hubs = "")
	{
		IdentityProvider.Subject = subject;
		IdentityProvider.DisplayName = subject;
		IdentityProvider.AccessTokenClaims = hubs.Length == 0
			? [new(NAMES_CLAIM, names)]
			: [new(NAMES_CLAIM, names), new("workflow_hub", hubs)];
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The returned stack owns what is created here; a failure disposes it in the catch.")]
	public static async Task<SecurityStack> StartAsync(CancellationToken cancellationToken)
	{
		SecurityStack stack = new();

		try
		{
			await stack.StartAllAsync(cancellationToken).ConfigureAwait(false);

			return stack;
		}
		catch
		{
			await stack.DisposeAsync().ConfigureAwait(false);
			throw;
		}
	}

	public async ValueTask DisposeAsync()
	{
		// In the reverse of the order they started in: the database goes last.
		while (_started.TryPop(out IAsyncDisposable? started))
		{
			await started.DisposeAsync().ConfigureAwait(false);
		}
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "What is created is pushed on the stack, which disposes it.")]
	private async Task StartAllAsync(CancellationToken cancellationToken)
	{
		PostgreSqlContainerFixture database = new();
		_started.Push(database);
		await database.InitializeAsync().ConfigureAwait(false);
		ConnectionString = database.ConnectionString;
		await ApplyDashboardsSchemaAsync(cancellationToken).ConfigureAwait(false);

		RSA signingKey = RSA.Create(2048);
		_started.Push(new Disposed(signingKey));
		IdentityProvider = new LocalTestIdentityProvider();
		_started.Push(IdentityProvider);
		Authority = IdentityProvider.StartOnRealKestrelServer(new RsaSecurityKey(signingKey) { KeyId = "test-key" }, ISSUER, AUDIENCE);

		string apiKey = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
		WebApplicationFactory<Web.WorkflowApi.Program> api = StartApi(apiKey);
		_started.Push(api);
		ApiAddress = api.ClientOptions.BaseAddress;

		IdentityProvider.Subject = "workflow-worker-service";
		IWorkflowClient orders = await StartWorkerAsync(HUB, apiKey, cancellationToken).ConfigureAwait(false);
		IWorkflowClient payroll = await StartWorkerAsync(OTHER_HUB, apiKey, cancellationToken).ConfigureAwait(false);

		await orders.StartWorkflowAsync(ALLOWED_INSTANCE, "EchoWorkflow", "V1", new { Message = "allowed" }, cancellationToken).ConfigureAwait(false);
		await orders.StartWorkflowAsync(HIDDEN_INSTANCE, "PurchaseApprovalWorkflow", "V1", new { Description = "hidden" }, cancellationToken).ConfigureAwait(false);
		await payroll.StartWorkflowAsync(OTHER_HUB_INSTANCE, "EchoWorkflow", "V1", new { Message = "payroll" }, cancellationToken).ConfigureAwait(false);
		await orders.WaitForCompletionAsync(ALLOWED_INSTANCE, executionId: null, TimeSpan.FromMinutes(1), cancellationToken).ConfigureAwait(false);
		await payroll.WaitForCompletionAsync(OTHER_HUB_INSTANCE, executionId: null, TimeSpan.FromMinutes(1), cancellationToken).ConfigureAwait(false);

		// The time window of a query ends on a whole interval of up to a minute, so that viewers can share a cached
		// answer. The instances show from the next whole minute on; two more seconds cover the database's clock.
		TimeSpan untilWindowed = TimeSpan.FromTicks(TimeSpan.TicksPerMinute - (DateTimeOffset.UtcNow.Ticks % TimeSpan.TicksPerMinute));
		await Task.Delay(untilWindowed + TimeSpan.FromSeconds(2), cancellationToken).ConfigureAwait(false);
	}

	private async Task ApplyDashboardsSchemaAsync(CancellationToken cancellationToken)
	{
		NpgsqlConnection connection = new(ConnectionString);
		await using (connection.ConfigureAwait(false))
		{
			await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

			foreach (string script in await PostgreSqlContainerFixture.ReadSchemaScriptsAsync("dashboards", cancellationToken).ConfigureAwait(false))
			{
				await ExecuteAsync(connection, script, cancellationToken).ConfigureAwait(false);
			}
		}
	}

	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The text is this repository's own schema scripts.")]
	private static async Task ExecuteAsync(NpgsqlConnection connection, string script, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = new(script, connection);
		await using (command.ConfigureAwait(false))
		{
			await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "What is created is pushed on the stack, which disposes it.")]
	private async Task<IWorkflowClient> StartWorkerAsync(string hub, string apiKey, CancellationToken cancellationToken)
	{
		// Creating a task hub takes a token of an administrator.
		IdentityProvider.AccessTokenClaims = [new(NAMES_CLAIM, "*")];
		string adminToken = await RequestServiceTokenAsync("workflow.admin", cancellationToken).ConfigureAwait(false);
		IHost worker = Web.WorkflowWorker.Program.BuildHost(
		[
			$"--WorkflowWorker:BaseAddress={ApiAddress.AbsoluteUri}",
			$"--WorkflowWorker:HubName={hub}",
			$"--WorkflowWorker:ApiKey={apiKey}",
			$"--WorkflowWorker:AdminToken={adminToken}",
		]);
		_started.Push(new Stopped(worker));
		await worker.StartAsync(cancellationToken).ConfigureAwait(false);

		return worker.Services.GetRequiredService<IWorkflowClient>();
	}

	// The provider has only the authorization code flow and approves every request at once.
	private async Task<string> RequestServiceTokenAsync(string scope, CancellationToken cancellationToken)
	{
		const string Redirect = "http://localhost/service-callback";
		using SocketsHttpHandler handler = new() { AllowAutoRedirect = false };
		using HttpClient client = new(handler, disposeHandler: false) { BaseAddress = Authority };

		using HttpResponseMessage authorization = await client.GetAsync(
			new Uri($"connect/authorize?response_type=code&client_id=worker&redirect_uri={Uri.EscapeDataString(Redirect)}&scope={Uri.EscapeDataString(scope)}&state=service", UriKind.Relative),
			cancellationToken).ConfigureAwait(false);
		string code = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(authorization.Headers.Location!.Query)["code"].ToString();

		using FormUrlEncodedContent form = new(new Dictionary<string, string>(StringComparer.Ordinal)
		{
			["grant_type"] = "authorization_code",
			["client_id"] = "worker",
			["redirect_uri"] = Redirect,
			["code"] = code,
		});
		using HttpResponseMessage response = await client.PostAsync(new Uri("connect/token", UriKind.Relative), form, cancellationToken).ConfigureAwait(false);
		response.EnsureSuccessStatusCode();
		using JsonDocument tokens = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));

		return tokens.RootElement.GetProperty("access_token").GetString()!;
	}

	// The sample reads its configuration before a factory can add a source of its own, so it arrives as environment
	// variables, removed once it has read them.
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The stack owns the factory.")]
	private WebApplicationFactory<Web.WorkflowApi.Program> StartApi(string apiKey)
	{
		Dictionary<string, string> variables = new(StringComparer.Ordinal)
		{
			["ASPNETCORE_ENVIRONMENT"] = "Development",
			[$"WorkflowApi__TaskHubs__{HUB}__ConnectionString"] = ConnectionString,
			[$"WorkflowApi__TaskHubs__{OTHER_HUB}__ConnectionString"] = ConnectionString,
			["WorkflowApi__Authentication__Authority"] = Authority.AbsoluteUri,
			["WorkflowApi__Authentication__Audience"] = AUDIENCE,
			["WorkflowApi__Authentication__RequireHttpsMetadata"] = "false",
			["WorkflowApi__Authentication__ApiKeys__0__Key"] = apiKey,
			["WorkflowApi__Authentication__ApiKeys__0__Scopes"] = "workflow.store",
			["WorkflowApi__EnableStore"] = "true",
			["WorkflowApi__EnableAdmin"] = "true",
		};

		foreach ((string name, string value) in variables)
		{
			Environment.SetEnvironmentVariable(name, value);
		}

		try
		{
			WebApplicationFactory<Web.WorkflowApi.Program> api = new ApiFactory();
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

	// The sample API, which also limits each caller to the workflow names of its token.
	private sealed class ApiFactory : WebApplicationFactory<Web.WorkflowApi.Program>
	{
		protected override void ConfigureWebHost(IWebHostBuilder builder)
		{
			ArgumentNullException.ThrowIfNull(builder);
			builder.ConfigureTestServices(static services => services.AddWorkflowNameClaimAuthorizer(NAMES_CLAIM));
		}
	}

	private sealed class Disposed(IDisposable inner) : IAsyncDisposable
	{
		public ValueTask DisposeAsync()
		{
			inner.Dispose();

			return ValueTask.CompletedTask;
		}
	}

	private sealed class Stopped(IHost host) : IAsyncDisposable
	{
		public async ValueTask DisposeAsync()
		{
			await host.StopAsync(CancellationToken.None).ConfigureAwait(false);
			host.Dispose();
		}
	}
}
