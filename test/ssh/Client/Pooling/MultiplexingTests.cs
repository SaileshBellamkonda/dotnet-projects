// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Client.Doubles;

namespace GoldBull.Ssh.Client.Pooling;

/// <summary>Several channels of pooled connections (RFC 4254 section 5).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed class MultiplexingTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public MultiplexingTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	[Fact]
	[Trait("Case", "TC-CLIENT-007")]
	public async Task ConcurrentCommands_ShareOneConnection_WithoutMixingResults()
	{
		ProgramDouble echoing = new()
		{
			BeforeAnswer = static async (server, request, token) =>
			{
				PeerDataReader reader = new(request.Data);
				await server.Stream.WriteAsync(reader.ReadString(), token);
				await server.Stream.FlushAsync(token);
			},
		};
		await using ServingServer server = new(echoing.Configure);
		await using TestClient client = PoolClient.Create(server);
		SshConnectionIdentity identity = PoolClient.Identity();
		SshSessionClient sessions = new();
		string[] commands = [.. Enumerable.Range(0, 10).Select(static index => $"command-{index}")];

		string[] results = await Task.WhenAll(commands.Select(async command =>
		{
			ISshChannel channel = await client.Pool.OpenChannelAsync(identity, SshChannelTypes.SESSION, cancellationToken: Token);
			await using ISshRemoteProgram program = await sessions.StartCommandAsync(channel, command, cancellationToken: Token);

			return await SessionFixture.ReadTextAsync(program.Channel.Stream, command, Token);
		}));

		Assert.Equal(commands, results);
		Assert.Equal(1, server.Connector.Attempts);
	}

	[Fact]
	[Trait("Case", "TC-CLIENT-008")]
	public async Task RefusedChannel_IsOpenedOnAnotherConnection()
	{
		ProgramDouble program = new();
		await using ServingServer server = new(options =>
		{
			program.Configure(options);
			options.Limits = new SshLimits { MaximumChannels = 2 };
		});
		await using TestClient client = PoolClient.Create(server);
		SshConnectionIdentity identity = PoolClient.Identity();

		ISshChannel[] channels = await Task.WhenAll(Enumerable.Range(0, 3)
			.Select(_ => client.Pool.OpenChannelAsync(identity, SshChannelTypes.SESSION, cancellationToken: Token).AsTask()));

		Assert.Equal(3, channels.Distinct().Count());
		Assert.Equal(2, server.Connector.Attempts);
	}

	public void Dispose() => _timeout.Dispose();
}
