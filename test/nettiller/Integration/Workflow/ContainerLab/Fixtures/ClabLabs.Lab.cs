// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

/// <content>Operations on a DEPLOYED lab: readiness waits, links, interfaces and host key fingerprints.</content>
internal static partial class ClabLabs
{
	/// <summary>The flag list (<c>&lt;...&gt;</c>) of <c>ip link show</c> contains <c>UP</c>: the interface is administratively up (it may still have no carrier).</summary>
	public const string INTERFACE_ADMIN_UP = @"<[^>]*\bUP\b[^>]*>";

	/// <summary>The flag list of <c>ip link show</c> contains <c>LOWER_UP</c>: the interface has carrier (its peer is up).</summary>
	public const string INTERFACE_LOWER_UP = @"<[^>]*\bLOWER_UP\b[^>]*>";

	/// <summary>The flag list of <c>ip link show</c> has no <c>UP</c>: the interface is administratively down.</summary>
	public const string INTERFACE_ADMIN_DOWN = @"<(?![^>]*\bUP\b)[^>]*>";

	/// <summary>The flag list of <c>ip link show</c> contains <c>UP</c> but not <c>LOWER_UP</c>: administratively up with no carrier, the "peer is down" condition PortDown targets.</summary>
	public const string INTERFACE_NO_CARRIER = @"<(?![^>]*\bLOWER_UP\b)[^>]*\bUP\b[^>]*>";

	private static readonly TimeSpan _defaultTcpTimeout = TimeSpan.FromSeconds(90);

	private static readonly TimeSpan _defaultBannerTimeout = TimeSpan.FromSeconds(30);

	private static readonly TimeSpan _waitPollInterval = TimeSpan.FromMilliseconds(500);

	private static readonly TimeSpan _interfacePollInterval = TimeSpan.FromMilliseconds(250);

	private static readonly Regex _fingerprint = new(@"SHA256:[A-Za-z0-9+/]{43}", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

	private static readonly Regex _interfaceName = new(@"^[A-Za-z0-9_.@-]{1,64}$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

	/// <summary>
	/// Waits until a node's published SSH port answers: first a raw TCP connection, then a real SSH identification banner. A port that stays unreachable (or silent) after a SUCCESSFUL deploy is a
	/// FAILURE with a diagnosable message (never a skip): the message carries the endpoint and what the node itself reports (<c>ss -tlnp</c>, <c>ip route</c>, <c>ps -ef</c>).
	/// </summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="node">The node name.</param>
	/// <param name="containerPort">The published container port of the node's SSH server.</param>
	/// <param name="tcpTimeout">The longest wait for the TCP connection; <see langword="null"/> for 90 seconds.</param>
	/// <param name="bannerTimeout">The longest wait for the SSH banner after the connection works; <see langword="null"/> for 30 seconds.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>The node's published endpoint.</returns>
	public static async Task<ContainerLabNodeEndpoint> WaitForSshAsync(
		DeployedContainerLab lab,
		string node,
		int containerPort = OPEN_SSH_PORT,
		TimeSpan? tcpTimeout = null,
		TimeSpan? bannerTimeout = null,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(lab);
		ArgumentException.ThrowIfNullOrWhiteSpace(node);

		ContainerLabNodeEndpoint endpoint = lab.GetNodeEndpoint(node, containerPort);
		await WaitForEndpointAsync(
			endpoint,
			node,
			async (command, token) =>
			{
				ContainerLabExecResult result = await lab.ExecAsync(node, command, token).ConfigureAwait(false);
				return result.Stdout + result.Stderr;
			},
			tcpTimeout ?? _defaultTcpTimeout,
			bannerTimeout ?? _defaultBannerTimeout,
			cancellationToken).ConfigureAwait(false);
		return endpoint;
	}

	/// <summary>Brings an interface of a node up or down with <c>ip link set dev X up|down</c>; fails the test when the command fails.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="node">The node name.</param>
	/// <param name="interfaceName">The interface name (for example <c>eth1</c>).</param>
	/// <param name="up"><see langword="true"/> to bring it up, <see langword="false"/> to bring it down.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>A task that completes when the command has succeeded.</returns>
	public static async Task SetLinkAsync(DeployedContainerLab lab, string node, string interfaceName, bool up, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(lab);
		ArgumentException.ThrowIfNullOrWhiteSpace(node);
		EnsureInterfaceName(interfaceName);

		string state = up ? "up" : "down";
		ContainerLabExecResult result = await lab.ExecAsync(node, $"ip link set dev {interfaceName} {state}", cancellationToken).ConfigureAwait(false);
		if (result.ExitCode != 0)
		{
			Assert.Fail($"`ip link set dev {interfaceName} {state}` inside {node} exited with {result.ExitCode}: {result.Stdout}{result.Stderr}");
		}
	}

	/// <summary>Polls <c>ip link show</c> of a node's interface until its output matches a pattern (see <see cref="INTERFACE_ADMIN_UP"/>, <see cref="INTERFACE_LOWER_UP"/> and the others); fails the test with the last output at the timeout.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="node">The node name.</param>
	/// <param name="interfaceName">The interface name (for example <c>eth1</c>).</param>
	/// <param name="pattern">A regular expression the output must match.</param>
	/// <param name="timeout">The longest wait; <see langword="null"/> for 30 seconds.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>The matching <c>ip link show</c> output.</returns>
	public static Task<string> WaitForInterfaceAsync(DeployedContainerLab lab, string node, string interfaceName, string pattern, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(lab);
		ArgumentException.ThrowIfNullOrWhiteSpace(node);
		EnsureInterfaceName(interfaceName);
		ArgumentException.ThrowIfNullOrWhiteSpace(pattern);

		return PollOutputAsync(
			async token =>
			{
				ContainerLabExecResult result = await lab.ExecAsync(node, $"ip link show {interfaceName}", token).ConfigureAwait(false);
				return result.Stdout + result.Stderr;
			},
			pattern,
			timeout ?? TimeSpan.FromSeconds(30),
			_interfacePollInterval,
			$"`ip link show {interfaceName}` inside {node}",
			cancellationToken);
	}

	/// <summary>Reads a node's SSH host key fingerprint with <c>ssh-keygen -lf</c> inside the node, in the <c>SHA256:...</c> form NetTiller's host key pins use.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="node">The node name.</param>
	/// <param name="keyFile">The public host key file inside the node; defaults to the OpenSSH server image's ed25519 key.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>The fingerprint.</returns>
	public static async Task<string> ReadFingerprintAsync(DeployedContainerLab lab, string node, string keyFile = OPEN_SSH_HOST_KEY_FILE, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(lab);
		ArgumentException.ThrowIfNullOrWhiteSpace(node);
		ArgumentException.ThrowIfNullOrWhiteSpace(keyFile);

		ContainerLabExecResult result = await lab.ExecAsync(node, $"ssh-keygen -lf {keyFile}", cancellationToken).ConfigureAwait(false);
		string? fingerprint = ParseFingerprint(result.Stdout);
		if (fingerprint is null)
		{
			Assert.Fail($"`ssh-keygen -lf {keyFile}` inside {node} did not print a SHA256 fingerprint (exit code {result.ExitCode}): {result.Stdout}{result.Stderr}");
		}

		return fingerprint!;
	}

	/// <summary>Finds the SHA-256 fingerprint in the output of <c>ssh-keygen -lf</c>.</summary>
	/// <param name="output">The output, for example <c>256 SHA256:abc... root@host (ED25519)</c>.</param>
	/// <returns>The fingerprint (<c>SHA256:</c> plus 43 base64 characters), or <see langword="null"/> when there is none.</returns>
	public static string? ParseFingerprint(string? output)
	{
		if (string.IsNullOrEmpty(output))
		{
			return null;
		}

		Match match = _fingerprint.Match(output);
		return match.Success ? match.Value : null;
	}

	/// <summary>The wait behind <see cref="WaitForSshAsync"/>, on an endpoint and a diagnostic command runner, so it is testable without a lab.</summary>
	/// <param name="endpoint">The published endpoint.</param>
	/// <param name="node">The node name, for the message.</param>
	/// <param name="diagnose">Runs a command inside the node and returns its output; failures of it are folded into the message.</param>
	/// <param name="tcpTimeout">The longest wait for the TCP connection.</param>
	/// <param name="bannerTimeout">The longest wait for the SSH banner.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the endpoint answers with an SSH banner; the test is failed otherwise.</returns>
	internal static async Task WaitForEndpointAsync(
		ContainerLabNodeEndpoint endpoint,
		string node,
		Func<string, CancellationToken, Task<string>> diagnose,
		TimeSpan tcpTimeout,
		TimeSpan bannerTimeout,
		CancellationToken cancellationToken)
	{
		bool tcpOpen = await new TcpPortOpenWaitStrategy().WaitUntilReadyAsync(endpoint, tcpTimeout, _waitPollInterval, cancellationToken).ConfigureAwait(false);
		if (!tcpOpen)
		{
			Assert.Fail(await DescribeUnreachableAsync(
				$"{node}'s published endpoint {endpoint.Host}:{endpoint.Port} never accepted a raw TCP connection within {tcpTimeout.TotalSeconds:F0} s of a successful deploy. The lab was deployed, so this is a failure, not a skip: the node's service is not listening, or the published port is not forwarded to this process (on WSL with Rancher Desktop set TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1; a node whose image removes the default route, such as FRR, needs it restored before the port works).",
				diagnose,
				cancellationToken).ConfigureAwait(false));
		}

		bool banner = await new SshBannerWaitStrategy().WaitUntilReadyAsync(endpoint, bannerTimeout, _waitPollInterval, cancellationToken).ConfigureAwait(false);
		if (!banner)
		{
			Assert.Fail(await DescribeUnreachableAsync(
				$"{node}'s published endpoint {endpoint.Host}:{endpoint.Port} accepted TCP but never sent an SSH banner within {bannerTimeout.TotalSeconds:F0} s. The lab was deployed, so this is a failure, not a skip.",
				diagnose,
				cancellationToken).ConfigureAwait(false));
		}
	}

	/// <summary>Polls a reader until its output matches a pattern; fails the test with the last output at the timeout.</summary>
	/// <param name="read">Reads the output.</param>
	/// <param name="pattern">A regular expression the output must match.</param>
	/// <param name="timeout">The longest wait.</param>
	/// <param name="interval">The delay between two reads.</param>
	/// <param name="what">What is polled, for the failure message.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>The matching output.</returns>
	internal static async Task<string> PollOutputAsync(Func<CancellationToken, Task<string>> read, string pattern, TimeSpan timeout, TimeSpan interval, string what, CancellationToken cancellationToken)
	{
		Regex regex = new(pattern, RegexOptions.CultureInvariant | RegexOptions.Multiline, TimeSpan.FromSeconds(1));
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		limit.CancelAfter(timeout);
		string last = string.Empty;
		try
		{
			while (true)
			{
				last = await read(limit.Token).ConfigureAwait(false);
				if (regex.IsMatch(last))
				{
					return last;
				}

				await Task.Delay(interval, limit.Token).ConfigureAwait(false);
			}
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			Assert.Fail($"{what} did not match /{pattern}/ within {timeout.TotalSeconds:F0} s. Last output:\n{last}");
			throw;
		}
	}

	private static async Task<string> DescribeUnreachableAsync(string message, Func<string, CancellationToken, Task<string>> diagnose, CancellationToken cancellationToken)
	{
		string diagnostics;
		try
		{
			diagnostics = await diagnose("sh -c \"ss -tlnp 2>&1; echo '--- ip route'; ip route 2>&1; echo '--- ps'; ps -ef 2>&1\"", cancellationToken).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			diagnostics = $"(the diagnostic command failed: {ex.GetType().Name}: {ex.Message})";
		}

		return $"{message}\nDiagnostics inside the node:\n{diagnostics}";
	}

	/// <summary>Refuses an interface name that is not plain (letters, digits, <c>_</c>, <c>.</c>, <c>@</c>, <c>-</c>), because it is placed in an exec command line unquoted.</summary>
	/// <param name="interfaceName">The name.</param>
	/// <exception cref="ArgumentException">The name is empty or not plain.</exception>
	internal static void EnsureInterfaceName(string interfaceName)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(interfaceName);
		if (!_interfaceName.IsMatch(interfaceName))
		{
			throw new ArgumentException($"'{interfaceName}' is not a plain interface name (letters, digits, '_', '.', '@', '-'); it is placed in an exec command line unquoted.", nameof(interfaceName));
		}
	}
}
