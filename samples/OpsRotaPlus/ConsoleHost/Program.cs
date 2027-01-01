// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

using GoldBull.OpsRotaPlus.Api;
using GoldBull.OpsRotaPlus.Samples.Database;
using GoldBull.OpsRotaPlus.Store;
using GoldBull.OpsRotaPlus.Ui;
using GoldBull.OpsRotaPlus.Workflow;
using GoldBull.Ui.Shell;
using GoldBull.Ui.Shell.Server;
using GoldBull.Workflow;
using GoldBull.Workflow.Store;

using Npgsql;

namespace GoldBull.OpsRotaPlus.ConsoleHost;

/// <summary>The running host and what it started.</summary>
/// <param name="Application">The web application.</param>
/// <param name="Database">The database, which is removed with the host when the host started it.</param>
internal sealed record ConsoleHostInstance(WebApplication Application, SampleDatabase Database) : IAsyncDisposable
{
	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		await Application.DisposeAsync().ConfigureAwait(false);
		await Database.DisposeAsync().ConfigureAwait(false);
	}
}

/// <summary>The entry point.</summary>
internal static class Program
{
	private const string URL_KEY = "Sample:Url";

	private const string PUBLIC_ADDRESS_KEY = "Sample:PublicBaseAddress";

	private const string DEFAULT_URL = "http://localhost:5290";

	[SuppressMessage("Style", "VSTHRD200:Use \"Async\" suffix for async methods", Justification = "Cannot suffix a Main function with Async")]
	private static async Task<int> Main(string[] args)
	{
		try
		{
			ConsoleHostInstance host = await StartAsync(args).ConfigureAwait(false);
			await using ConfiguredAsyncDisposable hostLifetime = host.ConfigureAwait(false);

			// Ends at Ctrl+C, and the container goes with the host.
			await host.Application.WaitForShutdownAsync().ConfigureAwait(false);
			return 0;
		}
		catch (SampleStartupException exception)
		{
			await Console.Error.WriteLineAsync(exception.Message).ConfigureAwait(false);
			return 1;
		}
	}

	/// <summary>Opens the database, builds the host, writes the sample data and starts listening.</summary>
	/// <param name="args">The command line.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the running host, which the caller disposes.</returns>
	/// <exception cref="SampleStartupException">The host is not in Development, its address is not a loopback address, or its database cannot be used.</exception>
	internal static async Task<ConsoleHostInstance> StartAsync(string[] args, CancellationToken cancellationToken = default)
	{
		WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions
		{
			Args = args,
			ApplicationName = typeof(Program).Assembly.GetName().Name,
			ContentRootPath = AppContext.BaseDirectory,
		});
		Uri url = CheckedAddress(builder);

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
				await SampleData.SeedAsync(
					scope.ServiceProvider.GetRequiredService<IOpsRotaPlusDataOperations>(), DateTime.UtcNow, cancellationToken).ConfigureAwait(false);
			}

			await app.StartAsync(cancellationToken).ConfigureAwait(false);
			return new ConsoleHostInstance(app, database);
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

	// Everybody who reaches this host is signed in with every right, so only this machine may reach it.
	private static Uri CheckedAddress(WebApplicationBuilder builder)
	{
		if (!builder.Environment.IsDevelopment())
		{
			throw new SampleStartupException(
				$"This sample signs everybody in and starts in the Development environment only; this is '{builder.Environment.EnvironmentName}'.");
		}

		if (builder.Configuration.GetSection("Kestrel:Endpoints").GetChildren().Any())
		{
			throw new SampleStartupException($"Remove Kestrel:Endpoints: the sample listens on the loopback address of {URL_KEY} only.");
		}

		string value = builder.Configuration[URL_KEY] is { Length: > 0 } set ? set : DEFAULT_URL;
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

		// The shell and the screens read these, and the sample sets them rather than asking for a settings file.
		builder.Configuration["Authentication:Mode"] = "Development";
		builder.Configuration["OpsRotaPlusApi:BaseAddress"] = url.GetLeftPart(UriPartial.Authority);

		services.AddNpgsqlDataSource(connectionString);
		services.AddOpsRotaPlusPostgreSQL();
		services.AddPostgreSqlWorkflowStore(static store => store.HubName = "consolehost");
		services.AddWorkflowClient();

		// The worker tells people about hand-overs, by the stand-in mail below.
		services.AddWorkflowWorker(static worker => worker
			.AddOpsRotaPlusSteps(static options => options.AllowNoFallbackGroup = true)
			.AddOpsRotaPlusEscalationWorkflow());
		services.AddOpsRotaPlusAlertService();
		services.AddSingleton<ConsoleMail>();
		services.AddSingleton<IOpsRotaPlusEmailNotificationService>(static provider => provider.GetRequiredService<ConsoleMail>());

		// A feed is handed out under the public address of a host, which a proxy gives https. This sample has neither.
		services.AddOpsRotaPlusApi(new OpsRotaPlusApiOptions
		{
			PublicBaseAddress = new Uri(builder.Configuration[PUBLIC_ADDRESS_KEY] is { Length: > 0 } address ? address : "https://rota.example.invalid"),
		});

		services.AddUiShell(static options =>
		{
			options.ProductName = "OpsRotaPlus sample";
			options.StartPage = "/opsrotaplus";
		});
		builder.AddUiShellServer("Authentication");
		services.AddOpsRotaPlusUi(builder.Configuration);
		services.AddDevelopmentAccess();

		WebApplication app = builder.Build();

		app.Services.VerifyUiHost();
		app.MapUiShellServer<ShellDocument>();

		RouteGroupBuilder api = app.MapGroup(string.Empty);
		api.RequireAuthorization(new Microsoft.AspNetCore.Authorization.AuthorizeAttribute { AuthenticationSchemes = DevelopmentAccess.SCHEME });
		api.MapOpsRotaPlusApi();

		return app;
	}
}
