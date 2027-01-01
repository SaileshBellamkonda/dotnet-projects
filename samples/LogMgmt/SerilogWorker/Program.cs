// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;
using System.Security.Cryptography;

using GoldBull.Compliance;
using GoldBull.LogMgmt.IngestService;
using GoldBull.LogMgmt.Samples.Database;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

using Npgsql;

using Serilog;
using Serilog.Core;
using Serilog.Debugging;
using Serilog.Filters;

using Client = GoldBull.Core.Logging.Log;

namespace GoldBull.LogMgmt.SerilogWorker;

/// <summary>The entry point.</summary>
internal static class Program
{
	private const string APPLICATION = "2b033518-9828-47e8-8fd7-5b21113465c1";

	private static async Task<int> Main(string[] args)
	{
		using CancellationTokenSource stop = new();
		Console.CancelKeyPress += (_, pressed) =>
		{
			pressed.Cancel = true;
			stop.Cancel();
		};

		try
		{
			await RunAsync(args, Console.Out, stop.Token).ConfigureAwait(false);
			return 0;
		}
		catch (SampleStartupException exception)
		{
			await Console.Error.WriteLineAsync(exception.Message).ConfigureAwait(false);
			return 1;
		}
	}

	/// <summary>Runs the worker against the configured log service, or against one started here.</summary>
	/// <param name="args">The command line.</param>
	/// <param name="output">Where the sample tells what it does.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that completes when the entries are sent and, with a service of its own, shown.</returns>
	internal static async Task RunAsync(string[] args, TextWriter output, CancellationToken cancellationToken = default)
	{
		IConfiguration configuration = new ConfigurationBuilder().AddEnvironmentVariables().AddCommandLine(args).Build();
		string? address = configuration["Sample:LogService:Address"];
		if (!string.IsNullOrWhiteSpace(address))
		{
			string key = configuration["Sample:LogService:ApiKey"]
				?? throw new SampleStartupException("Sample:LogService:ApiKey is needed with Sample:LogService:Address.");
			await WorkAsync(new Uri(address), key, configuration["Sample:LogService:ApplicationId"] ?? APPLICATION, output, cancellationToken)
				.ConfigureAwait(false);
			return;
		}

		string made = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
		IngestHost service = await IngestHost.StartAsync(
			[.. args, "--urls", "http://127.0.0.1:0", $"--Sample:ApiKeys:{APPLICATION}={made}"], output, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable serviceLifetime = service.ConfigureAwait(false);

		await WorkAsync(service.Address, made, APPLICATION, output, cancellationToken).ConfigureAwait(false);
		await ShowStoredAsync(service.ConnectionString, output, cancellationToken).ConfigureAwait(false);
	}

	private static async Task WorkAsync(Uri address, string key, string application, TextWriter output, CancellationToken cancellationToken)
	{
		// The sink's own client, outside the host, so that the last batch can be sent after the host has stopped.
		ServiceCollection sending = new();
		sending.AddGrpcClient<Client.LogClient>(options => options.Address = address)
			.ConfigureChannel(static channel => channel.UnsafeUseInsecureChannelCallCredentials = true)
			.AddCallCredentials((_, headers) =>
			{
				headers.Add("x-api-key", key);
				return Task.CompletedTask;
			});
		sending.AddGrpcLogClientSerilogSink(application);
		ServiceProvider senders = sending.BuildServiceProvider();
		await using ConfiguredAsyncDisposable sendersLifetime = senders.ConfigureAwait(false);

		// A batch that cannot be sent is lost; Serilog reports it here only.
		SelfLog.Enable(static message => Console.Error.WriteLine(message));

		Logger logger = new LoggerConfiguration()
			.WriteTo.Console(formatProvider: CultureInfo.InvariantCulture)
			// Only this sample's entries: the gRPC client logs too, and its entries must not be sent with the client.
			.WriteTo.Logger(central => central
				.Filter.ByIncludingOnly(Matching.FromSource(typeof(OrderWorker).Namespace!))
				.WriteTo.Sink(senders.GetRequiredService<IBatchedLogEventSink>(), new BatchingOptions()))
			.CreateLogger();
		await using (logger.ConfigureAwait(false))
		{
			HostApplicationBuilder builder = Host.CreateApplicationBuilder();
			builder.Services.AddSerilog(logger, dispose: false);
			builder.Services.AddRedaction(static redaction => redaction.AddRedactors());
			builder.Services.AddHostedService<OrderWorker>();
			using IHost host = builder.Build();
			await host.RunAsync(cancellationToken).ConfigureAwait(false);
		}

		await output.WriteLineAsync($"The entries were sent to {address}").ConfigureAwait(false);
	}

	private static async Task ShowStoredAsync(string connectionString, TextWriter output, CancellationToken cancellationToken)
	{
		NpgsqlConnection connection = new(connectionString);
		await using (connection.ConfigureAwait(false))
		{
			await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
			NpgsqlCommand command = new("SELECT message FROM logging.logs ORDER BY timestamp", connection);
			await using (command.ConfigureAwait(false))
			{
				NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
				await using (reader.ConfigureAwait(false))
				{
					await output.WriteLineAsync("Stored:").ConfigureAwait(false);
					while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
					{
						await output.WriteLineAsync("  " + reader.GetString(0)).ConfigureAwait(false);
					}
				}
			}
		}
	}
}
