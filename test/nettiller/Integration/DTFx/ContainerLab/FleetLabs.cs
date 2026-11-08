// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

namespace GoldBull.Integration.NetTiller.ContainerLab;

/// <summary>
/// The helpers the fleet lab tests share (<see cref="FleetContainerLabTests"/> and <see cref="FleetPinsContainerLabTests"/>): shell scripts run inside a node, the files a test seeds, reads and mutates, the
/// closed-port target, the SSH host key rotation and the host that carries a <c>linux</c> running-configuration command.
/// </summary>
/// <remarks>
/// <para>
/// Every script goes through <c>sh -c "..."</c>: containerlab splits the exec command line before the shell sees it, so a script contains no double quote, no backslash and no <c>$(...)</c> (single quotes are fine).
/// </para>
/// <para>
/// A fleet lab is shared by the tests of its class and a test can run in any order, so each test owns its own files (a marker, a running-configuration file) and asserts what it needs about them before it acts, instead
/// of cleaning up after anyone.
/// </para>
/// </remarks>
internal static class FleetLabs
{
	/// <summary>The directory of the SSH host keys the OpenSSH server image serves (its <c>sshd</c> is started with one <c>-h</c> per key file in it).</summary>
	public const string HOST_KEY_DIRECTORY = "/config/ssh_host_keys";

	/// <summary>The activity every command batch of a fleet run goes through; each attempt of a device (the first and every retry) schedules it once.</summary>
	public const string SEND_BATCH_ACTIVITY = "NetTiller/Command/SendBatch";

	private static readonly TimeSpan _servedKeyTimeout = TimeSpan.FromSeconds(60);

	/// <summary>Counts, over an orchestration and all its children, the command attempts the activities were scheduled for and the durable timers (a retry waits on one).</summary>
	/// <param name="host">The worker host.</param>
	/// <param name="instanceId">The id of the root instance.</param>
	/// <returns>The number of <see cref="SEND_BATCH_ACTIVITY"/> activities scheduled and the number of timers created in the whole tree.</returns>
	public static async Task<(int Attempts, int Timers)> CountAttemptsAndTimersAsync(NetTillerWorkerHost host, string instanceId)
	{
		ArgumentNullException.ThrowIfNull(host);

		IReadOnlyList<(OrchestrationState State, ClabHistory History)> tree = await host.GetTreeAsync(instanceId).ConfigureAwait(false);
		return (tree.Sum(static node => node.History.Scheduled(SEND_BATCH_ACTIVITY)), tree.Sum(static node => node.History.Count(ClabHistory.TIMER_CREATED)));
	}

	/// <summary>Starts a worker host with one default credential domain and the <c>linux</c> driver's running-configuration command.</summary>
	/// <param name="options">The Core options of the domain.</param>
	/// <param name="linuxRunningConfigCommand">The command the <c>linux</c> driver runs to read the configuration; <see langword="null"/> for none.</param>
	/// <param name="cancellationToken">A token that abandons the start.</param>
	/// <returns>The running host; the caller disposes it.</returns>
	public static Task<NetTillerWorkerHost> StartHostAsync(NetTillerOptions options, string? linuxRunningConfigCommand, CancellationToken cancellationToken) =>
		NetTillerWorkerHost.StartAsync([NetTillerDomain.Default(options)], extraOrchestrations: null, linuxRunningConfigCommand, cancellationToken);

	/// <summary>Runs a shell script inside a node with <c>sh -c</c>.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="node">The node name.</param>
	/// <param name="script">The script: no double quote, no backslash.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>The exec result, whatever its exit code.</returns>
	/// <exception cref="ArgumentException">The script holds a character containerlab's command splitting would change.</exception>
	public static Task<ContainerLabExecResult> ShellAsync(DeployedContainerLab lab, string node, string script, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(lab);
		ArgumentException.ThrowIfNullOrWhiteSpace(node);
		ArgumentException.ThrowIfNullOrWhiteSpace(script);
		if (script.Contains('"', StringComparison.Ordinal) || script.Contains('\\', StringComparison.Ordinal))
		{
			throw new ArgumentException("A script run with sh -c must contain neither a double quote nor a backslash: containerlab splits the exec command line before the shell sees it.", nameof(script));
		}

		return lab.ExecAsync(node, $"sh -c \"{script}\"", cancellationToken);
	}

	/// <summary>Runs a shell script inside a node and fails the test when it does not exit with 0.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="node">The node name.</param>
	/// <param name="script">The script (see <see cref="ShellAsync"/>).</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>The exec result.</returns>
	public static async Task<ContainerLabExecResult> ShellOrFailAsync(DeployedContainerLab lab, string node, string script, CancellationToken cancellationToken)
	{
		ContainerLabExecResult result = await ShellAsync(lab, node, script, cancellationToken).ConfigureAwait(false);
		if (result.ExitCode != 0)
		{
			Assert.Fail($"`{script}` inside {node} exited with {result.ExitCode}: {result.Stdout}{result.Stderr}");
		}

		return result;
	}

	/// <summary>Writes a two-line running configuration into a node: its host name and a revision number.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="node">The node name.</param>
	/// <param name="path">The file.</param>
	/// <param name="revision">The revision; a different one is a different configuration.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>A task that completes when the file is written.</returns>
	public static async Task SeedConfigAsync(DeployedContainerLab lab, string node, string path, int revision, CancellationToken cancellationToken) =>
		_ = await ShellOrFailAsync(lab, node, string.Create(CultureInfo.InvariantCulture, $"echo hostname {node} > {path} && echo revision {revision} >> {path}"), cancellationToken).ConfigureAwait(false);

	/// <summary>Reads a file of a node.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="node">The node name.</param>
	/// <param name="path">The file.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>The trimmed content; the test fails when the file cannot be read.</returns>
	public static async Task<string> ReadFileAsync(DeployedContainerLab lab, string node, string path, CancellationToken cancellationToken)
	{
		ContainerLabExecResult result = await lab.ExecAsync(node, $"cat {path}", cancellationToken).ConfigureAwait(false);
		if (result.ExitCode != 0)
		{
			Assert.Fail($"`cat {path}` inside {node} exited with {result.ExitCode}: {result.Stdout}{result.Stderr}");
		}

		return result.Stdout.Trim();
	}

	/// <summary>Tells whether a path exists inside a node (a file or a directory).</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="node">The node name.</param>
	/// <param name="path">The path.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns><see langword="true"/> when <c>test -e</c> succeeds.</returns>
	public static async Task<bool> ExistsAsync(DeployedContainerLab lab, string node, string path, CancellationToken cancellationToken)
	{
		ContainerLabExecResult result = await lab.ExecAsync(node, $"test -e {path}", cancellationToken).ConfigureAwait(false);
		return result.ExitCode == 0;
	}

	/// <summary>Tells whether a path is a directory inside a node.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="node">The node name.</param>
	/// <param name="path">The path.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns><see langword="true"/> when <c>test -d</c> succeeds.</returns>
	public static async Task<bool> IsDirectoryAsync(DeployedContainerLab lab, string node, string path, CancellationToken cancellationToken)
	{
		ContainerLabExecResult result = await lab.ExecAsync(node, $"test -d {path}", cancellationToken).ConfigureAwait(false);
		return result.ExitCode == 0;
	}

	/// <summary>
	/// Builds a target on the lab's host whose port nothing listens on: the port is one of the loopback ports that the test process holds without listening, so a connection to it is refused at once. It is the "device that is down" of a fleet.
	/// </summary>
	/// <param name="lab">The deployed lab; its host is taken from the <c>n1</c> endpoint.</param>
	/// <param name="name">The target name.</param>
	/// <returns>The target, of the <c>linux</c> type.</returns>
	public static DeviceTargetV2 ClosedPortTarget(DeployedContainerLab lab, string name)
	{
		ArgumentNullException.ThrowIfNull(lab);

		ContainerLabNodeEndpoint endpoint = lab.GetNodeEndpoint("n1", ClabLabs.OPEN_SSH_PORT);
		return new DeviceTargetV2(name, endpoint.Host, ClosedPorts.Reserve(), "linux");
	}

	/// <summary>
	/// Replaces the SSH host keys of an OpenSSH node and makes its <c>sshd</c> serve them: removes every key file of the image's key directory, generates new ed25519, RSA and ECDSA keys there (the image starts
	/// <c>sshd</c> with one <c>-h</c> per file in it; <c>ssh-keygen -A</c> would write <c>/etc/ssh</c>, which this <c>sshd</c> does not serve), gives them to the user <c>sshd</c> runs as and sends it <c>SIGHUP</c>.
	/// </summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="node">The node name.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>A task that completes when the signal is sent; <c>sshd</c> re-executes itself, so use <see cref="WaitForServedFingerprintAsync"/> before connecting.</returns>
	public static async Task RotateHostKeysAsync(DeployedContainerLab lab, string node, CancellationToken cancellationToken)
	{
		string script = $"cd {HOST_KEY_DIRECTORY} && rm -f ssh_host_* && ssh-keygen -q -t ed25519 -N '' -f ssh_host_ed25519_key && ssh-keygen -q -t rsa -b 2048 -N '' -f ssh_host_rsa_key && ssh-keygen -q -t ecdsa -N '' -f ssh_host_ecdsa_key && chown nt:users ssh_host_* && cat /config/sshd.pid | xargs kill -HUP";
		_ = await ShellOrFailAsync(lab, node, script, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Waits until the <c>sshd</c> of a node SERVES a host key: <c>ssh-keyscan</c> inside the node reads the key from the listening port, so this is true only once the re-executed <c>sshd</c> accepts connections
	/// again with the new key. It is the event a test waits for after <see cref="RotateHostKeysAsync"/>, instead of a sleep.
	/// </summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="node">The node name.</param>
	/// <param name="fingerprint">The fingerprint (<c>SHA256:...</c>) the port must present.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>The matching <c>ssh-keygen</c> output.</returns>
	public static Task<string> WaitForServedFingerprintAsync(DeployedContainerLab lab, string node, string fingerprint, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(lab);
		ArgumentException.ThrowIfNullOrWhiteSpace(fingerprint);

		return ClabLabs.PollOutputAsync(
			async token =>
			{
				ContainerLabExecResult result = await ShellAsync(lab, node, $"ssh-keyscan -t ed25519 -p {ClabLabs.OPEN_SSH_PORT} 127.0.0.1 2>/dev/null | ssh-keygen -lf -", token).ConfigureAwait(false);
				return result.Stdout + result.Stderr;
			},
			Regex.Escape(fingerprint),
			_servedKeyTimeout,
			TimeSpan.FromMilliseconds(250),
			$"the key sshd serves on {node}",
			cancellationToken);
	}
}
