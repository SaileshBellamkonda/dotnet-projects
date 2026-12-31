// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using System.Collections.Concurrent;
using System.Security.Cryptography;

using GoldBull.Ssh.Broker.Doubles;
using GoldBull.Ssh.Client.Authentication;
using GoldBull.Ssh.Client.Connections;
using GoldBull.Ssh.Client.Features;
using GoldBull.Ssh.Client.Middleware;
using GoldBull.Ssh.Middleware;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Broker.Middleware;

/// <summary>The client middleware of a broker, which judges what the broker does for its local peers.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class BrokerMiddlewareTests : IAsyncLifetime
{
	private const string OWNER = "Contoso.Ssh.Tests";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly DirectoryInfo _folder = OwnFolder();
	private readonly List<IAsyncDisposable> _owned = [];
	private readonly Probe<SshConnectMiddlewareContext> _connects = new();
	private readonly Probe<SshOperationMiddlewareContext> _operations = new();
	private readonly Events _events = new();
	private readonly string _endpoint;

	public BrokerMiddlewareTests()
	{
		_timeout.CancelAfter(TimeSpan.FromSeconds(30));
		_endpoint = OperatingSystem.IsWindows() ? "ssh-broker-" + Guid.NewGuid().ToString("N") : Path.Combine(_folder.FullName, "run", "broker.sock");
	}

	private CancellationToken Token => _timeout.Token;

	// A test run can itself be elevated, as on a hosted Windows runner.
	private SshBrokerOptions Sharing => new() { Enabled = true, Endpoint = _endpoint, AllowElevated = Environment.IsPrivilegedProcess };

	public ValueTask InitializeAsync() => ValueTask.CompletedTask;

	public async ValueTask DisposeAsync()
	{
		for (int index = _owned.Count - 1; index >= 0; index--)
		{
			await _owned[index].DisposeAsync();
		}

		_timeout.Dispose();
		_folder.Delete(recursive: true);
	}

	[Fact]
	[Trait("Case", "TC-MWCLI-025")]
	public async Task BrokeredConnection_IsJudgedByTheMiddlewareOfTheBroker()
	{
		(BrokerServer server, ISshConnection connection) = await ConnectThroughBrokerAsync(Token);
		await using ISshChannel session = await connection.OpenChannelAsync(SshChannelTypes.SESSION, cancellationToken: Token);

		Assert.True(await session.SendRequestAsync(SshSessionRequests.Command("echo one"), Token));

		Assert.Equal(1, server.Authentications);
		Assert.Single(_connects.Calls);
		Assert.Equal(
			[SshClientOperationKind.ChannelOpen, SshClientOperationKind.Command],
			_operations.Calls.Select(static context => context.Kind));
	}

	[Fact]
	[Trait("Case", "TC-MWCLI-026")]
	public async Task RefusedConnect_IsARefusalToThePeerAndAudited()
	{
		_connects.Refuses = static _ => true;

		SshBrokerException refused = await Assert.ThrowsAsync<SshBrokerException>(() => ConnectThroughBrokerAsync(Token));

		Assert.Equal("The broker refused the target.", refused.Message);
		SshAuditEvent denied = Assert.Single(
			_events.All, static item => item.Action == "broker-connect" && item.Type == SshAuditEventTypes.CONNECTION);
		Assert.Equal(SshAuditOutcome.Denied, denied.Outcome);
	}

	[Fact]
	[Trait("Case", "TC-MWCLI-026")]
	public async Task RefusedCommand_IsARefusalToThePeerAndAudited()
	{
		_operations.Refuses = static context => context.Kind == SshClientOperationKind.Command;
		(BrokerServer server, ISshConnection connection) = await ConnectThroughBrokerAsync(Token);
		await using ISshChannel session = await connection.OpenChannelAsync(SshChannelTypes.SESSION, cancellationToken: Token);

		Assert.False(await session.SendRequestAsync(SshSessionRequests.Command("echo one"), Token));

		Assert.Empty(server.Programs);
		Assert.Contains(
			_events.All,
			static item => item.Type == SshAuditEventTypes.COMMAND && item.Outcome == SshAuditOutcome.Denied && item.Properties.ContainsKey("processId"));
	}

	[Fact]
	[Trait("Case", "TC-MWCLI-026")]
	public async Task RefusedChannel_IsARefusalToThePeerAndAudited()
	{
		_operations.Refuses = static context => context.Kind == SshClientOperationKind.ChannelOpen;
		(_, ISshConnection connection) = await ConnectThroughBrokerAsync(Token);

		SshChannelOpenException refused = await Assert.ThrowsAsync<SshChannelOpenException>(
			async () => await connection.OpenChannelAsync(SshChannelTypes.SESSION, cancellationToken: Token));

		Assert.Equal(SshChannelOpenFailureReason.AdministrativelyProhibited, refused.FailureReason);
		Assert.Contains(
			_events.All,
			static item => item.Type == SshAuditEventTypes.CHANNEL && item.Outcome == SshAuditOutcome.Denied && item.Properties.ContainsKey("processId"));
	}

	[Theory]
	[Trait("Case", "TC-MWCLI-027")]
	[InlineData(true, null)]
	[InlineData(false, null)]
	[InlineData(true, "files")]
	public async Task MiddlewareOnTheBrokeredName_StopsTheStartAndNamesTheClient(bool connect, string? name)
	{
		ServiceCollection services = new();
		ISshClientBuilder client = services.AddSshClient(name);

		if (connect)
		{
			client.AddMiddleware(OWNER, "gate", new Probe<SshConnectMiddlewareContext>());
		}
		else
		{
			client.AddMiddleware(OWNER, "gate", new Probe<SshOperationMiddlewareContext>());
		}

		services.AddSshBroker(name: name);
		await using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(
			() => provider.GetRequiredService<IStartupValidator>().Validate());

		Assert.Contains(name is null ? "unnamed client" : "'files'", failure.Message, StringComparison.Ordinal);
	}

	// A context of another library, which the broker cannot name, is skipped by brokering too.
	[Fact]
	[Trait("Case", "TC-MWCLI-027")]
	public async Task MiddlewareOfAnotherContextOnTheBrokeredName_StopsTheStart()
	{
		ServiceCollection services = new();
		ISshClientBuilder client = services.AddSshClient();
		client.AddMiddlewareContext<OtherContext>();
		client.AddMiddleware(OWNER, "gate", new Probe<OtherContext>());
		services.AddSshBroker();
		await using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(
			() => provider.GetRequiredService<IStartupValidator>().Validate());

		Assert.Contains("unnamed client", failure.Message, StringComparison.Ordinal);
	}

	private abstract class OtherContext : SshClientContext;

	// Not under the temporary directory: the broker refuses a socket below a directory that others can write to.
	private static DirectoryInfo OwnFolder()
	{
		string parent = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") is { Length: > 0 } runtime
			? runtime
			: Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
		string folder = Path.Combine(parent, ".goldbull-broker-test-" + RandomNumberGenerator.GetHexString(8, lowercase: true));

		return OperatingSystem.IsWindows()
			? Directory.CreateDirectory(folder)
			: Directory.CreateDirectory(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
	}

	private async Task<(BrokerServer Server, ISshConnection Connection)> ConnectThroughBrokerAsync(CancellationToken cancellationToken = default)
	{
		BrokerServer server = await BrokerServer.StartAsync(cancellationToken);
		_owned.Add(server);
		Resolver resolver = new(server);
		ServiceCollection services = new();
		services.AddSingleton<ISshBrokerTargetResolver>(resolver);
		ISshClientBuilder broker = services.AddSshBroker(options =>
		{
			options.Enabled = true;
			options.Endpoint = _endpoint;
			options.AllowElevated = Environment.IsPrivilegedProcess;
		});
		broker.ConfigureTransport(transport => transport.UseCarrierConnector(OWNER, server));
		broker.ConfigureGovernance(governance => governance.AddAuditSink(OWNER, "test", _events));
		broker.AddMiddleware(OWNER, "connects", _connects);
		broker.AddMiddleware(OWNER, "operations", _operations);
		ServiceProvider provider = services.BuildServiceProvider();
		_owned.Add(provider);
		await provider.GetRequiredService<SshBroker>().StartAsync(cancellationToken);
		SshBrokerClient peer = new(Sharing, server.Client, resolver);
		ISshConnection connection = await peer.ConnectAsync(new SshBrokerTarget { HostName = "server.example", UserName = "alice" }, cancellationToken);
		_owned.Add(connection);

		return (server, connection);
	}

	private sealed class Probe<TContext> : ISshClientMiddleware<TContext>
		where TContext : SshClientContext
	{
		private readonly ConcurrentQueue<TContext> _calls = new();

		public IReadOnlyList<TContext> Calls => [.. _calls];

		public Func<TContext, bool> Refuses { get; set; } = static _ => false;

		public ValueTask InvokeAsync(TContext context, SshMiddlewareNext<TContext> next, CancellationToken cancellationToken = default)
		{
			_calls.Enqueue(context);

			return Refuses(context) ? ValueTask.CompletedTask : next(context, cancellationToken);
		}
	}

	private sealed class Events : ISshAuditSink
	{
		private readonly ConcurrentQueue<SshAuditEvent> _events = new();

		public IReadOnlyList<SshAuditEvent> All => [.. _events];

		public ValueTask WriteAsync(SshAuditEvent auditEvent, SshAuditChainLink? chain = null, CancellationToken cancellationToken = default)
		{
			_events.Enqueue(auditEvent);

			return ValueTask.CompletedTask;
		}
	}

	private sealed class Resolver(BrokerServer server) : ISshBrokerTargetResolver, ISshPasswordProvider
	{
		public ValueTask<SshConnectionIdentity?> ResolveAsync(SshBrokerTarget target, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<SshConnectionIdentity?>(new SshConnectionIdentity
			{
				HostName = target.HostName,
				Port = target.Port,
				UserName = target.UserName,
				Credentials = new SshCredentialSet { Methods = [new SshPasswordAuthenticationMethod(this)] },
				HostTrust = server.HostTrust,
			});

		public ValueTask<char[]?> GetPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<char[]?>(BrokerServer.PASSWORD.ToCharArray());

		public ValueTask<char[]?> GetNewPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<char[]?>(null);
	}
}
