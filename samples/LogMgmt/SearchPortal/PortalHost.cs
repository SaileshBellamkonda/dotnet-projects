// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.LogMgmt.Api;
using GoldBull.LogMgmt.Samples.Database;
using GoldBull.LogMgmt.Security;
using GoldBull.LogMgmt.Ui;
using GoldBull.Ui.Shell;
using GoldBull.Ui.Shell.Server;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

using Npgsql;

namespace GoldBull.LogMgmt.SearchPortal;

/// <summary>The running portal with its database.</summary>
internal sealed class PortalHost : IAsyncDisposable
{
	private readonly SampleDatabase _database;

	private PortalHost(WebApplication application, SampleDatabase database)
	{
		Application = application;
		_database = database;
	}

	public WebApplication Application { get; }

	public Uri Address => AddressOf(Application.Services);

	public static async Task<PortalHost> StartAsync(string[] args, TextWriter output, CancellationToken cancellationToken = default)
	{
		// The name of this assembly, so that its static files are found whoever runs the host.
		WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions
		{
			Args = args,
			ApplicationName = typeof(PortalHost).Assembly.GetName().Name,
		});
		if (string.IsNullOrEmpty(builder.Configuration["urls"]))
		{
			builder.WebHost.UseSetting("urls", "http://127.0.0.1:5090");
		}

		if (!builder.Environment.IsDevelopment() || !SampleAddresses.AreLoopback(builder.Configuration["urls"]))
		{
			throw new SampleStartupException(
				"The sample signs in without a password: it runs only with --environment Development and on loopback addresses.");
		}

		SampleDatabase database = await SampleDatabase.OpenAsync(
			builder.Configuration[SampleDatabase.ConnectionStringKey], [SampleSchema.Core, SampleSchema.Logging], cancellationToken).ConfigureAwait(false);
		try
		{
			WebApplication application = Build(builder, database);
			await application.StartAsync(cancellationToken).ConfigureAwait(false);
			if (database.IsContainer)
			{
				await application.Services.GetRequiredService<ILogRepository>()
					.WriteAsync(PortalData.Entries(DateTimeOffset.UtcNow), cancellationToken).ConfigureAwait(false);
			}

			PortalHost host = new(application, database);
			await output.WriteLineAsync($"Sign in at {host.Address}sample/sign-in").ConfigureAwait(false);

			return host;
		}
		catch
		{
			await database.DisposeAsync().ConfigureAwait(false);
			throw;
		}
	}

	public async ValueTask DisposeAsync()
	{
		await Application.DisposeAsync().ConfigureAwait(false);
		await _database.DisposeAsync().ConfigureAwait(false);
	}

	private static Uri AddressOf(IServiceProvider services)
		=> new(services.GetRequiredService<IServer>().Features.GetRequiredFeature<IServerAddressesFeature>().Addresses.First());

	private static WebApplication Build(WebApplicationBuilder builder, SampleDatabase database)
	{
		// The shell's fixed user is replaced below; the mode keeps the shell from asking for an identity provider.
		builder.Configuration["Authentication:Mode"] = "Development";
		builder.Configuration["Ui:RenderMode"] = "Server";
		builder.Configuration["LogMgmtApi:BaseAddress"] = "http://127.0.0.1";

		builder.Services.AddUiShell(static options =>
		{
			options.ProductName = "Log portal";
			options.StartPage = "logs";
		});
		builder.AddUiShellServer("Authentication");
		PortalSignIn.Add(builder.Services);
		builder.Services.AddLogMgmtUi(builder.Configuration);
		// The screens call this same host, whose port may be chosen at start.
		builder.Services.AddHttpClient(LogMgmtUiModule.API_NAME)
			.ConfigureHttpClient(static (services, client) => client.BaseAddress = AddressOf(services));

		builder.Services.AddNpgsqlDataSource(database.ConnectionString);
		builder.Services.AddLogManagementPostgreSqlInfrastructure();
		builder.Services.AddLogManagementPostgreSqlQuery();
		builder.Services.AddLogManagementPostgreSqlRetention();
		builder.Services.AddSingleton<ILogQueryAuthorizer, PortalAuthorizer>();
		builder.Services.AddLogMgmtApi(new LogMgmtApiOptions(), builder.Environment);

		WebApplication application = builder.Build();
		application.Services.VerifyUiHost();
		application.MapUiShellServer<ShellDocument>();
		application.MapLogMgmtApi();
		PortalSignIn.Map(application);
		PortalData.MapAudit(application, application.Services.GetRequiredService<NpgsqlDataSource>());

		return application;
	}
}
