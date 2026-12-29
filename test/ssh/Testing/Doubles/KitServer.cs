// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Testing.Doubles;

/// <summary>
/// A server of the libraries on the in-memory network: it lets the user of <see cref="KitClient"/> in and answers
/// every command with one line and status 0.
/// </summary>
internal sealed class KitServer : IAsyncDisposable
{
	private readonly SshEcdsaPrivateKey _hostKey = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
	private readonly ServiceProvider _provider;

	private KitServer(SshTestLinkOptions? linkOptions)
	{
		Network = new SshTestNetwork(linkOptions);
		ServiceCollection services = new();
		ISshServerBuilder builder = services.AddSshServer();
		builder.AddHostKey(KitClient.OWNER, "test", _hostKey);
		builder.UsePasswordVerifier(KitClient.OWNER, new OnePassword());
		builder.AddAuthorizationPolicy(KitClient.OWNER, "all", new AllowAll());
		builder.UseCommandHandler(KitClient.OWNER, new Uptime());
		builder.UseListener(KitClient.OWNER, Network);
		_provider = services.BuildServiceProvider();
	}

	public SshTestNetwork Network { get; }

	public SshPublicKey HostKey => _hostKey.PublicKey;

	public static async Task<KitServer> StartAsync(SshTestLinkOptions? linkOptions, CancellationToken cancellationToken)
	{
		KitServer server = new(linkOptions);
		server._provider.GetService<IStartupValidator>()?.Validate();

		foreach (IHostedService service in server._provider.GetServices<IHostedService>())
		{
			await service.StartAsync(cancellationToken).ConfigureAwait(false);
		}

		return server;
	}

	public async ValueTask DisposeAsync()
	{
		foreach (IHostedService service in _provider.GetServices<IHostedService>())
		{
			await service.StopAsync(new CancellationToken(canceled: true)).ConfigureAwait(false);
		}

		await _provider.DisposeAsync().ConfigureAwait(false);
		await Network.DisposeAsync().ConfigureAwait(false);
		_hostKey.Dispose();
	}

	private sealed class OnePassword : ISshPasswordVerifier
	{
		public ValueTask<SshPasswordVerification> VerifyAsync(SshPasswordAttempt attempt, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPasswordVerification
			{
				Status = attempt.Password.Span.SequenceEqual(KitClient.PASSWORD) ? SshPasswordStatus.Accepted : SshPasswordStatus.Rejected,
			});

		public ValueTask<SshPasswordVerification> ChangeAsync(SshPasswordAttempt attempt, ReadOnlyMemory<char> newPassword, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPasswordVerification { Status = SshPasswordStatus.Rejected });
	}

	private sealed class AllowAll : ISshAuthorizationPolicy
	{
		public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(SshAuthorizationDecision.Allow);
	}

	private sealed class Uptime : ISshCommandHandler
	{
		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server disposes the program it is given.")]
		public ValueTask<ISshSessionProgram> StartAsync(ISshServerSession session, string command, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<ISshSessionProgram>(new Program(session.Channel, cancellationToken));
	}

	private sealed class Program : ISshSessionProgram
	{
		public Program(ISshChannel channel, CancellationToken cancellationToken) => Completion = RunAsync(channel, cancellationToken);

		public Task<SshSessionExit> Completion { get; }

		public ValueTask ResizeAsync(SshTerminalSize size, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public ValueTask SignalAsync(string signalName, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public ValueTask<bool> BreakAsync(TimeSpan length, CancellationToken cancellationToken = default) => ValueTask.FromResult(false);

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;

		private static async Task<SshSessionExit> RunAsync(ISshChannel channel, CancellationToken cancellationToken)
		{
			await channel.Stream.WriteAsync("up 1 day\n"u8.ToArray(), cancellationToken).ConfigureAwait(false);

			return new SshSessionExit { ExitStatus = 0 };
		}
	}
}
