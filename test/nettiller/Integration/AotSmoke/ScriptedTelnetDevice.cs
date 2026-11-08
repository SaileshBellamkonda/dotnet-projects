// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

namespace GoldBull.NetTiller.Integration.AotSmoke;

/// <summary>
/// A scripted network device that the smoke host serves on the loopback interface (a raw <see cref="TcpListener"/>, in this process, no Telnet option negotiation): the
/// in-band <c>Username:</c> and <c>Password:</c> exchange of a router, then a small command line that answers a handful of commands the way a router does.
/// </summary>
/// <remarks>
/// <para>
/// The device is the counterpart that makes the host exercise real code paths: the client opens a real socket, the Telnet transport pumps real bytes, the platform description of the device
/// type drives the login, the setup and the prompt matching, and the answers go through the regular-expression engine, the read engine and the redactor.
/// </para>
/// <para>
/// A device that needs no login (<see cref="RequiresLogin"/> <see langword="false"/>) prints its prompt at once, like a terminal server does; the device type detection opens such a session.
/// </para>
/// </remarks>
internal sealed class ScriptedTelnetDevice : IDisposable
{
	/// <summary>The host name of the device; its prompt is built from it.</summary>
	internal const string HOST_NAME = "lab-r1";

	/// <summary>The password of every account of the device.</summary>
	internal const string ACCOUNT_PASSWORD = "Sm0ke-Pa55";

	/// <summary>The text of <c>show version</c>.</summary>
	internal const string VERSION_TEXT =
		"Cisco IOS Software, Smoke Edition Software (SMOKE-UNIVERSALK9-M), Version 15.9(3)M, RELEASE SOFTWARE (fc1)\r\n"
		+ "lab-r1 uptime is 3 weeks, 2 days\r\n"
		+ "System image file is \"flash:smoke-universalk9.bin\"\r\n";

	/// <summary>The text of <c>show running-config</c>: it holds secrets of several shapes that the redactor must mask.</summary>
	internal const string RUNNING_CONFIG_TEXT =
		"Building configuration...\r\n"
		+ "\r\n"
		+ "Current configuration : 612 bytes\r\n"
		+ "!\r\n"
		+ "version 15.9\r\n"
		+ "hostname lab-r1\r\n"
		+ "!\r\n"
		+ "enable secret 5 $1$vK3d$Qm4zTb8LcWn2PdYe6RjXa1\r\n"
		+ "username admin privilege 15 secret 9 $9$smokeSmokeSmoke$abcdefghijklmnopqrstuvwxyz0123456789ABCDEFG\r\n"
		+ "!\r\n"
		+ "interface Loopback0\r\n"
		+ " description management loopback\r\n"
		+ " ip address 192.0.2.1 255.255.255.255\r\n"
		+ "!\r\n"
		+ "snmp-server community Sm0keCommunity RO\r\n"
		+ "ntp server 192.0.2.123\r\n"
		+ "!\r\n"
		+ "line vty 0 4\r\n"
		+ " password 7 0861A0D55422\r\n"
		+ " login local\r\n"
		+ "!\r\n"
		+ "end\r\n";

	private static readonly TimeSpan _stopTimeout = TimeSpan.FromSeconds(5);

	private readonly TcpListener _listener;

	private readonly CancellationTokenSource _shutdown = new();

	private readonly ConcurrentQueue<string> _logins = new();

	private readonly ConcurrentQueue<string> _commands = new();

	private readonly ConcurrentDictionary<TcpClient, byte> _sockets = new();

	private readonly Task _accepting;

	private int _disposed;

	/// <summary>Starts a device on a free loopback port.</summary>
	/// <param name="requiresLogin">Whether the device asks for a user name and a password before its first prompt.</param>
	internal ScriptedTelnetDevice(bool requiresLogin)
	{
		RequiresLogin = requiresLogin;
		_listener = new TcpListener(IPAddress.Loopback, 0);
		_listener.Start();
		Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
		_accepting = Task.Run(AcceptLoopAsync, CancellationToken.None);
	}

	/// <summary>Gets the host name a client connects to.</summary>
	internal static string Host => "127.0.0.1";

	/// <summary>Gets the port the device listens on.</summary>
	internal int Port { get; }

	/// <summary>Gets a value that says whether the device asks for credentials.</summary>
	internal bool RequiresLogin { get; }

	/// <summary>Gets the user names that logged in, in the order they did.</summary>
	internal IReadOnlyList<string> Logins => [.. _logins];

	/// <summary>Gets the commands the device received after the login, in the order they arrived.</summary>
	internal IReadOnlyList<string> Commands => [.. _commands];

	/// <inheritdoc />
	public void Dispose()
	{
		if (Interlocked.Exchange(ref _disposed, 1) != 0)
		{
			return;
		}

		_shutdown.Cancel();
		_listener.Stop();
		_listener.Dispose();

		foreach (TcpClient client in _sockets.Keys)
		{
			client.Dispose();
		}

		_ = _accepting.Wait(_stopTimeout);
		_shutdown.Dispose();
	}

	private static string PromptFor(bool inConfig) => inConfig ? $"{HOST_NAME}(config)#" : $"{HOST_NAME}#";

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The accept loop is a background task of the scripted device: a failure of the listener ends the loop and the host sees a refused connection.")]
	private async Task AcceptLoopAsync()
	{
		while (!_shutdown.IsCancellationRequested)
		{
			TcpClient client;
			try
			{
				client = await _listener.AcceptTcpClientAsync(_shutdown.Token);
			}
			catch (Exception)
			{
				return;
			}

			client.NoDelay = true;
			_ = _sockets.TryAdd(client, 0);
			_ = Task.Run(() => ServeAsync(client), CancellationToken.None);
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "One connection is a background task: whatever ends it (the client closing, the host shutting down) ends only that connection.")]
	private async Task ServeAsync(TcpClient client)
	{
		try
		{
			await using NetworkStream stream = client.GetStream();
			await new Connection(this, stream, _shutdown.Token).RunAsync();
		}
		catch (Exception ex)
		{
			// The client went away or the host is shutting down.
			_ = ex;
		}
		finally
		{
			_ = _sockets.TryRemove(client, out _);
			client.Dispose();
		}
	}

	private sealed class Connection(ScriptedTelnetDevice owner, NetworkStream stream, CancellationToken shutdown)
	{
		private readonly byte[] _single = new byte[1];

		private char _previous;

		internal async Task RunAsync()
		{
			if (owner.RequiresLogin && !await LoginAsync())
			{
				return;
			}

			bool inConfig = false;
			await WriteAsync("\r\n" + PromptFor(inConfig));

			while (await ReadLineAsync() is { } line)
			{
				if (line.Length > 0)
				{
					owner._commands.Enqueue(line);
				}

				if (line is "exit" or "logout" && !inConfig)
				{
					await WriteAsync(line + "\r\n");
					return;
				}

				string echo = line + "\r\n";
				string reply = line switch
				{
					"" => "\r\n",
					"terminal width 511" or "terminal length 0" => echo,
					"show version" => echo + VERSION_TEXT,
					"show running-config" => echo + RUNNING_CONFIG_TEXT,
					"configure terminal" => Enter(ref inConfig, echo + "Enter configuration commands, one per line.  End with CNTL/Z.\r\n"),
					"end" or "exit" when inConfig => Leave(ref inConfig, echo),
					_ when inConfig => echo,
					_ => echo + "% Invalid input detected at '^' marker.\r\n",
				};

				await WriteAsync(reply + PromptFor(inConfig));
			}
		}

		private static string Enter(ref bool inConfig, string text)
		{
			inConfig = true;
			return text;
		}

		private static string Leave(ref bool inConfig, string text)
		{
			inConfig = false;
			return text;
		}

		private async Task<bool> LoginAsync()
		{
			await WriteAsync("\r\nUser Access Verification\r\n\r\nUsername: ");

			for (int attempt = 0; attempt < 3; attempt++)
			{
				string? user = await ReadNonBlankLineAsync();
				if (user is null)
				{
					return false;
				}

				await WriteAsync("Password: ");
				string? password = await ReadNonBlankLineAsync();
				if (password is null)
				{
					return false;
				}

				if (string.Equals(password, ACCOUNT_PASSWORD, StringComparison.Ordinal))
				{
					owner._logins.Enqueue(user);

					// A badly configured terminal that echoes what is typed at the password prompt: the session transcript must hold the mask and not the password.
					await WriteAsync(password + "\r\n");
					return true;
				}

				await WriteAsync("\r\n% Login invalid\r\n\r\nUsername: ");
			}

			return false;
		}

		private async Task<string?> ReadNonBlankLineAsync()
		{
			while (await ReadLineAsync() is { } line)
			{
				if (line.Length > 0)
				{
					return line;
				}
			}

			return null;
		}

		// A line ends at CR or LF; the LF or NUL that follows a CR belongs to it (the Telnet end of line is CR LF or CR NUL).
		private async Task<string?> ReadLineAsync()
		{
			StringBuilder line = new();

			while (true)
			{
				if (await stream.ReadAsync(_single, shutdown) == 0)
				{
					return null;
				}

				char current = (char)_single[0];
				char before = _previous;
				_previous = current;

				if (before == '\r' && current is '\n' or '\0')
				{
					_previous = '\0';
					continue;
				}

				if (current is '\r' or '\n')
				{
					return line.ToString();
				}

				line.Append(current);
			}
		}

		private async Task WriteAsync(string text)
		{
			byte[] bytes = Encoding.ASCII.GetBytes(text);
			await stream.WriteAsync(bytes, shutdown);
			await stream.FlushAsync(shutdown);
		}
	}
}
