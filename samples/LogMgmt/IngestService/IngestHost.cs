// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.LogMgmt.Samples.Database;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace GoldBull.LogMgmt.IngestService;

/// <summary>The running service with its database.</summary>
internal sealed class IngestHost : IAsyncDisposable
{
	private readonly SampleDatabase _database;

	private IngestHost(WebApplication application, SampleDatabase database)
	{
		Application = application;
		_database = database;
	}

	/// <summary>Gets the web application.</summary>
	public WebApplication Application { get; }

	/// <summary>Gets the address that clients send to.</summary>
	public Uri Address => new(Application.Services.GetRequiredService<IServer>().Features.GetRequiredFeature<IServerAddressesFeature>().Addresses.First());

	/// <summary>Gets how to reach the database.</summary>
	public string ConnectionString => _database.ConnectionString;

	/// <summary>Opens the database and starts the service.</summary>
	/// <param name="args">The command line.</param>
	/// <param name="output">Where the sample tells what it does.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the running service, which the caller disposes.</returns>
	/// <exception cref="SampleStartupException">The database or the settings do not allow the service to start.</exception>
	public static async Task<IngestHost> StartAsync(string[] args, TextWriter output, CancellationToken cancellationToken = default)
	{
		WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
		if (string.IsNullOrEmpty(builder.Configuration["urls"]))
		{
			builder.WebHost.UseSetting("urls", "http://127.0.0.1:5080");
		}

		// gRPC without TLS needs HTTP/2 from the first byte.
		builder.WebHost.ConfigureKestrel(static kestrel => kestrel.ConfigureEndpointDefaults(static endpoint => endpoint.Protocols = HttpProtocols.Http2));

		// Before the database, so that a refusal starts no container.
		ApiKeys keys = ApiKeys.Read(builder.Configuration, builder.Environment, output);

		SampleDatabase database = await SampleDatabase.OpenAsync(
			builder.Configuration[SampleDatabase.ConnectionStringKey], [SampleSchema.Core, SampleSchema.Logging], cancellationToken).ConfigureAwait(false);
		try
		{
			builder.Services.AddNpgsqlDataSource(database.ConnectionString);
			builder.Services.AddLogManagementPostgreSqlInfrastructure();
			builder.Services.AddSingleton(keys);
			builder.Services.AddLogCallAuthorization<ApiKeyAuthorizer>();
			builder.Services.AddGrpc(static options => options.Interceptors.Add<LogCallAuthorizationInterceptor>());

			WebApplication application = builder.Build();
			application.MapGrpcService<GrpcLogApi>();
			await application.StartAsync(cancellationToken).ConfigureAwait(false);

			IngestHost host = new(application, database);
			await output.WriteLineAsync($"The log service listens on {host.Address}").ConfigureAwait(false);

			return host;
		}
		catch
		{
			await database.DisposeAsync().ConfigureAwait(false);
			throw;
		}
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		await Application.DisposeAsync().ConfigureAwait(false);
		await _database.DisposeAsync().ConfigureAwait(false);
	}
}
