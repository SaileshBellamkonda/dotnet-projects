// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Keys;
using GoldBull.Ssh.Server.Authentication;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Handlers;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Certificates.Types.Doubles;

/// <summary>How a test server is set up.</summary>
internal sealed record ServerSetup
{
	public bool Certificates { get; init; } = true;

	public bool Weak { get; init; }

	public ISshPublicKeyVerifier? Users { get; init; }

	public ISshSigner? HostKey { get; init; }

	/// <summary>Gets a second host key, a plain one beside a certificate.</summary>
	public ISshSigner? PlainHostKey { get; init; }

	public bool DeniesForwarding { get; init; }

	/// <summary>Gets the name under which the server answers its one subsystem.</summary>
	public string Subsystem { get; init; } = "sftp";
}

/// <summary>A server that records what its sessions were asked to run.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
internal sealed class CertificateServer : ISshPasswordVerifier, ISshAuthorizationPolicy, ISshForwardingPolicy, ISshShellHandler, ISshCommandHandler, ISshSubsystem, IAsyncDisposable
{
	public const string OWNER = "tests";

	private readonly ServiceProvider _provider;
	private readonly SshEcdsaPrivateKey? _ownKey;
	private readonly ServerSetup _setup;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The key of the library owns it, and the server disposes that.")]
	private CertificateServer(ServerSetup setup)
	{
		_setup = setup;
		ServiceCollection services = new();
		ISshServerBuilder server = services.AddSshServer();
		server.UseListener(OWNER, Network);
		server.UsePasswordVerifier(OWNER, this);
		server.AddAuthorizationPolicy(OWNER, "test", this);
		ISshSigner hostKey = setup.HostKey ?? (_ownKey = new SshEcdsaPrivateKey(ECDsa.Create(ECCurve.NamedCurves.nistP256)));
		server.AddHostKey(OWNER, "test", hostKey);

		if (setup.PlainHostKey is not null)
		{
			server.AddHostKey(OWNER, "plain", setup.PlainHostKey);
		}
		// The tests of refused certificates fail far more often than one address may before it is locked out.
		server.UpdateDefenceOptions(OWNER, static options => options.LockoutFailures = 1000);
		server.UseShellHandler(OWNER, this);
		server.UseCommandHandler(OWNER, this);
		server.ConfigureChannels(channels => channels.AddSubsystem(OWNER, this));
		server.ConfigureForwarding(forwarding =>
		{
			forwarding.AddTcpForwarding(OWNER);
			forwarding.AddAgentForwarding(OWNER);
			forwarding.AddX11Forwarding(OWNER);
			forwarding.AddForwardingPolicy(OWNER, "test", this);
		});

		if (setup.Users is not null)
		{
			server.UsePublicKeyVerifier(OWNER, setup.Users);
		}

		if (setup.Certificates)
		{
			server.ConfigureAlgorithms(algorithms => algorithms.AddCertificates(OWNER));
		}

		if (setup.Weak)
		{
			server.ConfigureAlgorithms(algorithms => algorithms.AddWeakCertificateAlgorithms(OWNER));
		}

		_provider = services.BuildServiceProvider();
	}

	public CertificateNetwork Network { get; } = new();

	public ISshRegistry Registry => _provider.GetRequiredService<ISshRegistry>();

	string ISshSubsystem.Name => _setup.Subsystem;

	/// <summary>Gets the commands the server ran, <c>shell</c> for a shell and <c>subsystem</c> for its own.</summary>
	public ConcurrentQueue<string> Commands { get; } = new();

	public static async Task<CertificateServer> StartAsync(ServerSetup setup, CancellationToken cancellationToken)
	{
		CertificateServer server = new(setup);
		server._provider.GetService<IStartupValidator>()?.Validate();

		foreach (IHostedService service in server._provider.GetServices<IHostedService>())
		{
			await service.StartAsync(cancellationToken);
		}

		return server;
	}

	public ValueTask<SshPasswordVerification> VerifyAsync(SshPasswordAttempt attempt, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(new SshPasswordVerification { Status = SshPasswordStatus.Rejected });

	public ValueTask<SshPasswordVerification> ChangeAsync(SshPasswordAttempt attempt, ReadOnlyMemory<char> newPassword, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(new SshPasswordVerification { Status = SshPasswordStatus.Rejected });

	public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(SshAuthorizationDecision.Allow);

	public ValueTask<SshForwardingDecision> AuthorizeAsync(SshForwardingContext context, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(_setup.DeniesForwarding ? SshForwardingDecision.Deny : SshForwardingDecision.Allow);

	public ValueTask<ISshSessionProgram> StartAsync(ISshServerSession session, CancellationToken cancellationToken = default) => Start("shell");

	public ValueTask<ISshSessionProgram> StartAsync(ISshServerSession session, string command, CancellationToken cancellationToken = default) => Start(command);

	public async ValueTask RunAsync(ISshSubsystemRequest request, CancellationToken cancellationToken = default)
	{
		Commands.Enqueue("subsystem");
		await request.AcceptAsync(cancellationToken);
	}

	public async ValueTask DisposeAsync()
	{
		try
		{
			foreach (IHostedService service in _provider.GetServices<IHostedService>())
			{
				await service.StopAsync(new CancellationToken(canceled: true));
			}
		}
		finally
		{
			await Network.DisposeAsync();
			await _provider.DisposeAsync();
			_ownKey?.Dispose();
		}
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server disposes the program it is given.")]
	private ValueTask<ISshSessionProgram> Start(string command)
	{
		Commands.Enqueue(command);

		return ValueTask.FromResult<ISshSessionProgram>(new RunningProgram());
	}

	private sealed class RunningProgram : ISshSessionProgram
	{
		private readonly TaskCompletionSource<SshSessionExit> _exit = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public Task<SshSessionExit> Completion => _exit.Task;

		public ValueTask ResizeAsync(SshTerminalSize size, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public ValueTask SignalAsync(string signalName, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public ValueTask<bool> BreakAsync(TimeSpan length, CancellationToken cancellationToken = default) => ValueTask.FromResult(false);

		public ValueTask DisposeAsync()
		{
			_exit.TrySetCanceled();

			return ValueTask.CompletedTask;
		}
	}
}
