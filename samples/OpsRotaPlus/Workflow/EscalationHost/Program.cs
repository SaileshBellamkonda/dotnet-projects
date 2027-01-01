// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

using GoldBull.OpsRotaPlus.Samples.Database;
using GoldBull.OpsRotaPlus.Store;
using GoldBull.Workflow;
using GoldBull.Workflow.Store;

using Npgsql;

namespace GoldBull.OpsRotaPlus.Workflow.EscalationHost;

/// <summary>The running host and what it started.</summary>
/// <param name="Application">The web application.</param>
/// <param name="Database">The database, which is removed with the host when the host started it.</param>
internal sealed record EscalationHostInstance(WebApplication Application, SampleDatabase Database) : IAsyncDisposable
{
	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		await Application.DisposeAsync().ConfigureAwait(false);
		await Database.DisposeAsync().ConfigureAwait(false);
	}
}

/// <summary>What opens an alert in the sample.</summary>
/// <param name="DedupKey">What identifies the problem.</param>
/// <param name="Title">What the message calls it.</param>
internal sealed record NewAlert(string DedupKey, string Title);

/// <summary>An alert and what happened to it.</summary>
/// <param name="Id">The alert.</param>
/// <param name="Status">Its status.</param>
/// <param name="History">The kinds of its events, oldest first.</param>
internal sealed record AlertView(Guid Id, string Status, IReadOnlyList<string> History);

/// <summary>The entry point.</summary>
internal static class Program
{
	private const string URL_KEY = "Sample:Url";

	private const string DELAY_KEY = "Sample:LevelDelaySeconds";

	private const string DEFAULT_URL = "http://localhost:5291";

	[SuppressMessage("Style", "VSTHRD200:Use \"Async\" suffix for async methods", Justification = "Cannot suffix a Main function with Async")]
	private static async Task<int> Main(string[] args)
	{
		try
		{
			EscalationHostInstance host = await StartAsync(args).ConfigureAwait(false);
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

	/// <summary>Opens the database, writes the rota and starts the host with its worker.</summary>
	/// <param name="args">The command line.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the running host, which the caller disposes.</returns>
	/// <exception cref="SampleStartupException">The address is not a loopback address, a setting is wrong or the database cannot be used.</exception>
	internal static async Task<EscalationHostInstance> StartAsync(string[] args, CancellationToken cancellationToken = default)
	{
		WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
		Uri url = CheckedAddress(builder.Configuration);
		int delay = builder.Configuration.GetValue(DELAY_KEY, 10);
		if (delay < 1)
		{
			throw new SampleStartupException($"{DELAY_KEY} must be at least 1.");
		}

		SampleDatabase database = await SampleDatabase.OpenAsync(
			builder.Configuration[SampleDatabase.ConnectionStringKey],
			[SampleSchema.Core, SampleSchema.OpsRotaPlus, SampleSchema.Workflow],
			cancellationToken).ConfigureAwait(false);

		WebApplication? app = null;
		try
		{
			app = Build(builder, url, database.ConnectionString);

			AsyncServiceScope scope = app.Services.CreateAsyncScope();
			await using (scope.ConfigureAwait(false))
			{
				await SampleRota.SeedAsync(
					scope.ServiceProvider.GetRequiredService<IOpsRotaPlusDataOperations>(), delay, cancellationToken).ConfigureAwait(false);
			}

			await app.StartAsync(cancellationToken).ConfigureAwait(false);
			return new EscalationHostInstance(app, database);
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

	// The endpoints take no sign-in: whoever reaches them can page and acknowledge.
	private static Uri CheckedAddress(ConfigurationManager configuration)
	{
		if (configuration.GetSection("Kestrel:Endpoints").GetChildren().Any())
		{
			throw new SampleStartupException($"Remove Kestrel:Endpoints: the sample listens on the loopback address of {URL_KEY} only.");
		}

		string value = configuration[URL_KEY] is { Length: > 0 } set ? set : DEFAULT_URL;
		if (!Uri.TryCreate(value, UriKind.Absolute, out Uri? url) || url.Scheme != Uri.UriSchemeHttp
			|| !(url.Host is "localhost" or "127.0.0.1") || url.AbsolutePath != "/")
		{
			throw new SampleStartupException($"{URL_KEY} must be a loopback http address such as {DEFAULT_URL}; it is '{value}'.");
		}

		return url;
	}

	private static WebApplication Build(WebApplicationBuilder builder, Uri url, string connectionString)
	{
		IServiceCollection services = builder.Services;
		builder.WebHost.UseUrls(url.GetLeftPart(UriPartial.Authority));

		services.AddNpgsqlDataSource(connectionString);
		services.AddOpsRotaPlusPostgreSQL();

		services.AddSingleton<Inbox>();
		services.AddHttpClient(ReceiverChannels.CLIENT, client => client.BaseAddress = url);
		services.AddSingleton<ReceiverChannels>();
		services.AddSingleton<IOpsRotaPlusSmsNotificationService>(static provider => provider.GetRequiredService<ReceiverChannels>());
		services.AddSingleton<IOpsRotaPlusSlackNotificationService>(static provider => provider.GetRequiredService<ReceiverChannels>());

		services.AddPostgreSqlWorkflowStore(static store => store.HubName = "escalation");
		services.AddWorkflowClient();
		services.AddWorkflowWorker(static worker => worker
			.AddOpsRotaPlusSteps(static options =>
			{
				// The sample ends after the levels, once: no repeat and no group of last resort.
				options.MaxRepeats = 0;
				options.AllowNoFallbackGroup = true;
			})
			.AddOpsRotaPlusEscalationWorkflow());
		services.AddOpsRotaPlusAlertService();

		WebApplication app = builder.Build();

		app.MapPost("/alerts", OpenAsync);
		app.MapGet("/alerts/{id:guid}", ShowAsync);
		app.MapPost("/alerts/{id:guid}/acknowledge", AcknowledgeAsync);

		app.MapPost("/receiver/{channel}", static (string channel, WebhookPost post, Inbox inbox, ILogger<Inbox> logger) =>
		{
			inbox.Add(new ReceivedMessage(channel, post.To, post.Text));
			ProgramLog.Received(logger, channel, post.To, post.Text);
			return Results.Ok();
		});
		app.MapGet("/inbox", static (Inbox inbox) => inbox.Messages);

		return app;
	}

	private static async Task<IResult> OpenAsync(
		NewAlert alert, IOpsRotaPlusDataOperations data, IOpsRotaPlusAlertService alerts, CancellationToken cancellationToken)
	{
		AssignmentGroup group = await data.GetAssignmentGroupByExternalIdAsync(SampleRota.ASSIGNMENT_GROUP, cancellationToken).ConfigureAwait(false)
			?? throw new InvalidOperationException("The rota of the sample is missing.");

		AlertOpenResult opened = await alerts.OpenAsync(
			new AlertOpenRequest
			{
				AssignmentGroupId = group.Id,
				DedupKey = alert.DedupKey,
				Severity = AlertSeverity.High,
				Data = new JsonObject { ["labels"] = new JsonObject { ["alertname"] = alert.Title } },
			},
			cancellationToken).ConfigureAwait(false);

		return Results.Ok(new AlertView(opened.Alert.Id, opened.Alert.Status.ToString(), []));
	}

	private static async Task<IResult> ShowAsync(Guid id, IOpsRotaPlusAlertQueries queries, CancellationToken cancellationToken)
		=> await queries.GetDetailsAsync(id, cancellationToken).ConfigureAwait(false) is { } details
			? Results.Ok(new AlertView(id, details.Alert.Status.ToString(), [.. details.History.Select(static entry => entry.Event.Kind.ToString())]))
			: Results.NotFound();

	// An application takes the answer of a person and calls the alert service. The sample takes a request for that answer.
	private static async Task<IResult> AcknowledgeAsync(Guid id, IOpsRotaPlusAlertService alerts, CancellationToken cancellationToken)
		=> await alerts.AcknowledgeAsync(id, new AlertActor { Name = "Reply to the receiver" }, cancellationToken).ConfigureAwait(false) is null
			? Results.NotFound()
			: Results.Ok();
}

/// <summary>The log messages of the sample.</summary>
internal static partial class ProgramLog
{
	[LoggerMessage(Level = LogLevel.Information, Message = "Received by {Channel} for {To}:\n{Text}")]
	public static partial void Received(ILogger logger, string channel, string to, string text);
}
