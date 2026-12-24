// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Security.Cryptography;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Agent.Doubles;

/// <summary>
/// The server library on in-memory carriers. A command runs until the test ends it, so that the test can use what the
/// session has.
/// </summary>
internal sealed class AgentServerHost : IAsyncDisposable
{
	private readonly ServiceProvider _provider;
	private readonly SshEcdsaPrivateKey _hostKey;
	private readonly ConcurrentQueue<InMemoryCarrier> _carriers = new();

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host key owns the key it is given.")]
	private AgentServerHost(bool forwarding, bool permitted, bool recorded, Action<IServiceCollection>? before, Action<IServiceCollection>? after)
	{
		Connector = new InMemoryCarrierConnector { Configure = (client, _) => _carriers.Enqueue(client) };
		ServiceCollection services = new();
		before?.Invoke(services);
		ISshServerBuilder builder = services.AddSshServer();
		_hostKey = new SshEcdsaPrivateKey(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		builder.AddHostKey(AgentHarness.OWNER, "test", _hostKey);
		builder.UsePasswordVerifier(AgentHarness.OWNER, new AnyPassword());
		builder.AddAuthorizationPolicy(AgentHarness.OWNER, "test", new AllowSessions());
		builder.UseListener(AgentHarness.OWNER, new CarrierListenerFactory(Connector));
		builder.UseCommandHandler(AgentHarness.OWNER, Commands);

		if (recorded)
		{
			builder.ConfigureObservability(static observability => observability.UseSessionRecorder(AgentHarness.OWNER, new UnkeptRecorder()));
		}

		if (forwarding)
		{
			builder.ConfigureForwarding(scope =>
			{
				scope.AddAgentForwarding(AgentHarness.OWNER);

				if (permitted)
				{
					scope.AddForwardingPolicy(AgentHarness.OWNER, "test", new AllowForwarding());
				}
				else
				{
					scope.RemoveForwardingListenerFactory(AgentHarness.OWNER, SshAgentListenerFactory.PROTOCOL_NAME);
					scope.AddForwardingListenerFactory(AgentHarness.OWNER, Unused);
				}
			});
		}

		after?.Invoke(services);
		_provider = services.BuildServiceProvider();
	}

	public InMemoryCarrierConnector Connector { get; }

	public CommandDouble Commands { get; } = new();

	/// <summary>Gets what stands in for the listener factory of a server that allows no forwarding.</summary>
	public ListenerFactoryDouble Unused { get; } = new();

	/// <summary>Makes a started server.</summary>
	/// <param name="cancellationToken">Observed while the server starts.</param>
	/// <param name="forwarding">Whether agent forwarding is added.</param>
	/// <param name="permitted">Whether a policy allows it.</param>
	/// <param name="recorded">Whether the sessions are recorded.</param>
	/// <param name="before">Registers what else the container holds, ahead of the server.</param>
	/// <param name="after">The same, after the server.</param>
	public static async Task<AgentServerHost> StartAsync(
		CancellationToken cancellationToken,
		bool forwarding = true,
		bool permitted = true,
		bool recorded = false,
		Action<IServiceCollection>? before = null,
		Action<IServiceCollection>? after = null)
	{
		AgentServerHost host = new(forwarding, permitted, recorded, before, after);
		host._provider.GetService<IStartupValidator>()?.Validate();

		foreach (IHostedService service in host._provider.GetServices<IHostedService>())
		{
			await service.StartAsync(cancellationToken);
		}

		return host;
	}

	/// <summary>Breaks every carrier, as a lost network does.</summary>
	public void Drop()
	{
		foreach (InMemoryCarrier carrier in _carriers)
		{
			carrier.Abort();
		}
	}

	public async ValueTask DisposeAsync()
	{
		foreach (IHostedService service in _provider.GetServices<IHostedService>())
		{
			await service.StopAsync(new CancellationToken(canceled: true));
		}

		await _provider.DisposeAsync();
		_hostKey.Dispose();
	}

	/// <summary>A program that records its session and runs until the test ends it.</summary>
	internal sealed class CommandDouble : ISshCommandHandler
	{
		public ConcurrentQueue<RunningProgram> Started { get; } = new();

		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server disposes the program it is given.")]
		public ValueTask<ISshSessionProgram> StartAsync(ISshServerSession session, string command, CancellationToken cancellationToken = default)
		{
			RunningProgram program = new(session);
			Started.Enqueue(program);

			return ValueTask.FromResult<ISshSessionProgram>(program);
		}
	}

	internal sealed class RunningProgram(ISshServerSession session) : ISshSessionProgram
	{
		private readonly TaskCompletionSource<SshSessionExit> _ended = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public ISshServerSession Session => session;

		public Task<SshSessionExit> Completion => _ended.Task;

		public void End() => _ended.TrySetResult(new SshSessionExit { ExitStatus = 0 });

		public ValueTask ResizeAsync(SshTerminalSize size, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public ValueTask SignalAsync(string signalName, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public ValueTask<bool> BreakAsync(TimeSpan length, CancellationToken cancellationToken = default) => ValueTask.FromResult(false);

		public ValueTask DisposeAsync()
		{
			_ended.TrySetCanceled();

			return ValueTask.CompletedTask;
		}
	}

	internal sealed class ListenerFactoryDouble : ISshForwardingListenerFactory
	{
		public int Calls { get; private set; }

		public string ProtocolName => SshAgentListenerFactory.PROTOCOL_NAME;

		public ValueTask<ISshForwardingListener> ListenAsync(SshForwardingEndpoint binding, CancellationToken cancellationToken = default)
		{
			Calls++;

			throw new IOException("No endpoint can be made.");
		}
	}

	// Records every session and keeps nothing of it.
	private sealed class UnkeptRecorder : ISshSessionRecorder, ISshSessionRecording
	{
		public bool RecordsInput => false;

		public bool RecordsUnechoedInput => false;

		public ValueTask<ISshSessionRecording?> StartAsync(SshRecordingContext context, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<ISshSessionRecording?>(this);

		public ValueTask WriteOutputAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public ValueTask WriteInputAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public ValueTask WriteResizeAsync(uint columns, uint rows, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public ValueTask WriteExitStatusAsync(uint exitStatus, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public ValueTask WriteExitSignalAsync(string signalName, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}

	private sealed class AnyPassword : ISshPasswordVerifier
	{
		public ValueTask<SshPasswordVerification> VerifyAsync(SshPasswordAttempt attempt, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPasswordVerification { Status = SshPasswordStatus.Accepted });

		public ValueTask<SshPasswordVerification> ChangeAsync(SshPasswordAttempt attempt, ReadOnlyMemory<char> newPassword, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPasswordVerification { Status = SshPasswordStatus.Rejected });
	}

	private sealed class AllowSessions : ISshAuthorizationPolicy
	{
		public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(SshAuthorizationDecision.Allow);
	}

	private sealed class AllowForwarding : ISshForwardingPolicy
	{
		public ValueTask<SshForwardingDecision> AuthorizeAsync(SshForwardingContext context, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(SshForwardingDecision.Allow);
	}

	private sealed class CarrierListenerFactory(InMemoryCarrierConnector connector) : ISshServerListenerFactory
	{
		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns the listener.")]
		public ValueTask<ISshServerListener> ListenAsync(CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<ISshServerListener>(new CarrierListener(connector));
	}

	private sealed class CarrierListener(InMemoryCarrierConnector connector) : ISshServerListener
	{
		private readonly CancellationTokenSource _disposed = new();

		public EndPoint? LocalEndPoint => null;

		public async ValueTask<ISshCarrier> AcceptAsync(CancellationToken cancellationToken = default)
		{
			ObjectDisposedException.ThrowIf(_disposed.IsCancellationRequested, this);
			using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(_disposed.Token, cancellationToken);

			try
			{
				return await connector.AcceptAsync(either.Token);
			}
			catch (OperationCanceledException) when (_disposed.IsCancellationRequested)
			{
				throw new ObjectDisposedException(nameof(CarrierListener));
			}
		}

		public async ValueTask DisposeAsync()
		{
			await _disposed.CancelAsync();
			_disposed.Dispose();
		}
	}
}
