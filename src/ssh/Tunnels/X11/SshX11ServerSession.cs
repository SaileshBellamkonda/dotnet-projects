// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.CompilerServices;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Tunnels.X11;

/// <summary>The forwarded display of one session on a server: its listener and the channels of its programs.</summary>
/// <remarks>
/// <para>
/// The listener closes when the session channel or the connection closes. The channels of programs that are connected by
/// then stay until the program or the connection ends.
/// </para>
/// <para>
/// Specification: RFC 4254 section 6.3.
/// </para>
/// </remarks>
internal sealed class SshX11ServerSession
{
	// How long a program may stay silent once the client's side of its channel has ended.
	private static readonly TimeSpan Linger = TimeSpan.FromSeconds(5);

	// What belongs to a channel is found from the task of its end: a program of a recorded session has a channel that
	// wraps the one asked, with that task. The entry lives no longer than the channel.
	private static readonly ConditionalWeakTable<Task, SshX11ServerSession> Sessions = [];

	private readonly ISshChannel _channel;
	private SshX11ForwardedDisplay? _display;

	private SshX11ServerSession(ISshChannel channel) => _channel = channel;

	/// <summary>Takes the one place of a session, or returns <see langword="null"/> when it is taken.</summary>
	public static SshX11ServerSession? Reserve(ISshChannel channel)
	{
		SshX11ServerSession session = new(channel);

		return Sessions.TryAdd(channel.Closed, session) ? session : null;
	}

	public static void Release(ISshChannel channel) => Sessions.Remove(channel.Closed);

	public static bool IsReserved(ISshChannel channel) => Sessions.TryGetValue(channel.Closed, out _);

	public static SshX11ForwardedDisplay? DisplayOf(ISshChannel channel) =>
		Sessions.TryGetValue(channel.Closed, out SshX11ServerSession? session) ? Volatile.Read(ref session._display) : null;

	// A listener on a TCP port is named by its display number; one without a port gives the name as its address.
	public static string DisplayName(SshForwardingEndpoint binding, uint screen) => binding.Port >= SshX11Names.FIRST_PORT
		? $"{binding.Address}:{(binding.Port - SshX11Names.FIRST_PORT).ToString(CultureInfo.InvariantCulture)}.{screen.ToString(CultureInfo.InvariantCulture)}"
		: binding.Address;

	public void Start(ISshForwardingListener listener, SshX11RequestHandler.Asked asked, TimeProvider time, ILogger? logger)
	{
		SshForwardingEndpoint binding = listener.Binding;
		string name = DisplayName(binding, asked.Screen);
		Volatile.Write(ref _display, new SshX11ForwardedDisplay
		{
			Name = name,
			AuthenticationProtocol = asked.Protocol,
			Cookie = asked.Cookie,
			Screen = asked.Screen,
		});
		SshX11Log.Listening(logger);
		_ = RunAsync(listener, asked.SingleConnection, time, logger);
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Nothing observes the task, so what fails is logged.")]
	private async Task RunAsync(ISshForwardingListener listener, bool single, TimeProvider time, ILogger? logger)
	{
		using CancellationTokenSource stopped = new();
		using CancellationTokenSource lost = new();
		ConcurrentDictionary<Task, byte> relays = new();

		try
		{
			Task accepting = AcceptAsync(listener, single, relays, time, logger, stopped.Token, lost.Token);
			Task first = await Task.WhenAny(_channel.Closed, _channel.Connection.Closed, accepting).ConfigureAwait(false);

			// A listener that accepts no more, as after a single connection, is closed; the display keeps its name.
			if (first == accepting && accepting.Exception?.InnerException is { } failure)
			{
				SshX11Log.ListeningFailed(logger, SshX11Telemetry.ErrorType(failure));
			}

			await stopped.CancelAsync().ConfigureAwait(false);
			await listener.DisposeAsync().ConfigureAwait(false);
			await accepting.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
			Task carried = Task.WhenAll(relays.Keys);

			if (await Task.WhenAny(carried, _channel.Connection.Closed).ConfigureAwait(false) != carried)
			{
				await lost.CancelAsync().ConfigureAwait(false);
			}

			await carried.ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			SshX11Log.ChannelEnded(logger, SshX11Telemetry.ErrorType(exception));
		}
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The relay disposes the connection it is given.")]
	private async Task AcceptAsync(
		ISshForwardingListener listener,
		bool single,
		ConcurrentDictionary<Task, byte> relays,
		TimeProvider time,
		ILogger? logger,
		CancellationToken stopped,
		CancellationToken lost)
	{
		do
		{
			ISshForwardedConnection program = await listener.AcceptAsync(stopped).ConfigureAwait(false);
			Task relay = CarryAsync(program, time, logger, lost);
			_ = relays.TryAdd(relay, 0);
			_ = relay.ContinueWith(
				finished => relays.TryRemove(finished, out _),
				CancellationToken.None,
				TaskContinuationOptions.ExecuteSynchronously,
				TaskScheduler.Default);
		}
		while (!single);
	}

	// A program the client does not take, or that no channel is free for, is closed.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "One program that fails leaves the forwarding in place.")]
	private async Task CarryAsync(ISshForwardedConnection program, TimeProvider time, ILogger? logger, CancellationToken lost)
	{
		using Activity? span = SshX11Telemetry.StartForward();

		try
		{
			await using (program.ConfigureAwait(false))
			{
				ArrayBufferWriter<byte> data = new();
				WriteOriginator(data, program.Originator);
				ISshChannel channel;

				try
				{
					channel = await _channel.Connection
						.OpenChannelAsync(SshX11Names.CHANNEL, new SshChannelOptions { Data = data.WrittenSpan.ToArray(), IsForwarding = true }, lost)
						.ConfigureAwait(false);
				}
				catch (Exception exception)
				{
					SshX11Telemetry.CountAttempt(SshX11Telemetry.LISTENER, span, exception);

					throw;
				}

				SshX11Telemetry.CountAttempt(SshX11Telemetry.LISTENER, span, failure: null);
				SshX11Telemetry.CountOpen(SshX11Telemetry.LISTENER, 1);

				try
				{
					await using (channel.ConfigureAwait(false))
					{
						await SshDuplexRelay.RelayAsync(program, channel, Linger, time, lost).ConfigureAwait(false);
					}
				}
				finally
				{
					SshX11Telemetry.CountOpen(SshX11Telemetry.LISTENER, -1);
				}
			}
		}
		catch (Exception exception)
		{
			SshX11Log.ChannelEnded(logger, SshX11Telemetry.ErrorType(exception));
		}
	}

	// RFC 4254 section 6.3.2: the address and the port of who connected.
	public static void WriteOriginator(IBufferWriter<byte> data, SshForwardingEndpoint? originator)
	{
		SshDataWriter writer = new(data);
		writer.WriteString(originator?.Address ?? string.Empty);
		writer.WriteUInt32((uint)(originator?.Port ?? 0));
	}
}
