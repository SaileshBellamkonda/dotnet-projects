// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using GoldBull.Ssh.Server.Doubles;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Server.Hosting;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed class HostingTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public HostingTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Theory]
	[InlineData("ecdsa-sha2-nistp256", "ecdsa-sha2-nistp384")]
	[InlineData("ecdsa-sha2-nistp384", "ecdsa-sha2-nistp256")]
	[Trait("Case", "TC-SERVER-022")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host key owns the key it is given.")]
	public async Task Handshake_TwoHostKeys_EachClientGetsTheKeyOfItsAlgorithm(string offered, string removed)
	{
		using SshEcdsaPrivateKey added = new(ECDsa.Create(ECCurve.NamedCurves.nistP384));
		await using ServerHost host = await ServerHost.StartAsync(Token, configure: builder => builder.AddHostKey(ServerHost.OWNER, "added", added));
		CapturingVerifier verifier = new();

		await using ClientPeer client = await ClientPeer.HandshakeAsync(
			host.Listener.Connect(),
			Token,
			configure: ssh => ssh.ConfigureAlgorithms(algorithms => algorithms.RemovePublicKeyAlgorithm(ServerHost.OWNER, removed)),
			verifier: verifier);

		SshHostKeyContext seen = Assert.IsType<SshHostKeyContext>(verifier.Seen);
		Assert.Equal(offered, seen.Algorithm);
		Assert.Equal(offered == "ecdsa-sha2-nistp384", seen.HostKey.Blob.Span.SequenceEqual(added.PublicKey.Blob.Span));
		Assert.Equal(offered, client.Transport.Algorithms?.HostKey);
	}

	[Fact]
	[Trait("Case", "TC-SERVER-023")]
	public async Task Start_WithoutAHostKey_Fails()
	{
		await using ServerHost host = new(withHostKey: false);

		OptionsValidationException error = await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartServicesAsync(Token));

		Assert.Contains(error.Failures, static text => text.Contains(SshServerHandlerFeatureSeams.HOST_KEY, StringComparison.Ordinal));
	}

	[Fact]
	[Trait("Case", "TC-SERVER-025")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server disposes the listener it was given.")]
	public async Task GenericHost_StartAndStop_ServerStartsAndDrainsWithIt()
	{
		QueueListener listener = new();
		TestCommands commands = new();
		using SshEcdsaPrivateKey hostKey = CreateHostKey();
		HostApplicationBuilder builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
		ISshServerBuilder server = builder.Services.AddSshServer();
		server.AddHostKey(ServerHost.OWNER, "test", hostKey);
		server.UseListener(ServerHost.OWNER, listener);
		server.UsePasswordVerifier(ServerHost.OWNER, new ServerHost.AnyUserPassword());
		server.AddAuthorizationPolicy(ServerHost.OWNER, "test", new ServerHost.AllowEverything());
		server.UseCommandHandler(ServerHost.OWNER, commands);
		using IHost host = builder.Build();

		await host.StartAsync(Token);
		await using ClientPeer client = await ClientPeer.LoginAsync(listener.Connect(), Token);
		Assert.Equal("hosted", await client.RunAsync("hosted", Token));
		Task stop = host.StopAsync(Token);
		await listener.Disposed.WaitAsync(Token);
		Assert.False(stop.IsCompleted);
		await client.Connection.DisconnectAsync(cancellationToken: Token);
		await stop.WaitAsync(Token);

		Assert.Equal("hosted", Assert.Single(commands.Started).Command);
	}

	[Fact]
	[Trait("Case", "TC-SERVER-025")]
	public async Task GenericHost_ConfigurationError_FailsTheStart()
	{
		using SshEcdsaPrivateKey hostKey = CreateHostKey();
		HostApplicationBuilder builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
		ISshServerBuilder server = builder.Services.AddSshServer();
		server.AddHostKey(ServerHost.OWNER, "test", hostKey);
		server.UsePasswordVerifier(ServerHost.OWNER, new ServerHost.AnyUserPassword());
		server.AddAuthorizationPolicy(ServerHost.OWNER, "test", new ServerHost.AllowEverything());
		server.UpdateListenOptions(ServerHost.OWNER, listen =>
		{
			listen.Addresses.Add("127.0.0.1");
			listen.Port = 70000;
		});
		using IHost host = builder.Build();

		OptionsValidationException error = await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartAsync(Token));

		Assert.Contains(error.Failures, static text => text.Contains(nameof(SshServerListenOptions.Port), StringComparison.Ordinal));
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host key owns the key it is given.")]
	private static SshEcdsaPrivateKey CreateHostKey() => new(ECDsa.Create(ECCurve.NamedCurves.nistP256));

	private sealed class CapturingVerifier : ISshHostKeyVerifier
	{
		public SshHostKeyContext? Seen { get; private set; }

		public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default)
		{
			Seen = context;

			return ValueTask.FromResult(new SshHostKeyVerification { Decision = SshHostKeyDecision.Trusted });
		}
	}
}
