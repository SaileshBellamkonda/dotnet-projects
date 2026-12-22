// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.PublicKeys.Doubles;

namespace GoldBull.Ssh.PublicKeys;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed partial class PublicKeySubsystemTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public PublicKeySubsystemTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	[Theory]
	[InlineData(2u)]
	[InlineData(9u)]
	[Trait("Case", "TC-PKSUB-001")]
	public async Task Version_IsSentOnce_AndBothUseTheLowerOne(uint version)
	{
		await using PublicKeyHost host = await PublicKeyHost.StartAsync(Token);
		SubsystemWire wire = await host.OpenWireAsync(await host.ConnectAsync(Token), Token);

		uint server = await wire.ExchangeVersionsAsync(version, Token);
		await wire.SendAsync("list", Token);

		Assert.Equal(2u, server);
		// The next packet answers the request: no second version came.
		Assert.Equal(SshPublicKeyStatus.Success, await wire.ReadStatusAsync(Token));
	}

	[Fact]
	[Trait("Case", "TC-PKSUB-002")]
	public async Task HigherClientVersion_UsesTheServers()
	{
		await using PublicKeyHost host = await PublicKeyHost.StartAsync(Token);
		host.Keys.Seed("alice", TestKeys.Make());
		SubsystemWire wire = await host.OpenWireAsync(await host.ConnectAsync(Token), Token);

		Assert.Equal(2u, await wire.ExchangeVersionsAsync(9, Token));
		await wire.SendAsync("list", Token);

		// A version 2 answer has no namespace attribute.
		SubsystemPacket? entry = await wire.ReadAsync(Token);
		Assert.Equal("publickey", entry?.Name);
		entry!.Data.ReadString();
		entry.Data.ReadString();
		Assert.Equal(0u, entry.Data.ReadUInt32());
		Assert.Equal(0, entry.Data.Remaining);
		Assert.Equal(SshPublicKeyStatus.Success, await wire.ReadStatusAsync(Token));
	}

	[Fact]
	[Trait("Case", "TC-PKSUB-003")]
	public async Task VersionBelow2_GetsAStatus_AndOnlyTheSubsystemCloses()
	{
		await using PublicKeyHost host = await PublicKeyHost.StartAsync(Token);
		ISshConnection connection = await host.ConnectAsync(Token);
		SubsystemWire wire = await host.OpenWireAsync(connection, Token);

		await wire.SendAsync("version", Token, fields => fields.WriteUInt32(1));
		SubsystemPacket? packet = await wire.ReadAsync(Token);

		// The server's own version may come first.
		if (packet?.Name == "version")
		{
			packet = await wire.ReadAsync(Token);
		}

		Assert.Equal("status", packet?.Name);
		Assert.Equal((uint)SshPublicKeyStatus.VersionNotSupported, packet!.Data.ReadUInt32());
		Assert.Null(await wire.ReadAsync(Token));
		SubsystemWire again = await host.OpenWireAsync(connection, Token);
		Assert.Equal(2u, await again.ExchangeVersionsAsync(2, Token));
	}

	[Fact]
	[Trait("Case", "TC-PKSUB-004")]
	public async Task Client_SendsTheNextRequestOnlyAfterTheStatus()
	{
		DelayingServer server = new();
		await using PublicKeyHost host = await PublicKeyHost.StartAsync(Token, new PublicKeyHostSettings { Raw = server });
		SshPublicKeyClient client = await host.OpenClientAsync(Token);

		Task first = client.AddAsync(new SshAuthorizedKey { Key = TestKeys.Make() }, cancellationToken: Token);
		Task second = client.AddAsync(new SshAuthorizedKey { Key = TestKeys.Make() }, cancellationToken: Token);
		await Task.WhenAll(first, second);
		await server.Done.Task.WaitAsync(Token);

		Assert.False(server.SecondCameEarly);
		Assert.Equal(["add", "add"], server.Requests);
	}

	[Fact]
	[Trait("Case", "TC-PKSUB-005")]
	public async Task AddedKey_IsListedWithItsComment()
	{
		await using PublicKeyHost host = await PublicKeyHost.StartAsync(Token);
		SshPublicKeyClient client = await host.OpenClientAsync(Token);
		SshPublicKey key = TestKeys.Make();

		await client.AddAsync(new SshAuthorizedKey { Key = key, Options = [new("comment", "laptop", false)] }, cancellationToken: Token);
		IReadOnlyList<SshAuthorizedKey> listed = await client.ListAsync(cancellationToken: Token);

		SshAuthorizedKey entry = Assert.Single(listed);
		Assert.Equal(key.Blob.ToArray(), entry.Key.Blob.ToArray());
		Assert.Equal("laptop", Assert.Single(entry.Options, option => option.Name == "comment").Value);
		Assert.Single(host.Keys.Of("alice"));
	}

	[Fact]
	[Trait("Case", "TC-PKSUB-006")]
	public async Task Remove_OfARemovedKey_IsNotFound()
	{
		await using PublicKeyHost host = await PublicKeyHost.StartAsync(Token);
		SshPublicKey key = TestKeys.Make();
		host.Keys.Seed("alice", key);
		SshPublicKeyClient client = await host.OpenClientAsync(Token);

		await client.RemoveAsync(key, cancellationToken: Token);

		Assert.Empty(host.Keys.Of("alice"));
		await AssertStatusAsync(SshPublicKeyStatus.KeyNotFound, client.RemoveAsync(key, cancellationToken: Token));
	}

	[Fact]
	[Trait("Case", "TC-PKSUB-007")]
	public async Task ListAttributes_NamesEachSupportedOne()
	{
		PublicKeyHostSettings settings = new()
		{
			Subsystem = options =>
			{
				options.Attributes.Clear();
				options.Attributes.Add(new("comment", false));
				options.Attributes.Add(new("from", true));
			},
		};
		await using PublicKeyHost host = await PublicKeyHost.StartAsync(Token, settings);
		SshPublicKeyClient client = await host.OpenClientAsync(Token);

		IReadOnlyList<SshPublicKeyAttributeSupport> attributes = await client.ListAttributesAsync(Token);

		Assert.Equal([new("comment", false), new("from", true)], attributes);
	}

	[Fact]
	[Trait("Case", "TC-PKSUB-008")]
	public async Task UnknownRequest_GetsAStatus_AndTheSubsystemStaysOpen()
	{
		await using PublicKeyHost host = await PublicKeyHost.StartAsync(Token);
		SubsystemWire wire = await host.OpenWireAsync(await host.ConnectAsync(Token), Token);
		await wire.ExchangeVersionsAsync(2, Token);

		await wire.SendAsync("frobnicate", Token);

		Assert.Equal(SshPublicKeyStatus.RequestNotSupported, await wire.ReadStatusAsync(Token));
		await wire.SendAsync("list", Token);
		Assert.Equal(SshPublicKeyStatus.Success, await wire.ReadStatusAsync(Token));
	}

	public void Dispose() => _timeout.Dispose();

	private static async Task AssertStatusAsync(SshPublicKeyStatus expected, Task request)
	{
		SshPublicKeySubsystemException failure = await Assert.ThrowsAsync<SshPublicKeySubsystemException>(() => request);

		Assert.Equal(expected, failure.Status);
	}

	/// <summary>A server side that holds back its first status and watches for an early second request.</summary>
	private sealed class DelayingServer : ISshSubsystem
	{
		public string Name => SshPublicKeySubsystemNames.PUBLICKEY;

		public TaskCompletionSource Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public List<string> Requests { get; } = [];

		public bool SecondCameEarly { get; private set; }

		public async ValueTask RunAsync(ISshSubsystemRequest request, CancellationToken cancellationToken = default)
		{
			await using ISshChannel channel = await request.AcceptAsync(cancellationToken).ConfigureAwait(false);
			SubsystemWire wire = new(channel.Stream);
			await wire.SendAsync("version", cancellationToken, fields => fields.WriteUInt32(2)).ConfigureAwait(false);
			await wire.ReadAsync(cancellationToken).ConfigureAwait(false);
			Requests.Add((await wire.ReadAsync(cancellationToken).ConfigureAwait(false))!.Name);

			Task<SubsystemPacket?> next = wire.ReadAsync(cancellationToken);
			SecondCameEarly = await Task.WhenAny(next, Task.Delay(TimeSpan.FromMilliseconds(300), cancellationToken)).ConfigureAwait(false) == next;
			await SucceedAsync(wire, cancellationToken).ConfigureAwait(false);
			Requests.Add((await next.ConfigureAwait(false))!.Name);
			await SucceedAsync(wire, cancellationToken).ConfigureAwait(false);
			Done.TrySetResult();

			// The channel stays until the client closes it.
			await wire.ReadAsync(cancellationToken).ConfigureAwait(false);
		}

		private static Task SucceedAsync(SubsystemWire wire, CancellationToken cancellationToken) =>
			wire.SendAsync("status", cancellationToken, fields => fields.WriteUInt32(0).WriteString("ok").WriteString("en"));
	}
}
