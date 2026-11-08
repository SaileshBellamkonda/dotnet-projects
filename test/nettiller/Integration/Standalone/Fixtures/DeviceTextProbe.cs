// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Renci.SshNet;

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// The two proofs of a device text leak test. The first is that the text of the server really reaches the SSH stack (a plain SSH.NET client against a server with the same fault
/// shows the marker in the message of the exception SSH.NET raises), so that the second, that the marker is absent from everything NetTiller throws and logs, is not vacuous.
/// </summary>
internal static class DeviceTextProbe
{
	private static readonly TimeSpan _rawTimeout = TimeSpan.FromSeconds(15);

	/// <summary>Enumerates an exception, every exception it wraps and every exception it aggregates, depth first.</summary>
	/// <param name="exception">The exception to start from.</param>
	/// <returns>The exceptions.</returns>
	public static IEnumerable<Exception> Flatten(Exception exception)
	{
		ArgumentNullException.ThrowIfNull(exception);

		yield return exception;
		if (exception is AggregateException aggregate)
		{
			foreach (Exception inner in aggregate.InnerExceptions.SelectMany(Flatten))
			{
				yield return inner;
			}
		}
		else if (exception.InnerException is { } wrapped)
		{
			foreach (Exception inner in Flatten(wrapped))
			{
				yield return inner;
			}
		}
	}

	/// <summary>Asserts that the marker is in no message, no <c>ToString()</c> and no <c>Data</c> value of the exception and of everything it wraps, and in no captured log entry.</summary>
	/// <param name="marker">The text the server sent.</param>
	/// <param name="failure">The exception the call threw.</param>
	/// <param name="logs">The log entries the client wrote.</param>
	public static void AssertAbsent(string marker, Exception failure, CapturingLoggerProvider logs)
	{
		ArgumentNullException.ThrowIfNull(failure);
		ArgumentNullException.ThrowIfNull(logs);

		AssertExceptionIsClean(marker, failure);
		AssertLogsAreClean(marker, logs);
	}

	/// <summary>Asserts that the marker is in no message, no <c>ToString()</c> and no <c>Data</c> value of the exception and of everything it wraps.</summary>
	/// <param name="marker">The text the server sent.</param>
	/// <param name="failure">The exception the call threw.</param>
	public static void AssertExceptionIsClean(string marker, Exception failure)
	{
		ArgumentNullException.ThrowIfNull(failure);

		Assert.DoesNotContain(marker, failure.ToString(), StringComparison.Ordinal);
		foreach (Exception exception in Flatten(failure))
		{
			Assert.DoesNotContain(marker, exception.Message, StringComparison.Ordinal);
			Assert.DoesNotContain(marker, exception.ToString(), StringComparison.Ordinal);
			foreach (System.Collections.DictionaryEntry entry in exception.Data)
			{
				Assert.DoesNotContain(marker, Convert.ToString(entry.Key, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty, StringComparison.Ordinal);
				Assert.DoesNotContain(marker, Convert.ToString(entry.Value, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty, StringComparison.Ordinal);
			}
		}
	}

	/// <summary>Asserts that the marker is in no captured log entry.</summary>
	/// <param name="marker">The text the server sent.</param>
	/// <param name="logs">The log entries the client wrote.</param>
	public static void AssertLogsAreClean(string marker, CapturingLoggerProvider logs)
	{
		ArgumentNullException.ThrowIfNull(logs);

		foreach (string entry in logs.Entries)
		{
			Assert.DoesNotContain(marker, entry, StringComparison.Ordinal);
		}
	}

	/// <summary>Connects a plain SSH.NET client to the server, which is set to fail the connection, and returns the exception SSH.NET raises.</summary>
	/// <param name="server">The server.</param>
	/// <returns>The exception of <c>SshClient.Connect</c>.</returns>
	public static Exception RawConnectFailure(ScriptedSshServer server)
	{
		ArgumentNullException.ThrowIfNull(server);

		using SshClient raw = CreateRaw(server);
		return Assert.ThrowsAny<Exception>(raw.Connect);
	}

	/// <summary>
	/// Opens a shell on a plain SSH.NET client, types the line, and waits until the server has disconnected the client. This is the control of the open-shell tests, and it
	/// shows a limit of the control: once a connection is up, SSH.NET keeps no trace of the description of the disconnect message that user code can reach (the writes and reads
	/// that follow fail with <c>Client not connected.</c> or an <see cref="ObjectDisposedException"/>), so the marker is visible to a client only when the disconnect arrives while an
	/// operation waits on the session (the connect tests). What this control proves is that the connection really is dropped by the server on that line.
	/// </summary>
	/// <param name="server">The server, which is set to disconnect on a line of the shell.</param>
	/// <param name="line">The line to type.</param>
	/// <returns>A task that ends when SSH.NET has noticed the disconnect; it fails when that does not happen within <see cref="TestTime.Soon"/>.</returns>
	public static async Task RawShellDropAsync(ScriptedSshServer server, string line)
	{
		ArgumentNullException.ThrowIfNull(server);

		using SshClient raw = CreateRaw(server);
		raw.Connect();
		using ShellStream shell = raw.CreateShellStream("xterm", 80, 24, 0, 0, 1024);
		shell.WriteLine(line);

		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, TestTime.Soon);
		while (raw.IsConnected)
		{
			await Task.Delay(TimeSpan.FromMilliseconds(25), limit.Token);
		}
	}

	/// <summary>Downloads through a plain SSH.NET SCP client from the server, which is set to answer with an error line, and returns the exception SSH.NET raises.</summary>
	/// <param name="server">The server.</param>
	/// <returns>The exception of <c>ScpClient.Download</c>.</returns>
	public static Exception RawScpFailure(ScriptedSshServer server)
	{
		ArgumentNullException.ThrowIfNull(server);

		using ScpClient raw = new(CreateInfo(server), RemotePathTransformation.ShellQuote);
		raw.HostKeyReceived += (_, e) => e.CanTrust = true;
		raw.Connect();
		using MemoryStream sink = new();
		return Assert.ThrowsAny<Exception>(() => raw.Download("/var/tmp/leak-test.bin", sink));
	}

	private static SshClient CreateRaw(ScriptedSshServer server)
	{
		SshClient raw = new(CreateInfo(server));
		raw.HostKeyReceived += (_, e) => e.CanTrust = true;
		return raw;
	}

	private static ConnectionInfo CreateInfo(ScriptedSshServer server) =>
		new(ScriptedSshServer.Host, server.Port, ScriptedCredentials.USER, new PasswordAuthenticationMethod(ScriptedCredentials.USER, ScriptedCredentials.PASSWORD))
		{
			Timeout = _rawTimeout,
		};
}
