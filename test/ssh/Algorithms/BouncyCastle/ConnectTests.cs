// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Algorithms.BouncyCastle.Doubles;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace GoldBull.Ssh.Algorithms.BouncyCastle;

/// <summary>
/// A connection of the client to the server of the libraries with each key exchange method of the package, an Ed25519
/// host key and an Ed25519 user key.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConnectTests : IDisposable
{
	private const string USER = "alice";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public ConnectTests()
	{
		_timeout.CancelAfter(TimeSpan.FromMinutes(2));
	}

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Theory]
	[InlineData("curve25519-sha256")]
	[InlineData("curve25519-sha256@libssh.org")]
	[InlineData("diffie-hellman-group14-sha256")]
	[InlineData("diffie-hellman-group16-sha512")]
	[InlineData("diffie-hellman-group18-sha512")]
	[InlineData("diffie-hellman-group-exchange-sha256")]
	[InlineData("diffie-hellman-group14-sha1")]
	[InlineData("diffie-hellman-group-exchange-sha1")]
	[InlineData("diffie-hellman-group1-sha1")]
	public async Task Client_ConnectsToTheServer(string keyExchange)
	{
		using ISshPrivateKey hostKey = SshEd25519KeyType.Generate();
		using ISshPrivateKey userKey = SshEd25519KeyType.Generate();
		await using SshTestNetwork network = new();

		ServiceCollection serverServices = new();
		ISshServerBuilder server = serverServices.AddSshServer();
		server.ConfigureAlgorithms(static scope => AddAll(scope));
		server.AddHostKey(AlgorithmHost.OWNER, "ed25519", hostKey);
		server.UsePublicKeyVerifier(AlgorithmHost.OWNER, new OneKey(userKey.PublicKey));
		server.AddAuthorizationPolicy(AlgorithmHost.OWNER, "all", new AllowAll());
		server.UseListener(AlgorithmHost.OWNER, network);
		await using ServiceProvider serverProvider = serverServices.BuildServiceProvider();

		ServiceCollection clientServices = new();
		ISshClientBuilder client = clientServices.AddSshClient();
		client.ConfigureTransport(transport => transport.UseCarrierConnector(AlgorithmHost.OWNER, network));
		client.ConfigureAlgorithms(scope => AddAll(scope).UpdateAlgorithmOrder(
			AlgorithmHost.OWNER,
			SshAlgorithmCategory.KeyExchange,
			names => [keyExchange, .. names.Where(name => name != keyExchange)]));
		await using ServiceProvider clientProvider = clientServices.BuildServiceProvider();

		IHostedService[] hosted = [.. serverProvider.GetServices<IHostedService>()];
		foreach (IHostedService service in hosted)
		{
			await service.StartAsync(Token);
		}

		await using (ISshConnection connection = await clientProvider.GetRequiredService<ISshClient>().ConnectAsync(
			new SshConnectionIdentity
			{
				HostName = "server.example.test",
				UserName = USER,
				HostTrust = new SshHostTrust { Verifier = new PinnedKey(hostKey.PublicKey) },
				Credentials = new SshCredentialSet { Methods = [new SshPublicKeyAuthenticationMethod(userKey)] },
			},
			Token))
		{
			Assert.Equal(keyExchange, connection.Algorithms.KeyExchange);
			Assert.Equal("ssh-ed25519", connection.Algorithms.HostKey);
		}

		foreach (IHostedService service in hosted)
		{
			await service.StopAsync(new CancellationToken(canceled: true));
		}
	}

	private static ISshAlgorithmsBuilder AddAll(ISshAlgorithmsBuilder scope) =>
		scope.AddBouncyCastleAlgorithms(AlgorithmHost.OWNER).AddBouncyCastleSha1KeyExchanges(AlgorithmHost.OWNER);

	private sealed class OneKey(SshPublicKey allowed) : ISshPublicKeyVerifier
	{
		public ValueTask<SshPublicKeyVerification> VerifyAsync(SshPublicKeyAttempt attempt, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPublicKeyVerification
			{
				Accepted = attempt.UserName == USER && attempt.PublicKey.Blob.Span.SequenceEqual(allowed.Blob.Span),
			});
	}

	private sealed class AllowAll : ISshAuthorizationPolicy
	{
		public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(SshAuthorizationDecision.Allow);
	}

	private sealed class PinnedKey(SshPublicKey trusted) : ISshHostKeyVerifier
	{
		public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshHostKeyVerification
			{
				Decision = context.HostKey.Blob.Span.SequenceEqual(trusted.Blob.Span) ? SshHostKeyDecision.Trusted : SshHostKeyDecision.Unknown,
			});
	}
}
