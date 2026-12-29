// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Threading.Channels;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.PublicKeys.Doubles;

/// <summary>What a test changes on the server.</summary>
internal sealed record PublicKeyHostSettings
{
	public Action<SshPublicKeySubsystemOptions>? Subsystem { get; init; }

	public Action<ISshServerBuilder, MemoryKeyStore>? Server { get; init; }

	/// <summary>A server side of the test's own, under the subsystem's name, instead of the package's.</summary>
	public ISshSubsystem? Raw { get; init; }
}

/// <summary>A server with the subsystem and a client of the libraries, on in-memory carriers.</summary>
internal sealed class PublicKeyHost : IAsyncDisposable
{
	public const string OWNER = "test";
	public const string PASSWORD = "correct horse";
	public const string ECHO = "echo@example.test";

	private readonly ServiceProvider _server;
	private readonly ServiceProvider _client;
	private readonly SshEcdsaPrivateKey _hostKey;
	private readonly AddressedConnector _connector = new();
	private readonly List<IAsyncDisposable> _opened = [];

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host key owns the key it is given.")]
	private PublicKeyHost(PublicKeyHostSettings settings)
	{
		_hostKey = new SshEcdsaPrivateKey(ECDsa.Create(ECCurve.NamedCurves.nistP256));

		ServiceCollection serverServices = new();
		ISshServerBuilder server = serverServices.AddSshServer();
		server.AddHostKey(OWNER, "test", _hostKey);
		server.UsePasswordVerifier(OWNER, new OnePassword());
		server.ConfigureAuthentication(authentication => authentication.UseAuthorizedKeyStore(OWNER, Keys));
		server.UseCommandHandler(OWNER, new Programs());
		server.UseShellHandler(OWNER, new Programs());
		server.AddAuthorizationPolicy(OWNER, "allow", new AllowAll());
		server.UseListener(OWNER, new CarrierListenerFactory(_connector));
		server.ConfigureForwarding(forwarding => forwarding.AddTcpForwarding(OWNER).AddForwardingPolicy(OWNER, "allow", new AllowForwarding()));
		server.ConfigureChannels(channels =>
		{
			channels.AddSubsystem(OWNER, new Echo());

			if (settings.Raw is { } raw)
			{
				channels.AddSubsystem(OWNER, raw);
			}
			else
			{
				channels.AddPublicKeySubsystem(OWNER, options =>
				{
					options.CertificateStore = Certificates;
					settings.Subsystem?.Invoke(options);
				});
			}
		});
		settings.Server?.Invoke(server, Keys);

		ServiceCollection clientServices = new();
		ISshClientBuilder client = clientServices.AddSshClient();
		client.ConfigureTransport(transport => transport.UseCarrierConnector(OWNER, _connector));

		_server = serverServices.BuildServiceProvider();
		_client = clientServices.BuildServiceProvider();
	}

	public MemoryKeyStore Keys { get; } = new();

	public MemoryCertificateStore Certificates { get; } = new();

	public static async Task<PublicKeyHost> StartAsync(CancellationToken cancellationToken, PublicKeyHostSettings? settings = null)
	{
		PublicKeyHost host = new(settings ?? new PublicKeyHostSettings());
		host._server.GetService<IStartupValidator>()?.Validate();

		foreach (IHostedService service in host._server.GetServices<IHostedService>())
		{
			await service.StartAsync(cancellationToken).ConfigureAwait(false);
		}

		return host;
	}

	/// <summary>Logs in with a password, or with the methods given, from an address.</summary>
	public async Task<ISshConnection> ConnectAsync(
		CancellationToken cancellationToken,
		string userName = "alice",
		ISshClientAuthenticationMethod? method = null,
		string address = "192.0.2.10")
	{
		_connector.Address = IPAddress.Parse(address);
		ISshConnection connection = await _client.GetRequiredService<ISshClient>().ConnectAsync(
			new SshConnectionIdentity
			{
				HostName = "server.example.test",
				UserName = userName,
				HostTrust = new SshHostTrust { Verifier = new TrustingVerifier() },
				Credentials = new SshCredentialSet { Methods = [method ?? Password()] },
			},
			cancellationToken).ConfigureAwait(false);
		_opened.Add(connection);

		return connection;
	}

	public static ISshClientAuthenticationMethod Password() => new SshPasswordAuthenticationMethod(new FixedPassword());

	/// <summary>Opens the subsystem with the library's client.</summary>
	public async Task<SshPublicKeyClient> OpenClientAsync(CancellationToken cancellationToken, int version = 2, ISshConnection? connection = null)
	{
		ISshConnection used = connection ?? await ConnectAsync(cancellationToken).ConfigureAwait(false);
		SshPublicKeyClient client = await SshPublicKeyClient.OpenAsync(used, new SshPublicKeyClientOptions { Version = version }, cancellationToken)
			.ConfigureAwait(false);
		_opened.Add(client);

		return client;
	}

	/// <summary>Opens the subsystem by hand, before any version is sent.</summary>
	public async Task<SubsystemWire> OpenWireAsync(
		ISshConnection connection,
		CancellationToken cancellationToken,
		string subsystem = SshPublicKeySubsystemNames.PUBLICKEY)
	{
		ISshChannel channel = await connection.OpenChannelAsync(SshChannelTypes.SESSION, cancellationToken: cancellationToken).ConfigureAwait(false);
		_opened.Add(channel);
		Assert.True(await channel.SendRequestAsync(SshSessionRequests.Subsystem(subsystem), cancellationToken).ConfigureAwait(false));

		return new SubsystemWire(channel.Stream);
	}

	public async ValueTask DisposeAsync()
	{
		for (int index = _opened.Count - 1; index >= 0; index--)
		{
			await _opened[index].DisposeAsync().ConfigureAwait(false);
		}

		foreach (IHostedService service in _server.GetServices<IHostedService>())
		{
			await service.StopAsync(new CancellationToken(canceled: true)).ConfigureAwait(false);
		}

		await _client.DisposeAsync().ConfigureAwait(false);
		await _server.DisposeAsync().ConfigureAwait(false);
		_hostKey.Dispose();
	}

	private sealed class Echo : ISshSubsystem
	{
		public string Name => ECHO;

		public async ValueTask RunAsync(ISshSubsystemRequest request, CancellationToken cancellationToken = default)
		{
			await using ISshChannel channel = await request.AcceptAsync(cancellationToken).ConfigureAwait(false);
			await channel.Stream.CopyToAsync(channel.Stream, cancellationToken).ConfigureAwait(false);
		}
	}

	private sealed class Programs : ISshCommandHandler, ISshShellHandler
	{
		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server disposes the program it is given.")]
		public ValueTask<ISshSessionProgram> StartAsync(ISshServerSession session, string command, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<ISshSessionProgram>(new Waiting());

		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server disposes the program it is given.")]
		public ValueTask<ISshSessionProgram> StartAsync(ISshServerSession session, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<ISshSessionProgram>(new Waiting());
	}

	private sealed class Waiting : ISshSessionProgram
	{
		private readonly TaskCompletionSource<SshSessionExit> _ended = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public Task<SshSessionExit> Completion => _ended.Task;

		public ValueTask ResizeAsync(SshTerminalSize size, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public ValueTask SignalAsync(string signalName, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public ValueTask<bool> BreakAsync(TimeSpan length, CancellationToken cancellationToken = default) => ValueTask.FromResult(false);

		public ValueTask DisposeAsync()
		{
			_ended.TrySetCanceled();

			return ValueTask.CompletedTask;
		}
	}

	private sealed class AllowAll : ISshAuthorizationPolicy
	{
		public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(SshAuthorizationDecision.Allow);
	}

	private sealed class AllowForwarding : ISshForwardingPolicy
	{
		public ValueTask<SshForwardingDecision> AuthorizeAsync(SshForwardingContext context, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(SshForwardingDecision.Allow);
	}

	private sealed class OnePassword : ISshPasswordVerifier
	{
		public ValueTask<SshPasswordVerification> VerifyAsync(SshPasswordAttempt attempt, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPasswordVerification
			{
				Status = attempt.Password.Span.SequenceEqual(PASSWORD) ? SshPasswordStatus.Accepted : SshPasswordStatus.Rejected,
			});

		public ValueTask<SshPasswordVerification> ChangeAsync(SshPasswordAttempt attempt, ReadOnlyMemory<char> newPassword, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPasswordVerification { Status = SshPasswordStatus.Rejected });
	}

	private sealed class FixedPassword : ISshPasswordProvider
	{
		public ValueTask<char[]?> GetPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<char[]?>(PASSWORD.ToCharArray());

		public ValueTask<char[]?> GetNewPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<char[]?>(null);
	}

	private sealed class TrustingVerifier : ISshHostKeyVerifier
	{
		public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshHostKeyVerification { Decision = SshHostKeyDecision.Trusted });
	}

	/// <summary>Carriers in memory whose server end knows where the client is.</summary>
	private sealed class AddressedConnector : ISshCarrierConnector
	{
		private readonly Channel<InMemoryCarrier> _accepted = Channel.CreateUnbounded<InMemoryCarrier>();

		public IPAddress Address { get; set; } = IPAddress.Loopback;

		public ValueTask<ISshCarrier> ConnectAsync(EndPoint target, CancellationToken cancellationToken = default)
		{
			(InMemoryCarrier client, InMemoryCarrier server) = InMemoryCarrier.CreatePair(clientEndPoint: new IPEndPoint(Address, 50000), serverEndPoint: target);
			Assert.True(_accepted.Writer.TryWrite(server));

			return ValueTask.FromResult<ISshCarrier>(client);
		}

		public ValueTask<InMemoryCarrier> AcceptAsync(CancellationToken cancellationToken) => _accepted.Reader.ReadAsync(cancellationToken);
	}

	private sealed class CarrierListenerFactory(AddressedConnector connector) : ISshServerListenerFactory
	{
		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns the listener.")]
		public ValueTask<ISshServerListener> ListenAsync(CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<ISshServerListener>(new CarrierListener(connector));
	}

	private sealed class CarrierListener(AddressedConnector connector) : ISshServerListener
	{
		private readonly CancellationTokenSource _disposed = new();

		public EndPoint? LocalEndPoint => null;

		public async ValueTask<ISshCarrier> AcceptAsync(CancellationToken cancellationToken = default)
		{
			ObjectDisposedException.ThrowIf(_disposed.IsCancellationRequested, this);
			using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(_disposed.Token, cancellationToken);

			try
			{
				return await connector.AcceptAsync(either.Token).ConfigureAwait(false);
			}
			catch (OperationCanceledException) when (_disposed.IsCancellationRequested)
			{
				throw new ObjectDisposedException(nameof(CarrierListener));
			}
		}

		public async ValueTask DisposeAsync()
		{
			await _disposed.CancelAsync().ConfigureAwait(false);
			_disposed.Dispose();
		}
	}
}
