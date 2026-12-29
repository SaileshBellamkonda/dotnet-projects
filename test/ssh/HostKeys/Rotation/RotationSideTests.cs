// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.HostKeys.Rotation.Doubles;
using GoldBull.Ssh.TestKit.InMemory;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.HostKeys.Rotation;

/// <summary>A client and a server of one name in one container, each with its own settings of rotation.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RotationSideTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly TestKey _current = TestKey.Ecdsa();
	private readonly TestKey _other = TestKey.Ecdsa();

	public RotationSideTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	public void Dispose()
	{
		_current.Dispose();
		_other.Dispose();
		_timeout.Dispose();
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-ROTATE-029")]
	public async Task LimitOfTheServer_DoesNotReachTheClientOfItsName(bool serverFirst)
	{
		static void Server(IServiceCollection services) => services.AddSshServer().AddHostKeyRotation(RotationHost.OWNER, OneKey);
		InMemoryCarrierConnector connector = new();
		RotationStore store = new(RotationHost.Known(_current));
		await using RotationServer server = await RotationServer.StartAsync(connector, [_current.Key, _other.Key], Token);
		await using RotationClient client = new(
			connector,
			store,
			before: serverFirst ? Server : null,
			also: serverFirst ? null : builder => Server(builder.Services));

		await using ISshConnection connection = await client.ConnectAsync(Token);

		await store.Added.ReadAsync(Token);
		Assert.True(store.Holds(_other.Blob));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-ROTATE-030")]
	public async Task LimitOfTheClient_DoesNotReachTheServerOfItsName(bool clientFirst)
	{
		static void Client(IServiceCollection services) => services.AddSshClient().AddHostKeyRotation(RotationHost.OWNER, OneKey);

		Assert.True(await ProvesTwoKeysAsync(clientFirst ? Client : null, clientFirst ? null : Client));
	}

	[Fact]
	[Trait("Case", "TC-ROTATE-031")]
	public async Task LimitOfBothSides_ReachesTheServer() => Assert.False(await ProvesTwoKeysAsync(
		before: static services => services.AddSsh().AddHostKeyRotation(RotationHost.OWNER, OneKey),
		after: null));

	private static void OneKey(SshHostKeyRotationOptions options) => options.MaximumAdvertisedKeys = 1;

	private async Task<bool> ProvesTwoKeysAsync(Action<IServiceCollection>? before, Action<IServiceCollection>? after)
	{
		InMemoryCarrierConnector connector = new();
		await using RotationServer server = await RotationServer.StartAsync(
			connector,
			[_current.Key, _other.Key],
			Token,
			before: before,
			also: builder => after?.Invoke(builder.Services));
		await using RawClient client = await RawClient.ConnectAsync(connector, Token);

		return (await client.ProveAsync(Token, _current.Blob, _other.Blob)).Succeeded;
	}
}
