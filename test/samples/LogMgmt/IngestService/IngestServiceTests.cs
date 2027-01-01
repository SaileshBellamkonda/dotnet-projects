// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Core.Logging;
using GoldBull.LogMgmt.Samples.Database;

using Google.Protobuf.WellKnownTypes;

using Grpc.Core;
using Grpc.Net.Client;

using Npgsql;

using Wire = GoldBull.Core.Logging.LogEntry;

namespace GoldBull.LogMgmt.IngestService;

/// <summary>Who the sample service accepts, and under which application an entry is stored.</summary>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class IngestServiceTests
{
	private const string APPLICATION = "2b033518-9828-47e8-8fd7-5b21113465c1";
	private const string KEY = "a-key-of-this-test-only";

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	public async Task OnlyACallWithAKeyIsStored_UnderTheApplicationOfTheKey()
	{
		DockerEngineStatus engine = await DockerEngineProbe.CheckAsync(Token);
		if (!engine.IsAvailable)
		{
			Assert.Skip(engine.Reason ?? "No Docker engine is reachable.");
		}

		using StringWriter output = new(CultureInfo.InvariantCulture);
		await using IngestHost host = await IngestHost.StartAsync(
			["--urls", "http://127.0.0.1:0", $"--Sample:ApiKeys:{APPLICATION}={KEY}", "--Sample:PostgreSql:ConnectionString="], output, Token);
		using GrpcChannel channel = GrpcChannel.ForAddress(host.Address);
		Log.LogClient client = new(channel);

		await client.WriteAsync(Entry("stored", string.Empty), new Metadata { { "x-api-key", KEY } }, cancellationToken: Token);
		RpcException without = await Assert.ThrowsAsync<RpcException>(
			async () => await client.WriteAsync(Entry("no key", APPLICATION), cancellationToken: Token));
		RpcException wrong = await Assert.ThrowsAsync<RpcException>(
			async () => await client.WriteAsync(Entry("wrong key", APPLICATION), new Metadata { { "x-api-key", "guess" } }, cancellationToken: Token));
		RpcException other = await Assert.ThrowsAsync<RpcException>(
			async () => await client.WriteAsync(
				Entry("another application", "11111111-2222-3333-4444-555555555555"), new Metadata { { "x-api-key", KEY } }, cancellationToken: Token));

		Assert.Equal(
			(StatusCode.Unauthenticated, StatusCode.Unauthenticated, StatusCode.PermissionDenied),
			(without.StatusCode, wrong.StatusCode, other.StatusCode));
		await using NpgsqlConnection connection = new(host.ConnectionString);
		await connection.OpenAsync(Token);
		await using NpgsqlCommand command = new("SELECT string_agg(application_id || ' ' || message, ',') FROM logging.logs", connection);
		Assert.Equal($"{APPLICATION} stored", await command.ExecuteScalarAsync(Token));
	}

	[Fact]
	public async Task WithoutAConfiguredKey_OnlyDevelopmentOnLoopbackMakesOne()
	{
		using StringWriter output = new(CultureInfo.InvariantCulture);

		SampleStartupException production = await Assert.ThrowsAsync<SampleStartupException>(
			() => IngestHost.StartAsync(["--environment", "Production", "--urls", "http://127.0.0.1:0"], output, Token));
		SampleStartupException open = await Assert.ThrowsAsync<SampleStartupException>(
			() => IngestHost.StartAsync(["--environment", "Development", "--urls", "http://0.0.0.0:0"], output, Token));

		Assert.Contains("Sample:ApiKeys", production.Message, StringComparison.Ordinal);
		Assert.Contains("loopback", open.Message, StringComparison.Ordinal);
	}

	private static Wire Entry(string message, string applicationId) => new()
	{
		ApplicationId = applicationId,
		Timestamp = Timestamp.FromDateTimeOffset(DateTimeOffset.UtcNow),
		Level = LogEntryLevel.Information,
		Message = message,
	};
}
