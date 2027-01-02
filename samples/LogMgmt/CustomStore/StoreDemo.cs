// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Core.Logging;

using Google.Protobuf.WellKnownTypes;

using Grpc.Core;
using Grpc.Net.Client;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using Client = GoldBull.Core.Logging.Log;
using Wire = GoldBull.Core.Logging.LogEntry;

namespace GoldBull.LogMgmt.CustomStore;

/// <summary>Runs the log service over the file store, sends entries to it as a client would and shows the files.</summary>
internal static class StoreDemo
{
	private const string SHOP = "11111111-2222-3333-4444-555555555555";
	private const string BILLING = "22222222-2222-3333-4444-555555555555";

	public static async Task RunAsync(string directory, TextWriter output, CancellationToken cancellationToken = default)
	{
		WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
		builder.WebHost.UseSetting("urls", "http://127.0.0.1:0");
		builder.WebHost.ConfigureKestrel(static kestrel => kestrel.ConfigureEndpointDefaults(static endpoint => endpoint.Protocols = HttpProtocols.Http2));
		builder.Logging.SetMinimumLevel(LogLevel.Error);
		// The one registration that chooses the store.
		builder.Services.AddSingleton<ILogRepository>(_ => new FileLogRepository(directory));
		builder.Services.AddGrpc();
		WebApplication service = builder.Build();
		await using (service.ConfigureAwait(false))
		{
			// No authorizer, so every caller is believed: see the IngestService sample.
			service.MapGrpcService<GrpcLogApi>();
			await service.StartAsync(cancellationToken).ConfigureAwait(false);
			string address = service.Services.GetRequiredService<IServer>().Features.GetRequiredFeature<IServerAddressesFeature>().Addresses.First();

			using GrpcChannel channel = GrpcChannel.ForAddress(address);
			Client.LogClient client = new(channel);
			_ = await client.WriteAsync(Entry(SHOP, LogEntryLevel.Information, "Order 1001 placed"), cancellationToken: cancellationToken)
				.ConfigureAwait(false);
			using AsyncClientStreamingCall<Wire, Empty> stream = client.Stream(cancellationToken: cancellationToken);
			await stream.RequestStream.WriteAsync(Entry(SHOP, LogEntryLevel.Error, "Order 1002 failed"), cancellationToken).ConfigureAwait(false);
			await stream.RequestStream.WriteAsync(Entry(BILLING, LogEntryLevel.Warning, "Invoice 77 is overdue"), cancellationToken).ConfigureAwait(false);
			await stream.RequestStream.CompleteAsync().ConfigureAwait(false);
			_ = await stream.ResponseAsync.ConfigureAwait(false);
		}

		foreach (string file in System.IO.Directory.EnumerateFiles(directory, "*.jsonl", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
		{
			await output.WriteLineAsync(Path.GetRelativePath(directory, file)).ConfigureAwait(false);
			foreach (string line in await File.ReadAllLinesAsync(file, cancellationToken).ConfigureAwait(false))
			{
				await output.WriteLineAsync("  " + line).ConfigureAwait(false);
			}
		}
	}

	private static Wire Entry(string application, LogEntryLevel level, string message)
		=> new() { ApplicationId = application, Timestamp = Timestamp.FromDateTimeOffset(DateTimeOffset.UtcNow), Level = level, Message = message };
}
