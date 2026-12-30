// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Berth.Containers;

using IContainer = GoldBull.Berth.Containers.IContainer;

namespace GoldBull.NetTiller.TestKit.Fixtures;

/// <summary>
/// A throwaway OpenSSH container that a test class may reconfigure: its <c>sshd</c> configuration, host keys, account password, authorized keys and processes. It is the Docker-backed half of the "lab" rows
/// (authentication matrix, host-key rotation, server limits and stalls); the pure half is <see cref="SshLabScripts"/>.
/// </summary>
/// <remarks>
/// <para>
/// The container is the one of a <see cref="SshTargetFixture"/> of its own, never the one the other Docker classes of the assembly share: a reload of <c>sshd</c>, a rotated host key or a stopped session would
/// break the tests that run against the shared server in parallel (the jump host bastion is a container of its own for the same reason). The original state is saved once, when the lab is created, and
/// <see cref="RestoreAsync"/> puts all of it back, so a test that fails halfway cannot poison the next one: every test that changes the server restores it in a <see langword="finally"/> block.
/// </para>
/// <para>
/// Every change is made by a command in the container, and every wait ends on an observable fact and not on a pause: a reload is over when <c>sshd</c> has logged that it listens again, a rotated key when
/// the key the port serves is the new one, a restore when a password login to the restored server works. The one failed reload that would poison everything, a configuration that <c>sshd</c> refuses, is
/// caught before the signal is sent (<c>sshd -t</c>), because a listener that fails to restart stays dead.
/// </para>
/// <para>
/// <c>PerSourcePenalties no</c> is part of every configuration the lab applies: OpenSSH 10.3 penalizes a source address for failed logins, and the matrices here fail on purpose, several times, from one address.
/// </para>
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects the fixture that returns it into the constructor of public test classes, which forces its types to be public.")]
public sealed class SshLab
{
	private static readonly TimeSpan _waitTimeout = TimeSpan.FromSeconds(30);

	private static readonly TimeSpan _pollInterval = TimeSpan.FromMilliseconds(100);

	private static readonly TimeSpan _restoreTimeout = TimeSpan.FromSeconds(90);

	private readonly IContainer _container;

	private string? _originalFingerprint;

	private int _keyCounter;

	private int _syncCounter;

	internal SshLab(SshTarget target, IContainer container)
	{
		Target = target;
		_container = container;
	}

	/// <summary>Gets the server as the tests reach it: the published port, the account, the password and the pinned host key the container started with.</summary>
	public SshTarget Target { get; }

	/// <summary>Gets the Testcontainers container.</summary>
	public IContainer Container => _container;

	/// <summary>Saves the original state of the server, so <see cref="RestoreAsync"/> can put it back. Called once, by the fixture.</summary>
	/// <param name="cancellationToken">A token that abandons the work.</param>
	/// <returns>A task that completes when the state is saved.</returns>
	internal async Task SnapshotAsync(CancellationToken cancellationToken)
	{
		_ = await ExecAsync(
			$"mkdir -p {SshLabScripts.LAB_DIRECTORY}/hostkeys && cp {SshLabScripts.CONFIG_FILE} {SshLabScripts.LAB_DIRECTORY}/sshd_config && cp {SshLabScripts.SHADOW_FILE} {SshLabScripts.LAB_DIRECTORY}/shadow "
			+ $"&& cp -p {SshLabScripts.HOST_KEY_DIRECTORY}/ssh_host_* {SshLabScripts.LAB_DIRECTORY}/hostkeys/ "
			+ $"&& if [ -f {SshLabScripts.AUTHORIZED_KEYS} ]; then cp {SshLabScripts.AUTHORIZED_KEYS} {SshLabScripts.LAB_DIRECTORY}/authorized_keys; else rm -f {SshLabScripts.LAB_DIRECTORY}/authorized_keys; fi",
			cancellationToken);
		_originalFingerprint = await ReadHostKeyFingerprintAsync("ecdsa", cancellationToken);
	}

	/// <summary>Runs a shell script in the container as root and requires it to succeed.</summary>
	/// <param name="script">The script, run with <c>sh -c</c>.</param>
	/// <param name="cancellationToken">A token that abandons the command.</param>
	/// <returns>Its standard output, without the trailing line break.</returns>
	/// <exception cref="InvalidOperationException">The script exited with a non-zero code (the message carries its standard error).</exception>
	public async Task<string> ExecAsync(string script, CancellationToken cancellationToken = default)
	{
		ExecResult result = await TryExecAsync(script, cancellationToken);
		return result.ExitCode == 0
			? result.Stdout.TrimEnd('\r', '\n')
			: throw new InvalidOperationException($"A command in the lab container failed with exit code {result.ExitCode}: {result.Stderr.Trim()}");
	}

	/// <summary>Runs a shell script in the container as root and returns whatever it did.</summary>
	/// <param name="script">The script, run with <c>sh -c</c>.</param>
	/// <param name="cancellationToken">A token that abandons the command.</param>
	/// <returns>The exit code and the output.</returns>
	public async Task<ExecResult> TryExecAsync(string script, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(script);

		return await _container.ExecAsync(["sh", "-c", script], cancellationToken);
	}

	/// <summary>
	/// Replaces the <c>sshd</c> configuration with the original plus the given directives (and <c>PerSourcePenalties no</c>), checks it with <c>sshd -t</c>, and reloads <c>sshd</c>.
	/// </summary>
	/// <param name="directives">The directives, each one line such as <c>PasswordAuthentication no</c>.</param>
	/// <param name="cancellationToken">A token that abandons the work.</param>
	/// <returns>A task that completes when <c>sshd</c> listens again with the new configuration.</returns>
	public async Task ApplySshdConfigAsync(IEnumerable<string> directives, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(directives);

		string original = await ExecAsync($"cat {SshLabScripts.LAB_DIRECTORY}/sshd_config", cancellationToken);
		string composed = SshLabScripts.ComposeSshdConfig(original, ["PerSourcePenalties no", .. directives]);

		// Written to a side file first and checked there: sshd that cannot parse its configuration does not come back after a SIGHUP, and the next test would find a dead server.
		_ = await ExecAsync($"printf '%s' {SshLabScripts.Quote(composed)} > {SshLabScripts.LAB_DIRECTORY}/sshd_config.next", cancellationToken);
		ExecResult check = await TryExecAsync($"sshd.pam -t -f {SshLabScripts.LAB_DIRECTORY}/sshd_config.next", cancellationToken);
		if (check.ExitCode != 0)
		{
			throw new InvalidOperationException($"sshd refuses the configuration the test wanted to apply: {check.Stderr.Trim()}");
		}

		_ = await ExecAsync($"cat {SshLabScripts.LAB_DIRECTORY}/sshd_config.next > {SshLabScripts.CONFIG_FILE}", cancellationToken);
		await ReloadAsync(cancellationToken);
	}

	/// <summary>Sends <c>SIGHUP</c> to the <c>sshd</c> listener and waits until it has logged that it listens again and serves a host key.</summary>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when <c>sshd</c> is back.</returns>
	public async Task ReloadAsync(CancellationToken cancellationToken = default)
	{
		int before = await CountLogAsync(SshLabScripts.LISTENING_PATTERN, cancellationToken);
		_ = await ExecAsync($"kill -HUP \"$(cat {SshLabScripts.PID_FILE})\"", cancellationToken);
		await UntilAsync(async () => await CountLogAsync(SshLabScripts.LISTENING_PATTERN, cancellationToken) > before, "sshd to listen again after SIGHUP", cancellationToken);

		// The listening line is logged before the first connection is possible, and the scan is the proof that one is.
		await UntilAsync(async () => (await ReadServedFingerprintAsync(cancellationToken)) is not null, "sshd to serve a host key", cancellationToken);
	}

	/// <summary>
	/// Puts the whole state saved by <see cref="SnapshotAsync"/> back (configuration, password, host keys, authorized keys), reloads <c>sshd</c>, and waits until the original host key is served again
	/// and a password login with the original password works. Bounded; it is meant for a <see langword="finally"/> block.
	/// </summary>
	/// <param name="cancellationToken">A token that abandons the restore; the restore also bounds itself.</param>
	/// <returns>A task that completes when the server is as it was.</returns>
	public async Task RestoreAsync(CancellationToken cancellationToken = default)
	{
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		limit.CancelAfter(_restoreTimeout);
		CancellationToken token = limit.Token;

		// Anything a test left stopped must run again before it can be told to go away; a stopped sshd child never exits.
		_ = await TryExecAsync("for p in $(pgrep -f '^sshd-session\\.pam: ' ); do kill -CONT \"$p\"; done; true", token);
		_ = await TryExecAsync(SshLabScripts.ReleasePreAuthConnectionsScript(), token);

		_ = await ExecAsync(
			$"cat {SshLabScripts.LAB_DIRECTORY}/sshd_config > {SshLabScripts.CONFIG_FILE} && cat {SshLabScripts.LAB_DIRECTORY}/shadow > {SshLabScripts.SHADOW_FILE} "
			+ $"&& rm -f {SshLabScripts.HOST_KEY_DIRECTORY}/ssh_host_* && cp -p {SshLabScripts.LAB_DIRECTORY}/hostkeys/ssh_host_* {SshLabScripts.HOST_KEY_DIRECTORY}/ "
			+ $"&& if [ -f {SshLabScripts.LAB_DIRECTORY}/authorized_keys ]; then cat {SshLabScripts.LAB_DIRECTORY}/authorized_keys > {SshLabScripts.AUTHORIZED_KEYS}; else rm -f {SshLabScripts.AUTHORIZED_KEYS}; fi",
			token);
		await ReloadAsync(token);
		await WaitForServedFingerprintAsync(_originalFingerprint ?? throw new InvalidOperationException("The lab was not snapshotted."), token);
		await UntilAsync(() => PasswordLoginWorksAsync(Target.Password, token), "a password login with the original password after the restore", token);
	}

	/// <summary>Reads the SHA-256 fingerprint of a host key from the key file on disk.</summary>
	/// <param name="type">The key type: <c>ed25519</c>, <c>rsa</c> or <c>ecdsa</c>.</param>
	/// <param name="cancellationToken">A token that abandons the command.</param>
	/// <returns>The 43-character fingerprint.</returns>
	public async Task<string> ReadHostKeyFingerprintAsync(string type, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(type);

		string output = await ExecAsync($"ssh-keygen -lf {SshLabScripts.HOST_KEY_DIRECTORY}/ssh_host_{type}_key.pub", cancellationToken);
		return SshLabScripts.ParseFingerprint(output) ?? throw new InvalidOperationException($"ssh-keygen printed no SHA256 fingerprint for the {type} host key: {output}");
	}

	/// <summary>Reads the ECDSA fingerprint the listening port serves right now (<c>ssh-keyscan</c> inside the container), the one an SSH client is shown first.</summary>
	/// <param name="cancellationToken">A token that abandons the command.</param>
	/// <returns>The fingerprint, or <see langword="null"/> when the port serves no key (yet).</returns>
	public async Task<string?> ReadServedFingerprintAsync(CancellationToken cancellationToken = default)
	{
		ExecResult scan = await TryExecAsync($"ssh-keyscan -t ecdsa -p {SshLabScripts.SSH_PORT.ToString(CultureInfo.InvariantCulture)} 127.0.0.1 2>/dev/null | ssh-keygen -lf -", cancellationToken);
		return scan.ExitCode == 0 ? SshLabScripts.ParseFingerprint(scan.Stdout) : null;
	}

	/// <summary>Waits until the listening port serves the given ECDSA host key.</summary>
	/// <param name="fingerprint">The expected fingerprint.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the port serves the key.</returns>
	public Task WaitForServedFingerprintAsync(string fingerprint, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(fingerprint);

		return UntilAsync(async () => string.Equals(await ReadServedFingerprintAsync(cancellationToken), fingerprint, StringComparison.Ordinal), $"sshd to serve the host key SHA256:{fingerprint}", cancellationToken);
	}

	/// <summary>Replaces the host keys of the given types with new ones, reloads <c>sshd</c>, and waits until the port serves the new ECDSA key (when it was among them).</summary>
	/// <param name="types">The types to replace; <see langword="null"/> for all three the image has (ed25519, rsa, ecdsa).</param>
	/// <param name="cancellationToken">A token that abandons the work.</param>
	/// <returns>A task that completes when the new keys are served.</returns>
	public async Task RotateHostKeysAsync(IReadOnlyCollection<string>? types = null, CancellationToken cancellationToken = default)
	{
		string[] chosen = types is null ? SshLabScripts.HostKeyTypes : [.. types];
		_ = await ExecAsync(SshLabScripts.RotateHostKeysScript(chosen), cancellationToken);
		await ReloadAsync(cancellationToken);
		if (chosen.Contains("ecdsa", StringComparer.Ordinal))
		{
			await WaitForServedFingerprintAsync(await ReadHostKeyFingerprintAsync("ecdsa", cancellationToken), cancellationToken);
		}
	}

	/// <summary>Sets the password of the account (<c>chpasswd</c>).</summary>
	/// <param name="password">The new password.</param>
	/// <param name="cancellationToken">A token that abandons the command.</param>
	/// <returns>A task that completes when the password is changed.</returns>
	public async Task SetPasswordAsync(string password, CancellationToken cancellationToken = default) =>
		_ = await ExecAsync(SshLabScripts.SetPasswordScript(password), cancellationToken);

	/// <summary>Expires the password of the account: <c>sshd</c> then demands a password change at the next login.</summary>
	/// <param name="cancellationToken">A token that abandons the command.</param>
	/// <returns>A task that completes when the password is expired.</returns>
	public async Task ExpirePasswordAsync(CancellationToken cancellationToken = default)
	{
		string shadow = await ExecAsync($"cat {SshLabScripts.SHADOW_FILE}", cancellationToken);
		string expired = SshLabScripts.ExpireShadowEntry(shadow + "\n", SshLabScripts.USER);

		// "cat >" keeps the owner and mode of /etc/shadow, which sshd (not root) must still be able to read.
		_ = await ExecAsync($"printf '%s' {SshLabScripts.Quote(expired)} > {SshLabScripts.LAB_DIRECTORY}/shadow.next && cat {SshLabScripts.LAB_DIRECTORY}/shadow.next > {SshLabScripts.SHADOW_FILE}", cancellationToken);
	}

	/// <summary>Reads the line of the account in <c>/etc/shadow</c>.</summary>
	/// <param name="cancellationToken">A token that abandons the command.</param>
	/// <returns>The line; it holds the password hash, so a test compares it and never prints it.</returns>
	public Task<string> ReadShadowEntryAsync(CancellationToken cancellationToken = default) =>
		ExecAsync($"grep '^{SshLabScripts.USER}:' {SshLabScripts.SHADOW_FILE}", cancellationToken);

	/// <summary>Generates a client key pair in the container, authorizes its public half for the account, and returns the private half.</summary>
	/// <param name="type">The key type: <c>ed25519</c>, <c>ecdsa</c> or <c>rsa</c>.</param>
	/// <param name="passphrase">The passphrase that protects the private key, or <see langword="null"/> for none.</param>
	/// <param name="pem">Whether the private key uses the traditional PEM format (needed for a passphrase-protected RSA key to be read by older tools) and not the OpenSSH format.</param>
	/// <param name="cancellationToken">A token that abandons the command.</param>
	/// <returns>The key.</returns>
	public async Task<LabKey> GenerateClientKeyAsync(string type, string? passphrase = null, bool pem = false, CancellationToken cancellationToken = default)
	{
		string name = $"{type}-{Interlocked.Increment(ref _keyCounter).ToString(CultureInfo.InvariantCulture)}";
		string output = await ExecAsync(SshLabScripts.GenerateClientKeyScript(type, passphrase, pem, name), cancellationToken);
		(string privateKey, string publicKey, string fingerprint) = SshLabScripts.ParseGeneratedKey(output);
		return new LabKey(privateKey, publicKey, fingerprint);
	}

	/// <summary>Counts the lines of the <c>sshd</c> log that match an extended regular expression.</summary>
	/// <param name="pattern">The pattern, as <c>grep -E</c> reads it.</param>
	/// <param name="cancellationToken">A token that abandons the command.</param>
	/// <returns>The number of matching lines. The log is written by <c>s6-log</c> a moment after <c>sshd</c> prints, so a count right after an event can lag: wait for it with <see cref="WaitForLogCountAsync"/>.</returns>
	public async Task<int> CountLogAsync(string pattern, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(pattern);

		ExecResult result = await TryExecAsync($"grep -c -E {SshLabScripts.Quote(pattern)} {SshLabScripts.LOG_FILE}", cancellationToken);

		// grep exits 1 when nothing matches (and still prints 0); anything above 1 is a real error.
		return result.ExitCode <= 1 && int.TryParse(result.Stdout.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int count)
			? count
			: throw new InvalidOperationException($"Counting the sshd log failed with exit code {result.ExitCode}: {result.Stderr.Trim()}");
	}

	/// <summary>Waits until the log holds at least the given number of matching lines.</summary>
	/// <param name="pattern">The pattern, as <c>grep -E</c> reads it.</param>
	/// <param name="atLeast">The count to wait for.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>The count when the wait ended.</returns>
	public async Task<int> WaitForLogCountAsync(string pattern, int atLeast, CancellationToken cancellationToken = default)
	{
		int last = 0;
		await UntilAsync(
			async () =>
			{
				last = await CountLogAsync(pattern, cancellationToken);
				return last >= atLeast;
			},
			$"the sshd log to hold {atLeast.ToString(CultureInfo.InvariantCulture)} line(s) matching '{pattern}'",
			cancellationToken);
		return last;
	}

	/// <summary>
	/// Makes the sshd log catch up with everything that happened before this call. <c>sshd</c> writes its log through <c>s6-log</c>, a moment after the event; the log is a single ordered stream, so a line that
	/// is certainly written after the events of interest, once it is there, proves that every earlier line is there too. The line is made by a raw connection from inside the container that binds a source port
	/// of its own and closes at once, which works whatever authentication the configuration allows (a login would not).
	/// </summary>
	/// <remarks>
	/// The ports of these connections lie in the range the kernel also hands out by itself, so an earlier connection can have had the one that comes next. The log then names it already, and that old line would
	/// end the wait before anything of this call is in the log; and for a while after a connection that was made inside the container the port cannot be bound, so no connection is made at all. Such a port is
	/// passed over.
	/// </remarks>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the log holds the marker, and so everything before it.</returns>
	public Task SyncLogAsync(CancellationToken cancellationToken = default) =>
		UntilAsync(
			async () =>
			{
				string port = (41000 + (Interlocked.Increment(ref _syncCounter) % 20000)).ToString(CultureInfo.InvariantCulture);
				string marker = $" port {port}( |$)";
				if (await CountLogAsync(marker, cancellationToken) > 0
					|| (await TryExecAsync($"nc -w 3 -p {port} 127.0.0.1 {SshLabScripts.SSH_PORT.ToString(CultureInfo.InvariantCulture)} < /dev/null", cancellationToken)).ExitCode != 0)
				{
					return false;
				}

				_ = await WaitForLogCountAsync(marker, 1, cancellationToken);
				return true;
			},
			"a marker connection from a source port that no earlier connection had",
			cancellationToken);

	/// <summary>
	/// Opens one connection to <c>sshd</c> from inside the container that never speaks, and waits until the listener counts it, and only it, as a connection that has not authenticated yet. While it is held, a server
	/// with <c>MaxStartups 1:100:1</c> drops every other new connection. <see cref="ReleasePreAuthConnectionsAsync"/> ends it (and so does <see cref="RestoreAsync"/>).
	/// </summary>
	/// <remarks>
	/// The listener may still count a connection that ended a moment ago (the key scan of the last reload, the login of the last restore). The method waits for the count to reach zero before it starts the
	/// connection and then for it to reach exactly one, so the count that ends the wait is the held connection and not such a leftover that would leave the place free a moment later.
	/// </remarks>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the listener counts the held connection.</returns>
	public async Task HoldPreAuthConnectionAsync(CancellationToken cancellationToken = default)
	{
		await WaitForNoPendingStartupsAsync(cancellationToken);
		_ = await ExecAsync(SshLabScripts.HoldPreAuthConnectionScript(), cancellationToken);
		await UntilAsync(async () => await CountPendingStartupsAsync(cancellationToken) == 1, "the listener to count the held connection", cancellationToken);
	}

	/// <summary>Ends the connections <see cref="HoldPreAuthConnectionAsync"/> holds and waits until the listener counts none.</summary>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when no connection is pending.</returns>
	public async Task ReleasePreAuthConnectionsAsync(CancellationToken cancellationToken = default)
	{
		_ = await TryExecAsync(SshLabScripts.ReleasePreAuthConnectionsScript(), cancellationToken);
		await WaitForNoPendingStartupsAsync(cancellationToken);
	}

	/// <summary>Waits until the listener counts no connection in the login phase.</summary>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when no connection is pending.</returns>
	public Task WaitForNoPendingStartupsAsync(CancellationToken cancellationToken = default) =>
		UntilAsync(async () => await CountPendingStartupsAsync(cancellationToken) == 0, "the listener to count no pending connection", cancellationToken);

	/// <summary>Reads how many connections the listener counts as not authenticated yet (the number in its process title, which is what <c>MaxStartups</c> limits).</summary>
	/// <param name="cancellationToken">A token that abandons the command.</param>
	/// <returns>The count; <c>-1</c> when the title carries none (for example while the listener restarts).</returns>
	public async Task<int> CountPendingStartupsAsync(CancellationToken cancellationToken = default)
	{
		ExecResult result = await TryExecAsync(SshLabScripts.ReadListenerTitleScript(), cancellationToken);
		return result.ExitCode == 0 && SshLabScripts.ParsePendingStartups(result.Stdout) is { } pending ? pending : -1;
	}

	/// <summary>Reads the last lines of the <c>sshd</c> log, for the message of a failed assertion.</summary>
	/// <param name="lines">How many lines.</param>
	/// <param name="cancellationToken">A token that abandons the command.</param>
	/// <returns>The lines.</returns>
	public Task<string> ReadLogTailAsync(int lines, CancellationToken cancellationToken = default) =>
		ExecAsync($"tail -n {lines.ToString(CultureInfo.InvariantCulture)} {SshLabScripts.LOG_FILE}", cancellationToken);

	/// <summary>Finds the processes that serve connections: the monitor (<c>sshd-session: nt [priv]</c>) and the process that owns the network socket (<c>sshd-session: nt@pts/0</c>) of every connection.</summary>
	/// <param name="cancellationToken">A token that abandons the command.</param>
	/// <returns>The process ids; empty when no connection is established.</returns>
	public async Task<IReadOnlyList<int>> FindSessionProcessesAsync(CancellationToken cancellationToken = default)
	{
		// Anchored: an unanchored pattern would also match the "sh -c" that runs this very command.
		ExecResult result = await TryExecAsync("pgrep -f '^sshd-session\\.pam: nt'", cancellationToken);
		return result.ExitCode == 0
			? [.. result.Stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(static id => int.Parse(id, NumberStyles.None, CultureInfo.InvariantCulture))]
			: [];
	}

	/// <summary>Sends a signal to processes of the container.</summary>
	/// <param name="signal">The signal name without <c>SIG</c>, such as <c>STOP</c> or <c>CONT</c>.</param>
	/// <param name="processes">The process ids.</param>
	/// <param name="cancellationToken">A token that abandons the command.</param>
	/// <returns>A task that completes when the signals are sent.</returns>
	public async Task SignalAsync(string signal, IEnumerable<int> processes, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(signal);
		ArgumentNullException.ThrowIfNull(processes);

		if (signal.Any(static c => !char.IsAsciiLetterUpper(c)))
		{
			throw new ArgumentException("A signal name is upper-case letters.", nameof(signal));
		}

		string ids = string.Join(' ', processes.Select(static id => id.ToString(CultureInfo.InvariantCulture)));
		if (ids.Length > 0)
		{
			_ = await ExecAsync($"kill -{signal} {ids}", cancellationToken);
		}
	}

	/// <summary>
	/// Opens a password login to the server from inside the container with the stock <c>ssh</c> client (the password is handed over by <c>SSH_ASKPASS</c>), as a check that is independent of NetTiller.
	/// </summary>
	/// <param name="password">The password to try.</param>
	/// <param name="cancellationToken">A token that abandons the command.</param>
	/// <returns><see langword="true"/> when the login worked.</returns>
	public async Task<bool> PasswordLoginWorksAsync(string password, CancellationToken cancellationToken = default)
	{
		string askpass = $"{SshLabScripts.LAB_DIRECTORY}/askpass.sh";
		ExecResult result = await TryExecAsync(
			$"printf '#!/bin/sh\\necho \"$NT_LAB_PASSWORD\"\\n' > {askpass} && chmod 700 {askpass} && NT_LAB_PASSWORD={SshLabScripts.Quote(password)} SSH_ASKPASS={askpass} SSH_ASKPASS_REQUIRE=force DISPLAY=none "
			+ $"ssh -o StrictHostKeyChecking=no -o UserKnownHostsFile=/dev/null -o PreferredAuthentications=password -o PubkeyAuthentication=no -o NumberOfPasswordPrompts=1 -o ConnectTimeout=5 -p {SshLabScripts.SSH_PORT.ToString(CultureInfo.InvariantCulture)} {SshLabScripts.USER}@127.0.0.1 true",
			cancellationToken);
		return result.ExitCode == 0;
	}

	/// <summary>Polls until a condition holds, at most 30 seconds; the wait ends the moment the condition does.</summary>
	/// <param name="condition">The condition.</param>
	/// <param name="what">What is waited for, for the failure message.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the condition holds.</returns>
	/// <exception cref="TimeoutException">The condition did not hold in time.</exception>
	private static async Task UntilAsync(Func<Task<bool>> condition, string what, CancellationToken cancellationToken)
	{
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		limit.CancelAfter(_waitTimeout);
		try
		{
			while (!await condition())
			{
				await Task.Delay(_pollInterval, limit.Token);
			}
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			throw new TimeoutException($"Timed out after {_waitTimeout.TotalSeconds.ToString("0", CultureInfo.InvariantCulture)} s waiting for {what}.");
		}
	}
}

/// <summary>
/// A client key pair that <see cref="SshLab"/> generated and authorized for the account.
/// </summary>
/// <param name="PrivateKey">The private key text, as <c>ssh-keygen</c> wrote it (PEM, or the OpenSSH format).</param>
/// <param name="PublicKey">The public key line that was added to <c>authorized_keys</c>.</param>
/// <param name="Fingerprint">The SHA-256 fingerprint of the key.</param>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "Part of the public surface of the lab fixture that xunit injects into public test classes.")]
public sealed record LabKey(string PrivateKey, string PublicKey, string Fingerprint)
{
	/// <summary>Protects an unencrypted RSA or ECDSA PEM key with a passphrase, as encrypted PKCS#8 (AES-256-CBC, PBKDF2 with HMAC-SHA-256): the protected form the SSH client of NetTiller reads.</summary>
	/// <param name="passphrase">The passphrase.</param>
	/// <returns>The same key pair with a protected private key.</returns>
	public LabKey Protect(string passphrase)
	{
		PbeParameters protection = new(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, iterationCount: 10_000);
		if (PrivateKey.Contains("BEGIN RSA PRIVATE KEY", StringComparison.Ordinal))
		{
			using RSA rsa = RSA.Create();
			rsa.ImportFromPem(PrivateKey);
			return this with { PrivateKey = rsa.ExportEncryptedPkcs8PrivateKeyPem(passphrase, protection) };
		}

		using ECDsa ecdsa = ECDsa.Create();
		ecdsa.ImportFromPem(PrivateKey);
		return this with { PrivateKey = ecdsa.ExportEncryptedPkcs8PrivateKeyPem(passphrase, protection) };
	}
}
