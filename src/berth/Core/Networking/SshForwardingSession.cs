using GoldBull.Ssh.Channels;
using GoldBull.Ssh.Client.Authentication;
using GoldBull.Ssh.Client.Connections;
using GoldBull.Ssh.Client.Features;
using GoldBull.Ssh.Client.Pooling;
using GoldBull.Ssh.Forwarding;
using GoldBull.Ssh.Keys;
using GoldBull.Ssh.Models;
using GoldBull.Ssh.Protocol.Features;
using GoldBull.Ssh.Tunnels.Tcp;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Berth.Networking;

/// <summary>
/// An SSH connection with a password to a container that Berth started, which forwards ports of the container back to
/// this machine.
/// </summary>
/// <remarks>
/// Every host key is accepted: the server is a throwaway container whose key is made when it starts.
/// </remarks>
internal sealed class SshForwardingSession : IAsyncDisposable
{
	private const string OWNER = "GoldBull.Berth";

	private static readonly TimeSpan _keepAlive = TimeSpan.FromSeconds(30);

	private readonly ServiceProvider _services;

	private readonly ISshConnection _connection;

	private readonly List<SshTcpForwarding> _forwards = [];

	private SshForwardingSession(ServiceProvider services, ISshConnection connection)
	{
		_services = services;
		_connection = connection;
	}

	/// <summary>Gets a value indicating whether the connection is still open.</summary>
	/// <value><see langword="true" /> until the connection ends.</value>
	public bool IsConnected => !_connection.Closed.IsCompleted;

	/// <summary>Gets the ports the server listens on for this session, those of forwardings that ended left out.</summary>
	/// <value>The port numbers.</value>
	public IEnumerable<ushort> ForwardedPorts => _forwards.Where(static forward => !forward.Closed.IsCompleted).Select(static forward => (ushort)forward.Binding.Port);

	/// <summary>
	/// Connects and authenticates.
	/// </summary>
	/// <param name="host">The name or address of the server.</param>
	/// <param name="port">The port of the server.</param>
	/// <param name="user">The user.</param>
	/// <param name="password">The password of the user.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}" /> that returns the open session.</returns>
	/// <exception cref="SshException">Thrown when the server does not answer or refuses the user.</exception>
	public static async Task<SshForwardingSession> ConnectAsync(string host, int port, string user, string password, CancellationToken cancellationToken = default)
	{
		ServiceCollection services = new();
		services.AddSshClient()
			.UseUnknownHostKeyPolicy(OWNER, new AcceptEveryHostKey())
			.ConfigureForwarding(static forwarding => forwarding.AddTcpForwarding(OWNER));
		services.Configure<SshKeepaliveOptions>(static options => options.Interval = _keepAlive);

		ServiceProvider provider = services.BuildServiceProvider();
		bool connected = false;

		try
		{
			SshConnectionIdentity identity = new()
			{
				HostName = host,
				Port = port,
				UserName = user,
				Credentials = new SshCredentialSet { Methods = [new SshPasswordAuthenticationMethod(new FixedPassword(password))] },
			};

			ISshConnection connection = await provider.GetRequiredService<ISshClient>()
				.ConnectAsync(identity, cancellationToken)
				.ConfigureAwait(false);

			connected = true;
			return new SshForwardingSession(provider, connection);
		}
		finally
		{
			if (!connected)
			{
				await provider.DisposeAsync()
					.ConfigureAwait(false);
			}
		}
	}

	/// <summary>
	/// Has the server listen on a port and connects each connection made there to a port of this machine.
	/// </summary>
	/// <param name="binding">The address the server is asked to listen on.</param>
	/// <param name="listen">The port the server listens on.</param>
	/// <param name="target">The port of this machine, on the loopback address.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task" /> that completes when the server listens.</returns>
	public async Task ForwardAsync(IPAddress binding, ushort listen, ushort target, CancellationToken cancellationToken = default)
	{
		SshTcpForwarding forwarding = await _connection
			.ForwardRemoteTcpAsync(new SshForwardingEndpoint(binding.ToString(), listen), new SshForwardingEndpoint(IPAddress.Loopback.ToString(), target), cancellationToken)
			.ConfigureAwait(false);

		_forwards.Add(forwarding);
	}

	/// <inheritdoc />
	public async ValueTask DisposeAsync()
	{
		// Stopping a forwarding tells the server, which fails when the server is gone.
		foreach (SshTcpForwarding forward in _forwards)
		{
			await IgnoreLostConnectionAsync(forward.DisposeAsync())
				.ConfigureAwait(false);
		}

		_forwards.Clear();

		await IgnoreLostConnectionAsync(_connection.DisposeAsync())
			.ConfigureAwait(false);

		await _services.DisposeAsync()
			.ConfigureAwait(false);
	}

	private static async ValueTask IgnoreLostConnectionAsync(ValueTask disposal)
	{
		try
		{
			await disposal.ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is SshException or SocketException or IOException)
		{
			// The server is gone, and with it everything it was to be told about.
		}
	}

	private sealed class AcceptEveryHostKey : ISshUnknownHostKeyPolicy
	{
		public ValueTask<bool> AcceptAsync(SshHostKeyContext context, CancellationToken cancellationToken = default) => ValueTask.FromResult(true);
	}

	private sealed class FixedPassword(string password) : ISshPasswordProvider
	{
		public ValueTask<char[]?> GetPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default) => ValueTask.FromResult<char[]?>(password.ToCharArray());

		// The server is made for one run, so it asks for no new password.
		public ValueTask<char[]?> GetNewPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default) => ValueTask.FromResult<char[]?>(null);
	}
}
