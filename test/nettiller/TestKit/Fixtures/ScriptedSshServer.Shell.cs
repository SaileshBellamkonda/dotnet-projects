// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;
using System.Security.Cryptography;
using System.Threading.Channels;

using FxSsh;
using FxSsh.Algorithms;
using FxSsh.Services;

namespace GoldBull.NetTiller.TestKit.Fixtures;

internal sealed partial class ScriptedSshServer
{
	/// <summary>
	/// The pump of one shell: client bytes to lines to the simulator, and the simulator's output back to the client.
	/// </summary>
	private sealed class Shell
	{
		private readonly SessionChannel _channel;

		private readonly ChannelDataTap _tap;

		private readonly Task _sessionEnded;

		private readonly Func<ManualTimeProvider, IDeviceTransport> _attach;

		private readonly ScriptedServerOptions _options;

		private readonly CancellationToken _shutdown;

		private readonly Action<string> _report;

		private readonly Action<string> _stalled;

		private readonly Action<string> _mismatched;

		private readonly Func<string, bool> _faultOnLine;

		private readonly Channel<string> _inbox = System.Threading.Channels.Channel.CreateUnbounded<string>(new UnboundedChannelOptions { SingleReader = true });

		private readonly StringBuilder _typed = new();

		// Set when the client closed the channel or its session ended (NetTiller closes the connection client first and sends no channel close): whatever the pump still has to say (the echo
		// of the logout it processes last) has nobody to hear it.
		private volatile bool _clientClosed;

		internal Shell(SessionChannel channel, ChannelDataTap tap, Task sessionEnded, Func<ManualTimeProvider, IDeviceTransport> attach, ScriptedServerOptions options, Action<string> report, Action<string> stalled, Action<string> mismatched, Func<string, bool> faultOnLine, CancellationToken shutdown)
		{
			_stalled = stalled;
			_mismatched = mismatched;
			_faultOnLine = faultOnLine;
			_channel = channel;
			_tap = tap;
			_sessionEnded = sessionEnded;
			_attach = attach;
			_options = options;
			_shutdown = shutdown;
			_report = report;
		}

		internal Task Start()
		{
			_tap.Subscribe(_channel.ServerChannelId, OnData);
			_channel.CloseReceived += (_, _) =>
			{
				_clientClosed = true;
				_ = _inbox.Writer.TryComplete();

				// A server answers the close of the client with its own (RFC 4254 section 5.3); FxSsh does not, and SSH.NET then waits for its ChannelCloseTimeout (one second).
				TryClose();
			};
			_channel.EofReceived += (_, _) => _ = _inbox.Writer.TryComplete();
			_ = _sessionEnded.ContinueWith(static (_, state) => ((Shell)state!).OnSessionEnded(), this, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
			return Task.Run(RunAsync, CancellationToken.None);
		}

		private void OnSessionEnded()
		{
			_clientClosed = true;
			_ = _inbox.Writer.TryComplete();
		}

		private void OnData(ReadOnlyMemory<byte> data)
		{
			// SSH may split or coalesce writes: collect until a line terminator (a lone CR is what a terminal sends for Enter).
			_ = _typed.Append(Encoding.UTF8.GetString(data.Span));
			string text = _typed.ToString().Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
			int last = text.LastIndexOf('\n');
			if (last < 0)
			{
				_ = _typed.Clear().Append(text);
				return;
			}

			_ = _typed.Clear().Append(text, last + 1, text.Length - last - 1);
			foreach (string line in text[..last].Split('\n'))
			{
				Trace("<< " + line);
				_ = _inbox.Writer.TryWrite(line + "\n");
			}
		}

		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The pump is a background task: whatever fails is recorded on the server (tests can assert it is empty) and ends the shell instead of becoming an unobserved task exception.")]
		private async Task RunAsync()
		{
			try
			{
				ManualTimeProvider time = new();
				IDeviceTransport transport = _attach(time);
				await PumpAsync(transport);

				await foreach (string line in _inbox.Reader.ReadAllAsync(_shutdown))
				{
					// A fault that strikes on a line ends the connection instead of answering it.
					if (_faultOnLine(line))
					{
						return;
					}

					if (_options.Stall?.Invoke(line) == true)
					{
						_stalled(line.TrimEnd('\n'));
						if (_options.EchoStalledLines)
						{
							_channel.SendData(Encoding.UTF8.GetBytes(line.TrimEnd('\n') + "\r\n"));
						}

						continue;
					}

					try
					{
						await transport.WriteAsync(line, _shutdown);
					}
					catch (ReplayMismatchException mismatch)
					{
						// A replayed device that does not expect the line: the diff stays at the server, the channel ends, and nothing of the diff reaches the client.
						_mismatched(mismatch.Message);
						TryClose();
						return;
					}

					await PumpAsync(transport);
					if (!transport.IsAlive)
					{
						break;
					}
				}

				if (!transport.IsAlive)
				{
					await CloseChannelAsync();
				}
			}
			catch (OperationCanceledException)
			{
				// The server is shutting down.
			}
			catch (Exception ex)
			{
				// A pump that fails because the client already left is not a failure of the server.
				if (!await ClientLeftAsync().ConfigureAwait(false))
				{
					_report("Shell pump failed: " + SocketFailureText(ex));
				}

				TryClose();
			}
		}

		private async Task<bool> ClientLeftAsync()
		{
			if (_clientClosed)
			{
				return true;
			}

			// FxSsh drops the socket of a session before it raises Disconnected, so a pump that fails in between is judged when the session has ended.
			try
			{
				await _sessionEnded.WaitAsync(_sessionEndGrace, _shutdown).ConfigureAwait(false);
				return true;
			}
			catch (TimeoutException)
			{
				return false;
			}
			catch (OperationCanceledException)
			{
				// The server is shutting down.
				return true;
			}
		}

		private async Task PumpAsync(IDeviceTransport transport)
		{
			while (true)
			{
				string text = transport.ReadAvailable();
				if (text.Length > 0)
				{
					Trace(">> " + text);
					SendInPackets(Encoding.UTF8.GetBytes(text));
					continue;
				}

				// Nothing readable: let the fake clock run up to the next scheduled chunk (a delayed response), if there is one in the window.
				if (transport.IsAlive && await transport.WaitForDataAsync(_options.DelayedOutputWindow, _shutdown))
				{
					continue;
				}

				return;
			}
		}

		/// <summary>Sends bytes to the client in channel-data packets no larger than <see cref="MAX_DATA_PACKET_BYTES"/>, in order.</summary>
		private void SendInPackets(byte[] data)
		{
			for (int offset = 0; offset < data.Length && !_clientClosed; offset += MAX_DATA_PACKET_BYTES)
			{
				_channel.SendData(data.AsSpan(offset, Math.Min(MAX_DATA_PACKET_BYTES, data.Length - offset)).ToArray());
			}
		}

		private async Task CloseChannelAsync()
		{
			// A real device needs a moment between echoing "exit" and closing the channel. Closing in the same instant is the dispose-deadlock scenario.
			if (_options.CloseDelay > TimeSpan.Zero)
			{
				await Task.Delay(_options.CloseDelay, _shutdown);
			}

			TryClose();
		}

		private static void Trace(string message)
		{
			if (!string.IsNullOrWhiteSpace(_tracePath))
			{
				string text = message.Replace("\r", "\\r", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal);
				lock (_traceLock)
				{
					File.AppendAllText(_tracePath, string.Create(CultureInfo.InvariantCulture, $"[{DateTime.UtcNow:HH:mm:ss.fff}] {text}{Environment.NewLine}"));
				}
			}
		}

		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Closing a channel that the client (or the server) already closed can fail in FxSsh in ways that carry no information; the close is best effort and must never raise into FxSsh's message loop.")]
		private void TryClose()
		{
			try
			{
				_channel.SendEof();
				_channel.SendClose(0);
			}
			catch (Exception ex) when (ex is not OutOfMemoryException)
			{
				// The channel is already closed, or the client already went away.
				_ = ex;
			}
		}
	}
}
