// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

using GoldBull.OpsRotaPlus.Samples.Database;
using GoldBull.OpsRotaPlus.Store;
using GoldBull.Workflow;
using GoldBull.Workflow.Store;

using Npgsql;

namespace GoldBull.OpsRotaPlus.Workflow.TicketSla;

/// <summary>The running host and what it started.</summary>
/// <param name="Application">The web application.</param>
/// <param name="Database">The database, which is removed with the host when the host started it.</param>
internal sealed record TicketSlaInstance(WebApplication Application, SampleDatabase Database) : IAsyncDisposable
{
	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		await Application.DisposeAsync().ConfigureAwait(false);
		await Database.DisposeAsync().ConfigureAwait(false);
	}
}

/// <summary>What opens a ticket.</summary>
/// <param name="Title">What it is about.</param>
/// <param name="DueInSeconds">How long the ticket system allows for it.</param>
internal sealed record NewTicket(string Title, int DueInSeconds);

/// <summary>What changes a ticket.</summary>
/// <param name="DueInSeconds">A new due time from now, or <see langword="null"/> to keep it.</param>
/// <param name="OnHold">Whether the clock is stopped.</param>
internal sealed record TicketChange(int? DueInSeconds, bool OnHold);

/// <summary>A ticket, its alert and what happened to it.</summary>
/// <param name="TicketId">The ticket.</param>
/// <param name="Status">The status of the alert.</param>
/// <param name="History">The kinds of the events of the alert, oldest first.</param>
internal sealed record TicketView(string TicketId, string Status, IReadOnlyList<string> History);

/// <summary>The entry point.</summary>
internal static class Program
{
	private const string URL_KEY = "Sample:Url";

	private const string DELAY_KEY = "Sample:LevelDelaySeconds";

	private const string DEFAULT_URL = "http://localhost:5293";

	[SuppressMessage("Style", "VSTHRD200:Use \"Async\" suffix for async methods", Justification = "Cannot suffix a Main function with Async")]
	private static async Task<int> Main(string[] args)
	{
		try
		{
			TicketSlaInstance host = await StartAsync(args).ConfigureAwait(false);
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
	/// <exception cref="SampleStartupException">The address is not a loopback address or the database cannot be used.</exception>
	internal static async Task<TicketSlaInstance> StartAsync(string[] args, CancellationToken cancellationToken = default)
	{
		WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
		Uri url = CheckedAddress(builder.Configuration);
		int delay = Math.Max(1, builder.Configuration.GetValue(DELAY_KEY, 10));

		SampleDatabase database = await SampleDatabase.OpenAsync(
			builder.Configuration[SampleDatabase.ConnectionStringKey],
			[SampleSchema.Core, SampleSchema.OpsRotaPlus, SampleSchema.Workflow],
			cancellationToken).ConfigureAwait(false);

		WebApplication? app = null;
		try
		{
			SampleShift? shift = null;
			app = Build(builder, url, database.ConnectionString, () => shift!);

			AsyncServiceScope scope = app.Services.CreateAsyncScope();
			await using (scope.ConfigureAwait(false))
			{
				shift = await SampleRota.SeedAsync(
					scope.ServiceProvider.GetRequiredService<IOpsRotaPlusDataOperations>(), delay, cancellationToken).ConfigureAwait(false);
			}

			await app.StartAsync(cancellationToken).ConfigureAwait(false);
			return new TicketSlaInstance(app, database);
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

	private static WebApplication Build(WebApplicationBuilder builder, Uri url, string connectionString, Func<SampleShift> shift)
	{
		IServiceCollection services = builder.Services;
		builder.WebHost.UseUrls(url.GetLeftPart(UriPartial.Authority));

		services.AddNpgsqlDataSource(connectionString);
		services.AddOpsRotaPlusPostgreSQL();
		services.AddSingleton<LoggedSms>();
		services.AddSingleton<IOpsRotaPlusSmsNotificationService>(static provider => provider.GetRequiredService<LoggedSms>());

		// The ticket system and what asks it for deadlines. Register the source on every worker.
		services.AddSingleton<TicketSystem>();
		services.AddHttpClient(TicketDeadlineSource.CLIENT, client => client.BaseAddress = url);
		services.AddSingleton<IOpsRotaPlusAlertDeadlineSource, TicketDeadlineSource>();
		// The deadline is read every second here, and each read would be logged.
		builder.Logging.AddFilter("System.Net.Http.HttpClient", LogLevel.Warning);
		builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);

		services.AddPostgreSqlWorkflowStore(static store => store.HubName = "ticketsla");
		services.AddWorkflowClient();
		services.AddWorkflowWorker(static worker => worker
			.AddOpsRotaPlusSteps(static options =>
			{
				options.MaxRepeats = 0;
				options.AllowNoFallbackGroup = true;

				// Seconds rather than minutes, so that a deadline can be watched while it passes.
				options.SlaRecheckInterval = TimeSpan.FromSeconds(1);
			})
			.AddOpsRotaPlusEscalationWorkflow());
		services.AddOpsRotaPlusAlertService();

		WebApplication app = builder.Build();

		app.MapPost("/tickets", (NewTicket ticket, TicketSystem tickets, IOpsRotaPlusAlertService alerts, CancellationToken cancellationToken)
			=> OpenAsync(ticket, shift(), tickets, alerts, cancellationToken));
		app.MapGet("/tickets/{id}", ShowAsync);
		app.MapPost("/tickets/{id}/acknowledge", (string id, TicketSystem tickets, IOpsRotaPlusAlertService alerts, CancellationToken cancellationToken)
			=> AcknowledgeAsync(id, shift(), tickets, alerts, cancellationToken));
		app.MapPut("/tickets/{id}", ChangeAsync);
		app.MapPost("/tickets/{id}/close", CloseAsync);

		// What the deadline source reads: the API of the ticket system.
		app.MapGet("/ticket-system/{id}", static (string id, TicketSystem tickets)
			=> tickets.Find(id) is { } ticket ? Results.Ok(ticket) : Results.NotFound());
		app.MapGet("/sent", static (LoggedSms sms) => sms.Sent);

		return app;
	}

	private static async Task<IResult> OpenAsync(
		NewTicket request, SampleShift shift, TicketSystem tickets, IOpsRotaPlusAlertService alerts, CancellationToken cancellationToken)
	{
		Ticket ticket = new(tickets.NextId(), request.Title, DateTime.UtcNow.AddSeconds(request.DueInSeconds), OnHold: false, Guid.Empty);

		// Saved first: the worker may ask for the deadline as soon as the alert exists.
		tickets.Save(ticket);
		AlertOpenResult opened = await alerts.OpenAsync(
			new AlertOpenRequest
			{
				AssignmentGroupId = shift.AssignmentGroupId,
				DedupKey = ticket.Id,
				Severity = AlertSeverity.High,
				TicketReference = ticket.Id,
				Data = new JsonObject { ["labels"] = new JsonObject { ["alertname"] = request.Title } },
			},
			cancellationToken).ConfigureAwait(false);
		tickets.Save(ticket with { AlertId = opened.Alert.Id });

		return Results.Ok(new TicketView(ticket.Id, opened.Alert.Status.ToString(), []));
	}

	private static async Task<IResult> ShowAsync(string id, TicketSystem tickets, IOpsRotaPlusAlertQueries queries, CancellationToken cancellationToken)
		=> tickets.Find(id) is { } ticket && await queries.GetDetailsAsync(ticket.AlertId, cancellationToken).ConfigureAwait(false) is { } details
			? Results.Ok(new TicketView(id, details.Alert.Status.ToString(), [.. details.History.Select(static entry => entry.Event.Kind.ToString())]))
			: Results.NotFound();

	// The person is named, so that the reminder of the deadline goes to them.
	private static async Task<IResult> AcknowledgeAsync(
		string id, SampleShift shift, TicketSystem tickets, IOpsRotaPlusAlertService alerts, CancellationToken cancellationToken)
		=> tickets.Find(id) is { } ticket
			&& await alerts.AcknowledgeAsync(ticket.AlertId, new AlertActor { UserId = shift.OnCallUserId, Name = "Asha Rao" }, cancellationToken).ConfigureAwait(false) is not null
			? Results.Ok()
			: Results.NotFound();

	// A ticket system tells about a change by a webhook or a script; the alert service then reads the deadline again.
	private static async Task<IResult> ChangeAsync(
		string id, TicketChange change, TicketSystem tickets, IOpsRotaPlusAlertService alerts, CancellationToken cancellationToken)
	{
		if (tickets.Find(id) is not { } ticket)
		{
			return Results.NotFound();
		}

		tickets.Save(ticket with
		{
			OnHold = change.OnHold,
			DueAt = change.DueInSeconds is { } seconds ? DateTime.UtcNow.AddSeconds(seconds) : ticket.DueAt,
		});
		await alerts.RefreshDeadlineAsync(ticket.AlertId, cancellationToken).ConfigureAwait(false);
		return Results.Ok();
	}

	// A closed ticket does not resolve its alert by itself: whatever hears of the close does.
	private static async Task<IResult> CloseAsync(string id, TicketSystem tickets, IOpsRotaPlusAlertService alerts, CancellationToken cancellationToken)
	{
		if (tickets.Find(id) is not { } ticket)
		{
			return Results.NotFound();
		}

		await alerts.ResolveAsync(ticket.AlertId, new AlertActor { Name = "Ticket system" }, cancellationToken).ConfigureAwait(false);
		return Results.Ok();
	}
}
