// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Channels;
using GoldBull.Ssh.Models;

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// The two proofs of a device text leak test. The first is that the text of the server really reaches the SSH stack (a plain client of the SSH library against a server with the same fault is
/// given the marker), so that the second, that the marker is absent from everything NetTiller throws and logs, is not vacuous.
/// </summary>
internal static class DeviceTextProbe
{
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

	/// <summary>Connects a plain client of the SSH library to the server, which is set to fail the connection, and returns an exception that holds what the library was told.</summary>
	/// <param name="server">The server.</param>
	/// <param name="cancellationToken">A token that abandons the connect.</param>
	/// <returns>An exception whose message is the description of the disconnect.</returns>
	public static async Task<Exception> RawConnectFailureAsync(ScriptedSshServer server, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(server);

		return new SshDisconnectedException(await RawSshClient.ReadDisconnectTextAsync(ScriptedSshServer.Host, server.Port, ScriptedCredentials.USER, ScriptedCredentials.PASSWORD, cancellationToken));
	}

	/// <summary>
	/// Opens a shell on a plain client of the SSH library, types the line, and waits until the server has disconnected the client. This is the control of the open-shell tests: it proves that the
	/// connection really is dropped by the server on that line.
	/// </summary>
	/// <param name="server">The server, which is set to disconnect on a line of the shell.</param>
	/// <param name="line">The line to type.</param>
	/// <returns>A task that ends when the client has noticed the disconnect; it fails when that does not happen within <see cref="TestTime.Soon"/>.</returns>
	public static async Task RawShellDropAsync(ScriptedSshServer server, string line)
	{
		ArgumentNullException.ThrowIfNull(server);

		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, TestTime.Soon);
		await using RawSshClient raw = await ConnectAsync(server, limit.Token);
		RawSshShell shell = await raw.OpenShellAsync(limit.Token);
		await shell.WriteAsync(line + "\n", limit.Token);
		await raw.Connection.Closed.WaitAsync(limit.Token);
	}

	/// <summary>Starts an SCP download with a plain client of the SSH library from the server, which is set to answer with an error line, and returns an exception that holds what the server sent.</summary>
	/// <param name="server">The server.</param>
	/// <param name="cancellationToken">A token that abandons the download.</param>
	/// <returns>An exception whose message is the answer of the server.</returns>
	public static async Task<Exception> RawScpFailureAsync(ScriptedSshServer server, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(server);

		using CancellationTokenSource limit = TestTime.Bound(cancellationToken, TestTime.Soon);
		await using RawSshClient raw = await ConnectAsync(server, limit.Token);
		try
		{
			await using Stream scp = await raw.StartCommandAsync("scp -f /var/tmp/leak-test.bin", limit.Token);
			await scp.WriteAsync(new byte[1], limit.Token);
			using MemoryStream answer = new();
			await scp.CopyToAsync(answer, limit.Token);
			return new IOException(Encoding.UTF8.GetString(answer.ToArray()));
		}
		catch (SshDisconnectedException failure)
		{
			// The server disconnected on the request: the description is what it sent.
			return new SshDisconnectedException(failure.Disconnect?.Description ?? (raw.Connection as ISshDroppableConnection)?.Disconnection?.Description ?? failure.Message);
		}
	}

	private static Task<RawSshClient> ConnectAsync(ScriptedSshServer server, CancellationToken cancellationToken) =>
		RawSshClient.ConnectAsync(ScriptedSshServer.Host, server.Port, ScriptedCredentials.USER, ScriptedCredentials.PASSWORD, cancellationToken);
}
