// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;
using System.Threading.Channels;

namespace GoldBull.Integration.NetTiller.Standalone;

internal sealed partial class ScriptedTelnetServer
{
	/// <summary>
	/// The pump of one Telnet connection: the in-band login exchange (when <see cref="ScriptedTelnetServerOptions.LoginMode"/> requires one), then client
	/// bytes to lines to the simulator, and the simulator's output back to the client.
	/// </summary>
	private sealed class Connection
	{
		private readonly NetworkStream _stream;

		private readonly ScriptedTelnetServerOptions _options;

		private readonly Action<string> _report;

		private readonly CancellationToken _shutdown;

		private readonly Channel<string> _inbox = Channel.CreateUnbounded<string>(new UnboundedChannelOptions { SingleReader = true });

		private readonly StringBuilder _typed = new();

		// Set when the client closed the connection: whatever the pump still has to say has nobody to hear it.
		private volatile bool _clientClosed;

		// Set once login has completed (or was never required): gates trace masking, since only the login exchange can carry the password (see Trace calls
		// in OnData). Starts true for ScriptedTelnetLoginMode.None, where no exchange ever happens.
		private volatile bool _loginComplete;

		internal Connection(NetworkStream stream, ScriptedTelnetServerOptions options, Action<string> report, CancellationToken shutdown)
		{
			_stream = stream;
			_options = options;
			_report = report;
			_shutdown = shutdown;
		}

		internal async Task RunAsync(Func<ScriptedDevice> deviceFactory, Action<string> onLogin, Action<ScriptedDevice> onDevice, Action onPasswordAttempt)
		{
			_ = Task.Run(ReceiveLoopAsync, CancellationToken.None);

			ManualTimeProvider time = new();
			ScriptedDeviceTransport transport;

			if (_options.LoginMode == ScriptedTelnetLoginMode.None)
			{
				_loginComplete = true;
				ScriptedDevice device = deviceFactory();
				onDevice(device);
				transport = device.Attach(time);
			}
			else
			{
				string? username = await LoginAsync(onPasswordAttempt).ConfigureAwait(false);
				_loginComplete = true;
				if (username is null)
				{
					// The client gave up (EOF) before completing login: nothing more to pump.
					return;
				}

				onLogin(username);
				ScriptedDevice device = deviceFactory();
				onDevice(device);
				transport = device.Attach(time);
			}

			await PumpAsync(transport).ConfigureAwait(false);

			await foreach (string line in _inbox.Reader.ReadAllAsync(_shutdown))
			{
				if (_options.DisconnectOnLine?.Invoke(line.TrimEnd('\n')) == true)
				{
					// Abrupt close: no response, no graceful FIN, a reset the client's receive loop observes as a broken connection.
					_stream.Socket.LingerState = new LingerOption(true, 0);
					_stream.Socket.Close();
					return;
				}

				if (_options.Stall?.Invoke(line) == true)
				{
					if (_options.EchoStalledLines)
					{
						await WriteRawAsync(line.TrimEnd('\n') + "\r\n").ConfigureAwait(false);
					}

					continue;
				}

				await transport.WriteAsync(line, _shutdown).ConfigureAwait(false);
				await PumpAsync(transport).ConfigureAwait(false);
				if (!transport.IsAlive)
				{
					break;
				}
			}

			if (!transport.IsAlive)
			{
				await CloseGracefullyAsync().ConfigureAwait(false);
			}
		}

		/// <summary>Runs the in-band Username/Password exchange, ignoring blank lines (see the class remarks).</summary>
		/// <param name="onPasswordAttempt">Called once per non-blank line submitted at the password prompt, whether or not it is correct.</param>
		/// <returns>The accepted user name, or <see langword="null"/> when the client closed the connection before completing login.</returns>
		private async Task<string?> LoginAsync(Action onPasswordAttempt)
		{
			StringBuilder greeting = new();
			if (!string.IsNullOrEmpty(_options.Banner))
			{
				greeting.Append(_options.Banner);
			}

			greeting.Append(_options.UsernamePrompt);
			await WriteRawAsync(greeting.ToString()).ConfigureAwait(false);

			string? username = await ReadNonBlankLineAsync().ConfigureAwait(false);
			if (username is null)
			{
				return null;
			}

			await WriteRawAsync(_options.PasswordPrompt).ConfigureAwait(false);

			while (true)
			{
				string? password = await ReadNonBlankLineAsync().ConfigureAwait(false);
				if (password is null)
				{
					return null;
				}

				onPasswordAttempt();
				if (_options.Accounts.TryGetValue(username, out string? expected) && string.Equals(expected, password, StringComparison.Ordinal))
				{
					return username;
				}

				await WriteRawAsync("\r\n% Login invalid\r\n\r\n" + _options.PasswordPrompt).ConfigureAwait(false);
			}
		}

		/// <summary>Reads lines from the inbox until a non-blank one arrives (a bare Enter nudge is ignored, never counted as an answer).</summary>
		/// <returns>The line without its terminator, or <see langword="null"/> when the client closed the connection first.</returns>
		private async Task<string?> ReadNonBlankLineAsync()
		{
			await foreach (string line in _inbox.Reader.ReadAllAsync(_shutdown))
			{
				string trimmed = line.TrimEnd('\r', '\n');
				if (trimmed.Length > 0)
				{
					return trimmed;
				}
			}

			return null;
		}

		private async Task PumpAsync(ScriptedDeviceTransport transport)
		{
			while (true)
			{
				string text = transport.ReadAvailable();
				if (text.Length > 0)
				{
					Trace(">> " + text);
					await WriteRawAsync(text).ConfigureAwait(false);
					continue;
				}

				if (transport.IsAlive && await transport.WaitForDataAsync(_options.DelayedOutputWindow, _shutdown).ConfigureAwait(false))
				{
					continue;
				}

				return;
			}
		}

		private async Task CloseGracefullyAsync()
		{
			// A real device needs a moment between echoing "exit" and closing the connection.
			if (_options.CloseDelay > TimeSpan.Zero)
			{
				await Task.Delay(_options.CloseDelay, _shutdown).ConfigureAwait(false);
			}

			try
			{
				_stream.Socket.Shutdown(SocketShutdown.Send);
			}
			catch (Exception ex) when (ex is SocketException or ObjectDisposedException)
			{
				_ = ex;
			}
		}

		[SuppressMessage("Design", "CA1031:Do not catch general exception types",
			Justification = "A write that fails because the client already left is not a failure of the server; the receive loop observes the closed connection independently.")]
		private async Task WriteRawAsync(string text)
		{
			if (_clientClosed)
			{
				return;
			}

			try
			{
				byte[] bytes = Encoding.UTF8.GetBytes(text);
				await _stream.WriteAsync(bytes, _shutdown).ConfigureAwait(false);
				await _stream.FlushAsync(_shutdown).ConfigureAwait(false);
			}
			catch (Exception ex) when (ex is not OutOfMemoryException)
			{
				_clientClosed = true;
				_ = ex;
			}
		}

		[SuppressMessage("Design", "CA1031:Do not catch general exception types",
			Justification = "The receive loop is a background task: whatever fails means the connection is unusable, recorded as a close, exactly like ScriptedSshServer.Shell.OnData's channel handlers.")]
		private async Task ReceiveLoopAsync()
		{
			byte[] buffer = new byte[4096];
			try
			{
				while (true)
				{
					int read = await _stream.ReadAsync(buffer, _shutdown).ConfigureAwait(false);
					if (read <= 0)
					{
						break;
					}

					OnData(buffer.AsSpan(0, read));
				}
			}
			catch (OperationCanceledException)
			{
				// The server is shutting down.
			}
			catch (Exception ex) when (ex is not OutOfMemoryException)
			{
				_ = ex;
			}
			finally
			{
				_clientClosed = true;
				_ = _inbox.Writer.TryComplete();
			}
		}

		private void OnData(ReadOnlySpan<byte> data)
		{
			// The client may split or coalesce writes: collect until a line terminator (a lone CR is what a terminal sends for Enter).
			_ = _typed.Append(Encoding.UTF8.GetString(data));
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
				// A line arriving before login completes can be the password: it is never traced verbatim, unlike ScriptedSshServer (which never even
				// sees the password, since the SSH server authenticates the client itself, outside the shell it pumps).
				Trace("<< " + (_loginComplete ? line : "********"));
				_ = _inbox.Writer.TryWrite(line + "\n");
			}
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
