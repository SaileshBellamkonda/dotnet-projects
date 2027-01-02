// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

using GoldBull.Connections;
using GoldBull.OpsRotaPlus.Alerts;
using GoldBull.OpsRotaPlus.Samples.Database;
using GoldBull.OpsRotaPlus.Store;
using GoldBull.Workflow;
using GoldBull.Workflow.Api;
using GoldBull.Workflow.Api.Configuration;
using GoldBull.Workflow.Store;

using Npgsql;

namespace GoldBull.OpsRotaPlus.Workflow.AlertSources;

/// <summary>The running host and what it started.</summary>
/// <param name="Application">The web application.</param>
/// <param name="Database">The database, which is removed with the host when the host started it.</param>
internal sealed record AlertSourcesInstance(WebApplication Application, SampleDatabase Database) : IAsyncDisposable
{
	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		await Application.DisposeAsync().ConfigureAwait(false);
		await Database.DisposeAsync().ConfigureAwait(false);
	}
}

/// <summary>An alert as the sample lists it.</summary>
/// <param name="Group">The assignment group it was routed to.</param>
/// <param name="Status">Its status.</param>
/// <param name="Severity">Its severity.</param>
/// <param name="Name">The <c>alertname</c> of the source.</param>
/// <param name="Members">How many alerts of the source it stands for.</param>
internal sealed record AlertLine(string Group, string Status, string Severity, string Name, int Members);

/// <summary>The entry point.</summary>
internal static class Program
{
	/// <summary>The variable that holds the token of the Alertmanager hook.</summary>
	public const string ALERTMANAGER_TOKEN = "OPSROTAPLUS_ALERTMANAGER_TOKEN";

	/// <summary>The variable that holds the signing secret of the Grafana hook.</summary>
	public const string GRAFANA_SECRET = "OPSROTAPLUS_GRAFANA_SECRET";

	private const string URL_KEY = "Sample:Url";

	private const string DELAY_KEY = "Sample:LevelDelaySeconds";

	private const string DEFAULT_URL = "http://localhost:5292";

	private const string TASK_HUB = "alertsources";

	[SuppressMessage("Style", "VSTHRD200:Use \"Async\" suffix for async methods", Justification = "Cannot suffix a Main function with Async")]
	private static async Task<int> Main(string[] args)
	{
		try
		{
			AlertSourcesInstance host = await StartAsync(args).ConfigureAwait(false);
			await using ConfiguredAsyncDisposable hostLifetime = host.ConfigureAwait(false);
			await host.Application.WaitForShutdownAsync().ConfigureAwait(false);
			return 0;
		}
		catch (SampleStartupException exception)
		{
			await Console.Error.WriteLineAsync(exception.Message).ConfigureAwait(false);
			return 1;
		}
	}

	/// <summary>Opens the database, writes the rota and starts the receiver and its worker.</summary>
	/// <param name="args">The command line.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the running host, which the caller disposes.</returns>
	/// <exception cref="SampleStartupException">The host is not in Development, its address is not a loopback address, a secret is missing or its database cannot be used.</exception>
	internal static async Task<AlertSourcesInstance> StartAsync(string[] args, CancellationToken cancellationToken = default)
	{
		WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
		Uri url = Checked(builder);
		int delay = Math.Max(1, builder.Configuration.GetValue(DELAY_KEY, 10));

		SampleDatabase database = await SampleDatabase.OpenAsync(
			builder.Configuration[SampleDatabase.ConnectionStringKey],
			[SampleSchema.Core, SampleSchema.OpsRotaPlus, SampleSchema.Workflow],
			cancellationToken).ConfigureAwait(false);

		WebApplication? app = null;
		try
		{
			// The rota is written after the host is built and before it starts, which is when the intake reads its settings.
			SampleGroups? groups = null;
			app = Build(builder, url, database.ConnectionString, () => groups!);

			AsyncServiceScope scope = app.Services.CreateAsyncScope();
			await using (scope.ConfigureAwait(false))
			{
				groups = await SampleRota.SeedAsync(
					scope.ServiceProvider.GetRequiredService<IOpsRotaPlusDataOperations>(), delay, cancellationToken).ConfigureAwait(false);
			}

			await app.StartAsync(cancellationToken).ConfigureAwait(false);
			return new AlertSourcesInstance(app, database);
		}
		catch
		{
			if (app is not null)
			{
				await app.DisposeAsync().ConfigureAwait(false);
			}

			await database.DisposeAsync().ConfigureAwait(false);
			throw;
		}
	}

	private static Uri Checked(WebApplicationBuilder builder)
	{
		if (!builder.Environment.IsDevelopment())
		{
			throw new SampleStartupException($"This sample starts in the Development environment only; this is '{builder.Environment.EnvironmentName}'.");
		}

		if (builder.Configuration.GetSection("Kestrel:Endpoints").GetChildren().Any())
		{
			throw new SampleStartupException($"Remove Kestrel:Endpoints: the sample listens on the loopback address of {URL_KEY} only.");
		}

		foreach (string variable in (string[])[ALERTMANAGER_TOKEN, GRAFANA_SECRET])
		{
			if (Environment.GetEnvironmentVariable(variable) is not { Length: >= 32 })
			{
				throw new SampleStartupException($"Set the environment variable {variable} to a secret of 32 characters or more.");
			}
		}

		string value = builder.Configuration[URL_KEY] is { Length: > 0 } set ? set : DEFAULT_URL;
		if (!Uri.TryCreate(value, UriKind.Absolute, out Uri? url) || url.Scheme != Uri.UriSchemeHttp
			|| !(url.Host is "localhost" or "127.0.0.1") || url.AbsolutePath != "/")
		{
			throw new SampleStartupException($"{URL_KEY} must be a loopback http address such as {DEFAULT_URL}; it is '{value}'.");
		}

		return url;
	}

	private static WebApplication Build(WebApplicationBuilder builder, Uri url, string connectionString, Func<SampleGroups> groups)
	{
		IServiceCollection services = builder.Services;
		builder.WebHost.UseUrls(url.GetLeftPart(UriPartial.Authority));

		services.AddNpgsqlDataSource(connectionString);
		services.AddOpsRotaPlusPostgreSQL();
		services.AddSingleton<LoggedSms>();
		services.AddSingleton<IOpsRotaPlusSmsNotificationService>(static provider => provider.GetRequiredService<LoggedSms>());

		services.AddPostgreSqlWorkflowStore(static store => store.HubName = TASK_HUB);
		services.AddWorkflowClient();

		// The webhook receiver finds the store and the client of a hook by the name of its task hub.
		services.AddKeyedSingleton<IWorkflowStore>(TASK_HUB, static (provider, _) => provider.GetRequiredService<IWorkflowStore>());
		services.AddWorkflowClient(serviceKey: TASK_HUB);

		services.AddWorkflowWorker(worker => worker
			.AddOpsRotaPlusSteps(static options =>
			{
				options.MaxRepeats = 0;
				options.AllowNoFallbackGroup = true;
			})
			.AddOpsRotaPlusEscalationWorkflow()
			.AddOpsRotaPlusAlertIntake(options =>
			{
				options.Sources["alertmanager"] = Source(AlertFormat.Alertmanager, groups());
				options.Sources["grafana"] = Source(AlertFormat.Grafana, groups());
			}));

		// Reads the secrets that the hooks name.
		services.AddConnectionSecrets();
		services.AddWorkflowApi(
			new WorkflowApiOptions
			{
				TaskHubs = new Dictionary<string, TaskHubOptions>(StringComparer.Ordinal) { [TASK_HUB] = new TaskHubOptions { HubName = TASK_HUB } },
				Authentication = new WorkflowApiAuthenticationOptions { DisableAuthorization = true },
				Webhooks = Hooks(),
			},
			builder.Environment);

		WebApplication app = builder.Build();

		app.MapWorkflowWebhookApi();
		app.MapGet("/alerts", ListAsync);
		app.MapGet("/sent", static (LoggedSms sms) => sms.Sent);

		return app;
	}

	private static AlertSourceOptions Source(AlertFormat format, SampleGroups groups) => new()
	{
		Format = format,
		DefaultAssignmentGroup = groups.Platform,
		// A rule reads the labels that all alerts of a delivery share. The first rule that holds wins over the default.
		Rules = { new AlertRoutingRule { Condition = """{"==":[{"var":"labels.team"},"db"]}""", AssignmentGroupId = groups.Database } },
	};

	private static Dictionary<string, WorkflowWebhookOptions> Hooks() => new(StringComparer.OrdinalIgnoreCase)
	{
		// Alertmanager cannot sign a body, so it sends a token.
		["alertmanager"] = Hook("Bearer", ALERTMANAGER_TOKEN, static hook => hook.DeduplicationWindow = TimeSpan.FromMinutes(5)),
		["grafana"] = Hook("HmacHeader", GRAFANA_SECRET, static hook => hook.Hmac = new WorkflowWebhookHmacOptions
		{
			Header = "X-Grafana-Alerting-Signature",
			TimestampHeader = "X-Grafana-Alerting-Timestamp",
			SignedContent = "{timestamp}:{body}",
		}),
	};

	private static WorkflowWebhookOptions Hook(string scheme, string variable, Action<WorkflowWebhookOptions> configure)
	{
		WorkflowWebhookOptions hook = new()
		{
			Scheme = scheme,
			Secret = $"secret:env:{variable}",
			TaskHub = TASK_HUB,
			WorkflowName = "OpsRotaPlus/IntakeAlert",
			WorkflowVersion = "V1",
			// The sample is reached over loopback only.
			AllowInsecureTransport = true,
		};
		configure(hook);
		return hook;
	}

	private static async Task<IResult> ListAsync(
		IOpsRotaPlusAlertQueries queries, IOpsRotaPlusDataOperations data, CancellationToken cancellationToken)
	{
		AlertPage page = await queries.ListAsync(new AlertQuery(), cancellationToken).ConfigureAwait(false);
		List<AlertLine> lines = [];
		foreach (Alert alert in page.Alerts)
		{
			AssignmentGroup? group = await data.GetAssignmentGroupByIdAsync(alert.AssignmentGroupId, cancellationToken).ConfigureAwait(false);
			lines.Add(new AlertLine(
				group?.GroupName ?? alert.AssignmentGroupId.ToString(),
				alert.Status.ToString(),
				alert.Severity.ToString(),
				alert.Data["labels"]?["alertname"]?.ToString() ?? alert.DedupKey,
				alert.Data["memberCount"]?.GetValue<int>() ?? 0));
		}

		return Results.Ok(lines);
	}
}
