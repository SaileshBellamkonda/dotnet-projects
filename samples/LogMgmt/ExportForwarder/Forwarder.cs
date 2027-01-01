// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.LogMgmt.Api;
using GoldBull.LogMgmt.Api.Client;
using GoldBull.LogMgmt.Api.Export;
using GoldBull.LogMgmt.Samples.Database;
using GoldBull.LogMgmt.Security;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Npgsql;

namespace GoldBull.LogMgmt.ExportForwarder;

/// <summary>Runs the log API and the stand-in collector, exports what arrived in the last hour and shows what arrived.</summary>
internal static class Forwarder
{
	private const string DESTINATION = "collector";

	// A host keeps the default of minutes, so that every write of a window is complete. Nobody else writes here.
	private static readonly TimeSpan _gracePeriod = TimeSpan.FromSeconds(1);

	public static async Task<IReadOnlyCollection<CollectedRecord>> RunAsync(
		string[] args, TextWriter output, CancellationToken cancellationToken = default)
	{
		IConfiguration configuration = new ConfigurationBuilder().AddEnvironmentVariables().AddCommandLine(args).Build();
		SampleDatabase database = await SampleDatabase.OpenAsync(
			configuration[SampleDatabase.ConnectionStringKey], [SampleSchema.Core, SampleSchema.Logging], cancellationToken).ConfigureAwait(false);
		await using (database.ConfigureAwait(false))
		{
			string authorization = "Bearer " + NewKey();
			StandInCollector collector = await StandInCollector.StartAsync(authorization, cancellationToken).ConfigureAwait(false);
			await using (collector.ConfigureAwait(false))
			{
				string key = NewKey();
				WebApplication api = BuildApi(database, collector.LogsAddress, authorization, key);
				await using (api.ConfigureAwait(false))
				{
					await api.StartAsync(cancellationToken).ConfigureAwait(false);
					if (database.IsContainer)
					{
						await api.Services.GetRequiredService<ILogRepository>()
							.WriteAsync(Entries(DateTimeOffset.UtcNow), cancellationToken).ConfigureAwait(false);
					}

					await Task.Delay(_gracePeriod * 2, cancellationToken).ConfigureAwait(false);
					await ExportAsync(LocalAddress.Of(api), key, output, cancellationToken).ConfigureAwait(false);
				}

				await output.WriteLineAsync($"The collector received {collector.Records.Count} records:").ConfigureAwait(false);
				foreach (CollectedRecord record in collector.Records)
				{
					string attributes = string.Join(", ", record.Attributes.Select(static pair => $"{pair.Key}={pair.Value}"));
					await output.WriteLineAsync($"  {record.Body} [{attributes}]").ConfigureAwait(false);
				}

				return [.. collector.Records];
			}
		}
	}

	private static string NewKey() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

	private static IReadOnlyList<LogEntry> Entries(DateTimeOffset now)
	{
		Guid application = Guid.Parse("11111111-2222-3333-4444-555555555555");
		LogEntry payment = new()
		{
			ApplicationId = application,
			Timestamp = now.AddSeconds(-2),
			Level = "Information",
			Message = "Payment 7 accepted",
		};
		payment.Properties["cardNumber"] = "4111111111111111";

		return
		[
			new LogEntry { ApplicationId = application, Timestamp = now.AddSeconds(-3), Level = "Information", Message = "Order 1001 placed" },
			payment,
			new LogEntry
			{
				ApplicationId = application,
				Timestamp = now.AddSeconds(-1),
				Level = "Error",
				Message = "Order 1002 failed",
				Exception = "System.TimeoutException: the stock service did not answer",
			},
		];
	}

	private static WebApplication BuildApi(SampleDatabase database, Uri collector, string authorization, string key)
	{
		WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
		builder.WebHost.UseSetting("urls", "http://127.0.0.1:0");
		builder.Logging.ClearProviders();

		builder.Services.AddAuthentication(ExportKeyHandler.SCHEME)
			.AddScheme<ExportKeyOptions, ExportKeyHandler>(ExportKeyHandler.SCHEME, options => options.Key = key);
		builder.Services.AddNpgsqlDataSource(database.ConnectionString);
		builder.Services.AddLogManagementPostgreSqlInfrastructure();
		builder.Services.AddLogManagementPostgreSqlQuery();
		builder.Services.AddLogManagementPostgreSqlExport();
		builder.Services.AddSingleton<ILogQueryAuthorizer, ExportAuthorizer>();

		LogMgmtApiOptions options = new();
		// Plain http is for a receiver on this machine only.
		LogExportDestination destination = new() { Url = collector, AllowInsecureHttp = true };
		destination.Headers["Authorization"] = authorization;
		options.Exports.Destinations[DESTINATION] = destination;
		options.Exports.GracePeriod = _gracePeriod;
		options.Redaction.MaskedPropertyKeys.Add("cardNumber");
		builder.Services.AddLogMgmtApi(options, builder.Environment);

		WebApplication application = builder.Build();
		application.MapLogMgmtApi();

		return application;
	}

	private static async Task ExportAsync(Uri api, string key, TextWriter output, CancellationToken cancellationToken)
	{
		using HttpClient http = new() { BaseAddress = api };
		http.DefaultRequestHeaders.Add(ExportKeyHandler.HEADER, key);
		ILogExportApiClient client = LogMgmtApiClientFactory.CreateExportClient(http);

		DateTimeOffset now = DateTimeOffset.UtcNow;
		Api.Client.LogExportRequest request = new()
		{
			Destination = DESTINATION,
			ReceivedFrom = now.AddHours(-1),
			ReceivedTo = now - _gracePeriod,
		};
		while (true)
		{
			using Refit.ApiResponse<Api.Client.LogExportResponse> response =
				(Refit.ApiResponse<Api.Client.LogExportResponse>)await client.ExportAsync(request, cancellationToken).ConfigureAwait(false);
			if (response.Content is not { } result)
			{
				throw new SampleStartupException($"The export was refused with status {(int?)response.StatusCode}.");
			}

			if (result.Failure is { } failure)
			{
				throw new SampleStartupException($"The export stopped after {result.Sent} entries: {failure}");
			}

			await output.WriteLineAsync($"Exported {result.Sent} entries to '{DESTINATION}'.").ConfigureAwait(false);
			if (!result.More)
			{
				return;
			}

			request = request with { Cursor = result.Cursor };
		}
	}
}
