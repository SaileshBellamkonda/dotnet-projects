// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Agent;

/// <summary>
/// The forwarded agent of one session on a server: its endpoint and the agent channels of the programs that connect.
/// </summary>
/// <remarks>
/// <para>
/// The endpoint is removed, and its channels are closed, when the session channel or the connection closes.
/// </para>
/// <para>
/// Specification: RFC 9987 sections 7.3 and 10.
/// </para>
/// </remarks>
internal sealed class SshAgentServerSession
{
	// How long a program may stay silent once the agent's side of its channel has ended.
	private static readonly TimeSpan Linger = TimeSpan.FromSeconds(5);

	// The public members that ask for an agent and give its address are extensions of the channel, so what belongs to a
	// channel is found from the task of its end: a program of a recorded session has a channel that wraps the one asked,
	// with that task. The entry lives no longer than the channel.
	private static readonly ConditionalWeakTable<Task, SshAgentServerSession> Sessions = [];

	private readonly ISshChannel _channel;
	private string? _address;

	private SshAgentServerSession(ISshChannel channel) => _channel = channel;

	/// <summary>Takes the one place of a session, or returns <see langword="null"/> when it is taken.</summary>
	public static SshAgentServerSession? Reserve(ISshChannel channel)
	{
		SshAgentServerSession session = new(channel);

		return Sessions.TryAdd(channel.Closed, session) ? session : null;
	}

	public static void Release(ISshChannel channel) => Sessions.Remove(channel.Closed);

	public static bool IsReserved(ISshChannel channel) => Sessions.TryGetValue(channel.Closed, out _);

	public static string? AddressOf(ISshChannel channel) =>
		Sessions.TryGetValue(channel.Closed, out SshAgentServerSession? session) ? Volatile.Read(ref session._address) : null;

	/// <summary>Serves the endpoint until the session ends.</summary>
	public void Start(ISshForwardingListener listener, string channelType, int maximumChannels, TimeProvider time, ILogger logger)
	{
		Volatile.Write(ref _address, listener.Binding.Address);
		_ = RunAsync(listener, channelType, maximumChannels, time, logger);
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Nothing observes the task, so what fails is logged.")]
	private async Task RunAsync(ISshForwardingListener listener, string channelType, int maximumChannels, TimeProvider time, ILogger logger)
	{
		using CancellationTokenSource ended = new();
		ConcurrentDictionary<Task, byte> relays = new();

		try
		{
			Task accepting = AcceptAsync(listener, channelType, maximumChannels, relays, time, logger, ended.Token);
			Task first = await Task.WhenAny(_channel.Closed, _channel.Connection.Closed, accepting).ConfigureAwait(false);

			// An endpoint that accepts no more is removed like that of a session that ended.
			if (first == accepting && accepting.Exception?.InnerException is { } failure)
			{
				string errorType = failure.GetType().Name;
				SshAgentLog.EndpointFailed(logger, errorType);
			}

			Volatile.Write(ref _address, null);
			await ended.CancelAsync().ConfigureAwait(false);
			await listener.DisposeAsync().ConfigureAwait(false);
			await accepting.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
			await Task.WhenAll(relays.Keys).ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			string errorType = exception.GetType().Name;
			SshAgentLog.ChannelFailed(logger, errorType);
		}
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The relay disposes the connection it is given.")]
	private async Task AcceptAsync(
		ISshForwardingListener listener,
		string channelType,
		int maximumChannels,
		ConcurrentDictionary<Task, byte> relays,
		TimeProvider time,
		ILogger logger,
		CancellationToken cancellationToken)
	{
		while (true)
		{
			ISshForwardedConnection program = await listener.AcceptAsync(cancellationToken).ConfigureAwait(false);

			if (relays.Count >= maximumChannels)
			{
				await program.DisposeAsync().ConfigureAwait(false);

				continue;
			}

			Task relay = RelayAsync(program, channelType, time, logger, cancellationToken);
			_ = relays.TryAdd(relay, 0);
			_ = relay.ContinueWith(
				finished => relays.TryRemove(finished, out _),
				CancellationToken.None,
				TaskContinuationOptions.ExecuteSynchronously,
				TaskScheduler.Default);
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A channel that fails ends by itself.")]
	private async Task RelayAsync(
		ISshForwardedConnection program,
		string channelType,
		TimeProvider time,
		ILogger logger,
		CancellationToken cancellationToken)
	{
		try
		{
			await using (program.ConfigureAwait(false))
			{
				ISshChannel agent = await _channel.Connection
					.OpenChannelAsync(channelType, new SshChannelOptions { IsForwarding = true }, cancellationToken)
					.ConfigureAwait(false);

				await using (agent.ConfigureAwait(false))
				{
					await SshDuplexRelay.RelayAsync(program, agent, Linger, time, cancellationToken).ConfigureAwait(false);
				}
			}
		}
		catch (Exception exception)
		{
			string errorType = exception.GetType().Name;
			SshAgentLog.ChannelFailed(logger, errorType);
		}
	}
}
