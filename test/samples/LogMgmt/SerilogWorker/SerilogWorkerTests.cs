// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using GoldBull.Core.Logging;

using Google.Protobuf.WellKnownTypes;

using Grpc.Core;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;

using Wire = GoldBull.Core.Logging.LogEntry;

namespace GoldBull.LogMgmt.SerilogWorker;

/// <summary>What the worker sample sends, and what is stored of it.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SerilogWorkerTests
{
	private static readonly string[] s_secrets = ["jane.doe", "555 010 4477", "4111111111111111"];

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	public async Task NoSensitiveValueLeavesTheProcess()
	{
		Recorder recorder = new();
		WebApplicationBuilder builder = WebApplication.CreateBuilder();
		builder.WebHost.UseSetting("urls", "http://127.0.0.1:0");
		builder.WebHost.ConfigureKestrel(static kestrel => kestrel.ConfigureEndpointDefaults(static endpoint => endpoint.Protocols = HttpProtocols.Http2));
		builder.Services.AddGrpc();
		builder.Services.AddSingleton(recorder);
		await using WebApplication service = builder.Build();
		service.MapGrpcService<RecordingLogService>();
		await service.StartAsync(Token);
		string address = service.Services.GetRequiredService<IServer>().Features.GetRequiredFeature<IServerAddressesFeature>().Addresses.First();

		using StringWriter output = new(CultureInfo.InvariantCulture);
		await Program.RunAsync([$"--Sample:LogService:Address={address}", "--Sample:LogService:ApiKey=k"], output, Token);

		Assert.Equal(3, recorder.Entries.Count);
		string sent = string.Join('\n', recorder.Entries.Select(static entry => entry.ToString()));
		Assert.All(s_secrets, secret => Assert.DoesNotContain(secret, sent, StringComparison.Ordinal));
		Assert.Contains("j*******@example.com", sent, StringComparison.Ordinal);
		Assert.Contains("1001", sent, StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Category", "Docker")]
	public async Task WithoutAnAddress_TheEntriesAreStoredMaskedByAServiceOfItsOwn()
	{
		DockerEngineStatus engine = await DockerEngineProbe.CheckAsync(Token);
		if (!engine.IsAvailable)
		{
			Assert.Skip(engine.Reason ?? "No Docker engine is reachable.");
		}

		using StringWriter output = new(CultureInfo.InvariantCulture);
		await Program.RunAsync(["--Sample:PostgreSql:ConnectionString="], output, Token);

		string shown = output.ToString();
		Assert.Contains("Stored:", shown, StringComparison.Ordinal);
		Assert.Contains("Order 1001 received from \"j*******@example.com\"", shown, StringComparison.Ordinal);
		Assert.All(s_secrets, secret => Assert.DoesNotContain(secret, shown, StringComparison.Ordinal));
	}

	private sealed class Recorder
	{
		public ConcurrentQueue<Wire> Entries { get; } = new();
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by gRPC.")]
	private sealed class RecordingLogService(Recorder recorder) : GoldBull.Core.Logging.Log.LogBase
	{
		public override async Task<Empty> Stream(IAsyncStreamReader<Wire> requestStream, ServerCallContext context)
		{
			while (await requestStream.MoveNext(context.CancellationToken))
			{
				recorder.Entries.Enqueue(requestStream.Current);
			}

			return new Empty();
		}
	}
}
