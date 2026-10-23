// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using Renci.SshNet;
using Renci.SshNet.Common;

namespace GoldBull.NetTiller.TestKit.Live;

/// <summary>
/// Prepares a fresh RouterOS 7 router for NetTiller, the way an operator does at the first login: the account <c>admin</c> starts with an empty password, and its first interactive login stops at the
/// licence question. NetTiller answers neither, so the lab does both before it connects.
/// </summary>
/// <remarks>
/// <para>
/// There are two steps, and the order matters. First an SSH exec request (no shell, so no question) sets the password of <c>admin</c>, which removes the forced password change of an empty password.
/// Then one throw-away interactive login with the same login-name options NetTiller uses reads up to <c>Do you want to see the software license? [Y/n]:</c>, answers <c>n</c> and reads to the prompt. The throw-away
/// login is needed because the Enter that every NetTiller session writes when it opens would reach the question first and answer it with its default (yes), after which the router pages the licence text.
/// A router that has been logged in to before shows no question, and the login then ends at the prompt.
/// </para>
/// <para>
/// The guest of the container is a virtual machine that boots after the container is up: a connection made before the guest answers is accepted by the container and then hangs, so every attempt here is short
/// and the first step is repeated until the guest prints its version. Nothing here logs the password or any text the router printed for a command that carries it.
/// </para>
/// </remarks>
internal static partial class RouterOsFirstLogin
{
	/// <summary>The login-name options NetTiller appends for this platform (no colours, no terminal detection, 512 columns, 1000 rows); the throw-away login uses the same.</summary>
	private const string LOGIN_SUFFIX = "+ct512w1000h";

	private static readonly TimeSpan _guestBudget = TimeSpan.FromMinutes(3);

	private static readonly TimeSpan _attemptLimit = TimeSpan.FromSeconds(15);

	private static readonly TimeSpan _attemptPause = TimeSpan.FromSeconds(2);

	private static readonly TimeSpan _readLimit = TimeSpan.FromSeconds(60);

	private static readonly TimeSpan _closeLimit = TimeSpan.FromSeconds(5);

	/// <summary>Waits for the guest, sets the password of the account and declines the licence in a throw-away interactive login.</summary>
	/// <param name="host">The host of the published SSH port.</param>
	/// <param name="port">The published SSH port.</param>
	/// <param name="user">The account, <c>admin</c>.</param>
	/// <param name="password">The password to set: letters and digits only, because it goes into a command.</param>
	/// <param name="cancellationToken">A token that abandons the preparation.</param>
	/// <returns>A task that completes when NetTiller can connect with <paramref name="password"/>.</returns>
	/// <exception cref="Xunit.Sdk.XunitException">The guest never answered, the password was not accepted, or the throw-away login ended at neither the question nor the prompt.</exception>
	public static async Task PrepareAsync(string host, int port, string user, string password, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(host);
		ArgumentException.ThrowIfNullOrWhiteSpace(user);
		ArgumentException.ThrowIfNullOrWhiteSpace(password);

		await WaitForGuestAsync(host, port, user, cancellationToken).ConfigureAwait(false);

		string reply = await ExecAsync(host, port, user, string.Empty, $"/user set {user} password={password}", cancellationToken).ConfigureAwait(false);
		if (!string.IsNullOrWhiteSpace(reply))
		{
			Assert.Fail($"Setting the password of {user} on the RouterOS node printed '{reply.Replace(password, "<password>", StringComparison.Ordinal).Trim()}' instead of nothing.");
		}

		await DeclineLicenceAsync(host, port, user, password, cancellationToken).ConfigureAwait(false);
	}

	[GeneratedRegex(@"\[Y/n\]:|\[[^\]@]+@[^\]]+\] > ", RegexOptions.CultureInvariant)]
	private static partial Regex QuestionOrPrompt();

	[GeneratedRegex(@"\[[^\]@]+@[^\]]+\] > ", RegexOptions.CultureInvariant)]
	private static partial Regex Prompt();

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever goes wrong on one attempt (a refused connection, a timeout, a dropped channel) means the guest is not up yet; the last failure goes into the failure of the wait.")]
	private static async Task WaitForGuestAsync(string host, int port, string user, CancellationToken cancellationToken)
	{
		Stopwatch clock = Stopwatch.StartNew();
		string last = "no attempt was made";
		int attempt = 0;
		while (clock.Elapsed < _guestBudget)
		{
			attempt++;
			try
			{
				string output = await ExecAsync(host, port, user, string.Empty, "/system resource print", cancellationToken).ConfigureAwait(false);
				if (output.Contains("version:", StringComparison.Ordinal))
				{
					return;
				}

				last = $"attempt {attempt}: the reply held no version line";
			}
			catch (Exception ex) when (!cancellationToken.IsCancellationRequested && ex is not OutOfMemoryException)
			{
				last = $"attempt {attempt}: {ex.GetType().Name}: {ex.Message}";
			}

			await Task.Delay(_attemptPause, cancellationToken).ConfigureAwait(false);
		}

		Assert.Fail($"The RouterOS guest at {host}:{port} did not answer an SSH exec request of `/system resource print` within {_guestBudget.TotalMinutes:F0} minutes of the SSH banner; the last failure was {last}.");
	}

	private static async Task<string> ExecAsync(string host, int port, string user, string password, string command, CancellationToken cancellationToken)
	{
		using SshClient client = CreateClient(host, port, user, password, _attemptLimit);
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		limit.CancelAfter(_attemptLimit);
		await client.ConnectAsync(limit.Token).ConfigureAwait(false);
		using SshCommand exec = client.CreateCommand(command);
		await exec.ExecuteAsync(limit.Token).ConfigureAwait(false);
		return exec.Result + exec.Error;
	}

	private static async Task DeclineLicenceAsync(string host, int port, string user, string password, CancellationToken cancellationToken)
	{
		using SshClient client = CreateClient(host, port, user + LOGIN_SUFFIX, password, _readLimit);
		await client.ConnectAsync(cancellationToken).ConfigureAwait(false);
		using ShellStream shell = client.CreateShellStream("vt100", 80, 24, 0, 0, 8192);

		string? first = await Task.Run(() => shell.Expect(QuestionOrPrompt(), _readLimit), cancellationToken).ConfigureAwait(false);
		if (first is null)
		{
			Assert.Fail($"The first interactive login to the RouterOS node ended at neither the licence question nor the prompt within {_readLimit.TotalSeconds:F0} seconds.");
		}

		if (first.Contains("[Y/n]:", StringComparison.Ordinal))
		{
			await WriteAsync(shell, "n\r", cancellationToken).ConfigureAwait(false);
			string? prompt = await Task.Run(() => shell.Expect(Prompt(), _readLimit), cancellationToken).ConfigureAwait(false);
			if (prompt is null)
			{
				Assert.Fail($"The RouterOS node showed no prompt within {_readLimit.TotalSeconds:F0} seconds of the answer `n` to the licence question.");
			}
		}

		await WriteAsync(shell, "/quit\r", cancellationToken).ConfigureAwait(false);
		await DrainAsync(shell, cancellationToken).ConfigureAwait(false);
	}

	private static async Task WriteAsync(ShellStream shell, string text, CancellationToken cancellationToken)
	{
		await shell.WriteAsync(Encoding.ASCII.GetBytes(text), cancellationToken).ConfigureAwait(false);
		await shell.FlushAsync(cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Reads what the router prints after <c>/quit</c> until it closes the channel, for a few seconds at most, so that the login is over on the router before the next one starts.</summary>
	private static async Task DrainAsync(ShellStream shell, CancellationToken cancellationToken)
	{
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		limit.CancelAfter(_closeLimit);
		byte[] buffer = new byte[1024];
		try
		{
			int read;
			do
			{
				read = await shell.ReadAsync(buffer.AsMemory(), limit.Token).AsTask().WaitAsync(limit.Token).ConfigureAwait(false);
			}
			while (read > 0);
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			// The router kept the channel open: the login is over for the purpose of this lab, and the disposal of the stream ends it.
		}
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The client owns the connection info and the authentication methods, and the caller disposes the client.")]
	private static SshClient CreateClient(string host, int port, string user, string password, TimeSpan timeout)
	{
		KeyboardInteractiveAuthenticationMethod keyboard = new(user);
		keyboard.AuthenticationPrompt += (_, e) =>
		{
			foreach (AuthenticationPrompt prompt in e.Prompts)
			{
				prompt.Response = password;
			}
		};

		ConnectionInfo info = new(host, port, user, new PasswordAuthenticationMethod(user, password), keyboard) { Timeout = timeout };
		SshClient client = new(info);

		// The lab generates the host key per deployment, so any key is accepted, as in every client of the live tier.
		client.HostKeyReceived += static (_, e) => e.CanTrust = true;
		return client;
	}
}
