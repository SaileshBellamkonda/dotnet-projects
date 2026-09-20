// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// Opens further channels (a command, a forwarded TCP connection) on the connection that a lease already holds, within the channel budget of the connection.
/// </summary>
/// <remarks>
/// <para>
/// The provider belongs to one connection and is handed out by the shell transport of that connection, so a channel shares the authentication, the host-key decision and the device
/// connection slot of the lease. It reports what the SSH library behind it can do: a command and a forwarded connection, but no raw subsystem channel (the library only offers a typed
/// NETCONF client, not a byte stream), so <see cref="OpenSubsystemAsync"/> throws a <see cref="DeviceUnsupportedException"/> without touching the network.
/// </para>
/// <para>
/// <b>Budget.</b> <see cref="SshChannelCapabilities.MaxConcurrentChannels"/> counts the interactive shell. The library blocks for ever on the channel after the last one the server allows, so
/// the provider reserves a slot before it calls the library and refuses a channel beyond the budget at once with a <see cref="DeviceBusyException"/>. A reserved slot is returned when the
/// channel is closed; a channel whose close had to be abandoned keeps its slot until the connection ends. A refusal by the server (its session limit is lower than the budget) is reported
/// the same way.
/// </para>
/// </remarks>
internal sealed class SshChannelProvider : ISshChannelProvider
{
	private readonly SshConnection _connection;

	/// <summary>Initializes a new instance of the <see cref="SshChannelProvider"/> class.</summary>
	/// <param name="connection">The connection the channels are opened on.</param>
	internal SshChannelProvider(SshConnection connection)
	{
		ArgumentNullException.ThrowIfNull(connection);

		_connection = connection;
		Capabilities = new SshChannelCapabilities
		{
			SupportsExec = true,
			SupportsSubsystem = false,
			SupportsDirectTcpIp = true,
			MaxConcurrentChannels = connection.ChannelBudget,
		};
	}

	/// <inheritdoc/>
	public SshChannelCapabilities Capabilities { get; }

	/// <inheritdoc/>
	/// <exception cref="ArgumentException"><paramref name="command"/> is empty or <paramref name="options"/> is invalid.</exception>
	/// <exception cref="DeviceBusyException">The connection already carries <see cref="SshChannelCapabilities.MaxConcurrentChannels"/> channels, or the device refused one more.</exception>
	/// <exception cref="DeviceConnectionException">The connection is closed or failed.</exception>
	/// <exception cref="DeviceConnectTimeoutException">The channel did not open within <see cref="SshChannelOptions.OpenTimeout"/>.</exception>
	public async ValueTask<ISshChannel> OpenExecAsync(string command, SshChannelOptions? options = null, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(command);
		SshChannelOptions effective = Validate(options);
		cancellationToken.ThrowIfCancellationRequested();

		Reserve("exec");
		return await SshExecChannel.OpenAsync(_connection, command, effective, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	/// <exception cref="DeviceUnsupportedException">Always: the SSH library behind this transport cannot open a raw subsystem channel.</exception>
	public ValueTask<ISshChannel> OpenSubsystemAsync(string subsystem, SshChannelOptions? options = null, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(subsystem);
		_ = Validate(options);
		cancellationToken.ThrowIfCancellationRequested();

		throw new DeviceUnsupportedException("This SSH transport cannot open a subsystem channel: the SSH library behind it offers no byte stream for a subsystem. Use a transport that does.");
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentException"><paramref name="host"/> is empty, <paramref name="port"/> is not from 1 to 65535 or <paramref name="options"/> is invalid.</exception>
	/// <exception cref="DeviceBusyException">The connection already carries <see cref="SshChannelCapabilities.MaxConcurrentChannels"/> channels, or the device refused one more.</exception>
	/// <exception cref="DeviceConnectionException">The connection is closed or failed.</exception>
	/// <exception cref="DeviceConnectTimeoutException">The channel did not open within <see cref="SshChannelOptions.OpenTimeout"/>.</exception>
	public async ValueTask<ISshChannel> OpenDirectTcpIpAsync(string host, int port, SshChannelOptions? options = null, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(host);
		ArgumentOutOfRangeException.ThrowIfLessThan(port, 1);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(port, ushort.MaxValue);
		SshChannelOptions effective = Validate(options);
		cancellationToken.ThrowIfCancellationRequested();

		Reserve("direct-tcpip");
		return await SshDirectTcpIpChannel.OpenAsync(_connection, host.Trim(), port, effective, cancellationToken).ConfigureAwait(false);
	}

	private static SshChannelOptions Validate(SshChannelOptions? options)
	{
		SshChannelOptions effective = options ?? new SshChannelOptions();
		IReadOnlyList<string> problems = effective.Validate();
		if (problems.Count > 0)
		{
			throw new ArgumentException(string.Join(' ', problems), nameof(options));
		}

		return effective;
	}

	private void Reserve(string kind)
	{
		if (_connection.TryReserveChannel())
		{
			return;
		}

		if (_connection.IsClosing)
		{
			throw new DeviceConnectionException("The device connection is closed.");
		}

		SshLog.ChannelRefused(_connection.Logger, kind, _connection.Host, _connection.Port, _connection.ChannelBudget);
		throw new DeviceBusyException($"All {_connection.ChannelBudget} channels of the connection are in use (the interactive shell counts as one). Close a channel first, or raise SshOptions.MaxConcurrentChannels.");
	}
}
