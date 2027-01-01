// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;
using System.Security.Cryptography;
using System.Threading.Channels;

using LibraryChannel = GoldBull.Ssh.Channels.ISshChannel;

namespace GoldBull.NetTiller.TestKit.Fixtures;

internal sealed partial class ScriptedSshServer
{
	private Shell CreateShell(LibraryChannel channel, Connection connection)
	{
		ScriptedFault? fault = connection.Fault;
		bool FaultOnLine(string line)
		{
			if (fault is not { Stage: ScriptedFaultStage.ShellLine } || (fault.LinePrefix is not null && !line.StartsWith(fault.LinePrefix, StringComparison.Ordinal)))
			{
				return false;
			}

			Disconnect(channel.Connection, fault, connection.Position);
			return true;
		}

		return new Shell(channel, connection.Ended.Task, _transportFactory ?? AttachDevice(), _options, _errors.Enqueue, _stalledLines.Enqueue, _mismatches.Enqueue, FaultOnLine, _shutdown.Token);
	}

	// Makes the simulated device of a new shell and remembers it, before the shell starts, so that a test that reads Devices as soon as the shell opened finds it.
	private Func<ManualTimeProvider, IDeviceTransport> AttachDevice()
	{
		ScriptedDevice device = _deviceFactory!();
		_devices.Enqueue(device);
		return device.Attach;
	}

	/// <summary>
	/// The pump of one shell: client bytes to lines to the simulator, and the simulator's output back to the client.
	/// </summary>
	private sealed class Shell
	{
		private readonly LibraryChannel _channel;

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

		// Set when the channel closed or the connection ended (NetTiller closes the connection client first and sends no channel close): whatever the pump still has to say (the echo
		// of the logout it processes last) has nobody to hear it.
		private volatile bool _clientClosed;

		internal Shell(LibraryChannel channel, Task sessionEnded, Func<ManualTimeProvider, IDeviceTransport> attach, ScriptedServerOptions options, Action<string> report, Action<string> stalled, Action<string> mismatched, Func<string, bool> faultOnLine, CancellationToken shutdown)
		{
			_stalled = stalled;
			_mismatched = mismatched;
			_faultOnLine = faultOnLine;
			_channel = channel;
			_sessionEnded = sessionEnded;
			_attach = attach;
			_options = options;
			_shutdown = shutdown;
			_report = report;
		}

		internal Task Start()
		{
			_ = _channel.Closed.ContinueWith(static (_, state) => ((Shell)state!)._clientClosed = true, this, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
			_ = _sessionEnded.ContinueWith(static (_, state) => ((Shell)state!)._clientClosed = true, this, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
			return Task.Run(RunAsync, CancellationToken.None);
		}

		/// <summary>Ends the lines of the shell once everything the client sent was taken.</summary>
		internal void EndOfInput() => _ = _inbox.Writer.TryComplete();

		internal void OnData(ReadOnlyMemory<byte> data)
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
							await SendAsync(Encoding.UTF8.GetBytes(line.TrimEnd('\n') + "\r\n"), _shutdown);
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
						await TryCloseAsync(_channel, 0);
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

				await TryCloseAsync(_channel, 0);
			}
		}

		private async Task<bool> ClientLeftAsync()
		{
			if (_clientClosed)
			{
				return true;
			}

			// A pump that fails on a connection that is going down is judged when the connection has ended.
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
					await SendAsync(Encoding.UTF8.GetBytes(text), _shutdown);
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

		// Waits while the client takes nothing; the library cuts the bytes into packets.
		private async Task SendAsync(byte[] data, CancellationToken cancellationToken = default)
		{
			if (!_clientClosed)
			{
				await _channel.Stream.WriteAsync(data, cancellationToken);
			}
		}

		private async Task CloseChannelAsync()
		{
			// A real device needs a moment between echoing "exit" and closing the channel. Closing in the same instant is the dispose-deadlock scenario.
			if (_options.CloseDelay > TimeSpan.Zero)
			{
				await Task.Delay(_options.CloseDelay, _shutdown);
			}

			await TryCloseAsync(_channel, 0);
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
	}
}
