// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.NetTiller.Core.Endpoints;
using GoldBull.NetTiller.Core.Operations;
using GoldBull.NetTiller.Protocol.RestConf.Loopback;
using GoldBull.NetTiller.Testing;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Tests of the replay of a recorded session through the exchange of the client. The session is recorded by a client over the loopback server, written by the file sink of a domain, and read by
/// <see cref="ReplayMessageTransport"/>, which answers a second client with no device behind it. What a replay does with a request that the recording lacks is that of <see cref="ReplayMode"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The exchange owns the authentication that the factory hands it, and the client disposes the exchange.")]
public sealed class RestConfReplayTests
{
	private const string HOST = "device.invalid";

	private const string PATH = "ex:interfaces/interface=eth0";

	private const string SEED_LEAF = "canary-seed-leaf-91c2";

	private const string REQUEST_LEAF = "canary-request-leaf-5d07";

	private const string MASK = "********";

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that a recorded session is replayed to the same results: the same statuses, entity tags, times and bodies, for a read, a missing resource, a replace and a delete.
	/// </summary>
	[Fact]
	public async Task ARecordedSession_IsReplayedToTheSameResults()
	{
		(string recording, RestConfResponse[] live) = await RecordAsync(Session);

		(RestConfResponse[] replayed, ReplayMessageTransport replay) = await ReplayResultsAsync(recording, ReplayMode.Strict, Session);

		Assert.Equal(5, replayed.Length);
		Assert.Equal(live.Select(Describe), replayed.Select(Describe));
		Assert.Equal([200, 404, 204, 200, 204], replayed.Select(static response => response.StatusCode));
		Assert.Empty(replay.Mismatches);
		Assert.NotNull(replayed[0].ETag);
		Assert.NotNull(replayed[0].LastModified);
	}

	/// <summary>
	/// Verifies that what the recording holds is what the redaction left: a value at a redacted name is the mask in the replayed answer, and the recording holds no canary value at all, so it can be committed.
	/// </summary>
	[Fact]
	public async Task ARecording_HoldsNoSecret_AndReplaysTheMask()
	{
		(string recording, _) = await RecordAsync(Secrets);

		(RestConfResponse[] replayed, _) = await ReplayResultsAsync(recording, ReplayMode.Strict, Secrets);

		Assert.DoesNotContain(SEED_LEAF, recording, StringComparison.Ordinal);
		Assert.DoesNotContain(REQUEST_LEAF, recording, StringComparison.Ordinal);
		Assert.DoesNotContain("restconf-canary-password", recording, StringComparison.Ordinal);
		Assert.Contains($"\"password\":\"{MASK}\"", replayed[0].Payload!.Content, StringComparison.Ordinal);
		Assert.Equal(204, replayed[1].StatusCode);
	}

	/// <summary>
	/// Verifies that a strict replay fails a request that the recording lacks with the exception of the replay, which says no value of the request, and a lenient replay answers with the one exchange that
	/// is left, notes the difference and holds no value either.
	/// </summary>
	/// <param name="strict">Whether the replay is strict.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task ARequestThatIsNotRecorded_FailsAStrictReplay_AndIsNotedByALenientOne(bool strict)
	{
		(string recording, _) = await RecordAsync(static async (client, lease, token) => [await client.GetAsync(lease, new() { Path = PATH }, token)]);
		await using ReplayHost host = await ReplayHost.CreateAsync(recording, strict ? ReplayMode.Strict : ReplayMode.Tolerant);
		await using DeviceEndpointLease lease = await host.OpenAsync(Token);
		RestConfRequest other = new() { Path = "ex:interfaces/interface=eth9" };

		if (strict)
		{
			ReplayMismatchException failure = await Assert.ThrowsAsync<ReplayMismatchException>(() => host.Client.GetAsync(lease, other, Token));
			Assert.Equal(ReplayMode.Strict, failure.Mode);
		}
		else
		{
			RestConfResponse answered = await host.Client.GetAsync(lease, other, Token);
			Assert.Equal(200, answered.StatusCode);
		}

		MessageReplayMismatch mismatch = Assert.Single(host.Replay.Mismatches);
		Assert.Equal("restconf.get", mismatch.Operation);
		Assert.Contains("/restconf/data/ex:interfaces/interface=eth0\n", mismatch.Expected, StringComparison.Ordinal);
		Assert.Contains("/restconf/data/ex:interfaces/interface=eth9\n", mismatch.Actual, StringComparison.Ordinal);
		Assert.DoesNotContain(SEED_LEAF, $"{mismatch.Expected}{mismatch.Actual}", StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a recording whose answer was not kept, because its body could not be redacted, is refused rather than replayed with a gap.
	/// </summary>
	[Fact]
	public async Task ARecordingWithAWithheldBody_CannotBeReplayed()
	{
		(string recording, _) = await RecordAsync(
			static async (client, lease, token) => [.. await Try(client.GetAsync(lease, new() { Path = PATH }, token))],
			static server => server.Faults.Add(RestConfFault.MalformedBody));
		using MemoryStream stream = new(Encoding.UTF8.GetBytes(recording));

		InvalidDataException refusal = await Assert.ThrowsAsync<InvalidDataException>(() => ReplayMessageTransport.FromTranscriptAsync(stream, ReplayMode.Strict, cancellationToken: Token).AsTask());

		Assert.Equal("The recording holds a message whose body was not recorded, so it cannot be replayed.", refusal.Message);
	}

	private static async Task<RestConfResponse[]> Try(Task<RestConfResponse> call)
	{
		try
		{
			return [await call];
		}
		catch (DeviceProtocolException)
		{
			return [];
		}
	}

	// What a result is, as far as a replay must reproduce it. A body at a redacted name differs by the mask, so the sessions that compare bodies hold none.
	private static (int Status, bool Found, string? ETag, string? Modified, string? Content) Describe(RestConfResponse response) =>
		(response.StatusCode, response.Found, response.ETag, response.LastModified?.ToString("O"), response.Payload?.Content);

	private static RestConfPayload Json(string name, int mtu, string? password = null) => new()
	{
		Encoding = RestConfEncoding.Json,
		Content = $$"""{"ex:interface":[{"name":"{{name}}","mtu":{{mtu}}{{(password is null ? string.Empty : $",\"password\":\"{password}\"")}}}]}""",
	};

	private static RestConfContractHarness Harness(DirectoryInfo directory)
	{
		RestConfContractHarness harness = new(core: options => options.SessionLogDirectory = directory.FullName);
		harness.Server.Data.DefineList("interface", "name");
		harness.Server.Data.Seed($$$"""{"ex:interfaces":{"interface":[{"name":"eth0","mtu":1500,"password":"{{{SEED_LEAF}}}"}]}}""");
		return harness;
	}

	// The calls of the first session: a read, a miss, a replace in the other encoding's turn, a read in XML and a delete.
	private static async Task<RestConfResponse[]> Session(IRestConfClient client, DeviceEndpointLease lease, CancellationToken token) =>
	[
		await client.GetAsync(lease, new() { Path = "ex:interfaces/interface=eth0/mtu" }, token),
		await client.GetAsync(lease, new() { Path = "ex:interfaces/interface=eth9" }, token),
		await client.PutAsync(lease, new() { Path = PATH, Body = Json("eth0", 9000) }, token),
		await client.GetAsync(lease, new() { Path = "ex:interfaces/interface=eth0/mtu", Encoding = RestConfEncoding.Xml }, token),
		await client.DeleteAsync(lease, new() { Path = PATH }, token),
	];

	// The calls of the session that holds values at redacted names.
	private static async Task<RestConfResponse[]> Secrets(IRestConfClient client, DeviceEndpointLease lease, CancellationToken token) =>
	[
		await client.GetAsync(lease, new() { Path = PATH }, token),
		await client.PutAsync(lease, new() { Path = PATH, Body = Json("eth0", 9000, REQUEST_LEAF) }, token),
	];

	// Records the session that the calls make over one lease of a client over the loopback server: the file of the domain, and the results the client gave.
	private static async Task<(string Recording, RestConfResponse[] Results)> RecordAsync(
		Func<IRestConfClient, DeviceEndpointLease, CancellationToken, Task<RestConfResponse[]>> calls, Action<RestConfLoopbackServer>? server = null)
	{
		DirectoryInfo directory = Directory.CreateTempSubdirectory("restconf-replay-");
		try
		{
			RestConfResponse[] results;
			await using (RestConfContractHarness harness = Harness(directory))
			{
				server?.Invoke(harness.Server);
				DeviceEndpointLease lease = await harness.ClientRunner.OpenEndpointAsync(harness.Client.CreateEndpointRequest(harness.Target(HOST)), Token);
				await using (lease)
				{
					results = await calls(harness.Client, lease, Token);
				}
			}

			return (await File.ReadAllTextAsync(Assert.Single(directory.GetFiles()).FullName, Token), results);
		}
		finally
		{
			directory.Delete(recursive: true);
		}
	}

	private static async Task<(RestConfResponse[] Results, ReplayMessageTransport Replay)> ReplayResultsAsync(
		string recording, ReplayMode mode, Func<IRestConfClient, DeviceEndpointLease, CancellationToken, Task<RestConfResponse[]>> calls)
	{
		await using ReplayHost host = await ReplayHost.CreateAsync(recording, mode);
		await using DeviceEndpointLease lease = await host.OpenAsync(Token);
		return (await calls(host.Client, lease, Token), host.Replay);
	}

	// A client with no device: its exchange is answered by the replay of a recording.
	private sealed class ReplayHost : IAsyncDisposable
	{
		private readonly ServiceProvider _provider;

		private ReplayHost(ServiceProvider provider, ReplayMessageTransport replay)
		{
			_provider = provider;
			Replay = replay;
		}

		internal ReplayMessageTransport Replay { get; }

		internal IRestConfClient Client => _provider.GetRequiredService<IRestConfClient>();

		internal static async Task<ReplayHost> CreateAsync(string recording, ReplayMode mode)
		{
			using MemoryStream stream = new(Encoding.UTF8.GetBytes(recording));
			ReplayMessageTransport replay = await ReplayMessageTransport.FromTranscriptAsync(stream, mode, cancellationToken: Token);
			RestConfTranscriptRecorder writer = new(
				new NoTranscript(), "restconf.replay", new NameBasedPayloadRedactor(new PayloadRedactionOptions(), SecretMasker.Empty), new(new PayloadRedactionOptions().RedactedNames), [], static secrets => new SecretMasker(secrets));

			ServiceCollection services = new();
			_ = services.AddSingleton<RestConfExchangeFactory>((options, time, authentication) => new RestConfReplayExchange(replay, writer, OperationOf, authentication));
			_ = services.AddNetTiller(static options => options.DeviceType = "generic").UseRestConfProtocol(static options =>
			{
				options.RootPath = "/restconf";
				options.AuthenticationMode = RestConfAuthenticationMode.Basic;
			});
			return new ReplayHost(services.BuildServiceProvider(), replay);
		}

		internal async Task<DeviceEndpointLease> OpenAsync(CancellationToken cancellationToken)
		{
			RestConfClient client = (RestConfClient)Client;
			DeviceTarget target = new(HOST) { Credentials = new DeviceCredentials("netops", "restconf-canary-password"), DeviceKey = HOST };
			return await _provider.GetRequiredService<IDeviceOperationRunner>().OpenEndpointAsync(client.CreateEndpointRequest(target), cancellationToken);
		}

		public ValueTask DisposeAsync() => _provider.DisposeAsync();

		private static string OperationOf(RestConfMessage request) =>
			request.Method == HttpMethod.Get ? "restconf.get" : request.Method == HttpMethod.Put ? "restconf.put" : "restconf.delete";
	}

	private sealed class NoTranscript : IOperationTranscript
	{
		public bool IsRecording => false;

		public void Record(TranscriptDirection direction, OperationPayload payload, string? correlation = null)
		{
		}

		public void RecordError(string correlation, NetTillerFailureKind kind)
		{
		}
	}
}
