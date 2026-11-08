// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.ContainerLab.Wait;
using GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

namespace GoldBull.Integration.NetTiller.ContainerLab;

/// <summary>
/// The lab of <see cref="SshdRestartContainerLabTests"/>: four real OpenSSH Linux nodes whose <c>sshd</c> a test takes DOWN and brings back UP while a NetTiller orchestration runs, without touching the container (a container
/// restart would lose every veth link and its published port).
/// </summary>
/// <remarks>
/// <para>
/// <b>Mechanism (verified live on the pinned <see cref="ClabLabs.OPEN_SSH_IMAGE"/>).</b> The image runs under s6-overlay, and <c>sshd</c> is the supervised service <see cref="SSHD_SERVICE"/>. <c>s6-svc -d</c> sends it
/// <c>SIGTERM</c> and tells the supervisor NOT to restart it: the listener stays gone for as long as the test wants, and <c>s6-svc -u</c> starts it again (listening in about 0.2 s, same host keys, because they live in
/// <c>/config</c>). Killing the <c>sshd</c> pid instead would only open a window of about a second before the supervisor restarts it. Per-connection <c>sshd</c> children are not signalled, so a session that is already
/// open survives; NetTiller opens a fresh session for every client call or activity (no pooling), so every call after the stop meets the missing listener.
/// </para>
/// <para>
/// <b>What a client sees.</b> The node's SSH port is published through Docker's userland proxy, and the proxy keeps accepting TCP connections while the backend is gone: a client connects and is then closed with
/// end-of-file before any SSH banner. It never gets a TCP refusal. So the state of <c>sshd</c> is read where it is true: inside the node (<c>s6-svstat</c>, <c>nc -z</c>) for "down", and, for "up", from the test process's
/// side of the published port, by reading the SSH identification banner (the same vantage point as NetTiller).
/// </para>
/// <para>
/// The nodes are shared by the tests of the class, which run one after another. Each test starts with <see cref="EnsureSshdUpAsync"/> (idempotent) and restores <c>sshd</c> in a <c>finally</c>, owns its own files, and so
/// cannot poison the next one. <see cref="SINGLE_NODE"/> serves the single-device orchestrations; <see cref="FleetNodes"/> the fleet push.
/// </para>
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces its type to be public.")]
public sealed class SshdRestartLab : ClabLabFixture
{
	/// <summary>The s6 service directory of the OpenSSH server in the image; <c>s6-svc</c> and <c>s6-svstat</c> take it as their argument.</summary>
	internal const string SSHD_SERVICE = "/run/service/svc-openssh-server";

	/// <summary>The node the single-device orchestrations (wait until reachable, config push) run against.</summary>
	internal const string SINGLE_NODE = "n1";

	private static readonly TimeSpan _stateTimeout = TimeSpan.FromSeconds(30);

	private static readonly TimeSpan _pollInterval = TimeSpan.FromMilliseconds(150);

	/// <summary>The nodes of the fleet push, in rollout order: a healthy canary, the node whose <c>sshd</c> a test takes down, and a healthy node after it.</summary>
	internal static readonly IReadOnlyList<string> FleetNodes = ["n2", "n4", "n3"];

	/// <summary>Gets the login (and <c>sudo</c>) password of every node, generated per fixture.</summary>
	public string Password { get; } = ClabLabs.NewPassword();

	/// <summary>Builds the options of the credential domain: the login and <c>sudo</c> secret, <c>AcceptAny</c> host keys, the endpoint of <see cref="SINGLE_NODE"/> as its default (targets carry their own endpoints).</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <returns>The options.</returns>
	internal NetTillerOptions Options(DeployedContainerLab lab) => ClabLabs.DeviceOptions(lab, SINGLE_NODE, Password);

	/// <summary>Takes the <c>sshd</c> of a node down and returns once it is really gone: the supervisor reports it down, nothing listens inside the node, and the published port serves no SSH banner.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="node">The node name.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>A task that completes when <c>sshd</c> is down.</returns>
	internal static async Task StopSshdAsync(DeployedContainerLab lab, string node, CancellationToken cancellationToken)
	{
		await RunServiceControlAsync(lab, node, "-d", cancellationToken).ConfigureAwait(false);
		await WaitSshdAsync(lab, node, up: false, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Brings the <c>sshd</c> of a node back up and returns once the published port serves an SSH banner again.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="node">The node name.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>A task that completes when <c>sshd</c> accepts SSH connections.</returns>
	internal static async Task StartSshdAsync(DeployedContainerLab lab, string node, CancellationToken cancellationToken)
	{
		await RunServiceControlAsync(lab, node, "-u", cancellationToken).ConfigureAwait(false);
		await WaitSshdAsync(lab, node, up: true, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Makes sure the <c>sshd</c> of a node is up: the precondition of every test and the <c>finally</c> that follows it, harmless when it already is.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="node">The node name.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>A task that completes when <c>sshd</c> accepts SSH connections.</returns>
	internal static Task EnsureSshdUpAsync(DeployedContainerLab lab, string node, CancellationToken cancellationToken) => StartSshdAsync(lab, node, cancellationToken);

	/// <summary>
	/// Waits until the <c>sshd</c> of a node is in a state and fails the test with the last observation when it never gets there. <b>Down</b>: <c>s6-svstat</c> inside the node says <c>down</c>, nothing listens on the port inside the
	/// node, and the published port serves no SSH banner (the proxy accepts the connection and closes it). <b>Up</b>: something listens inside the node and the published port serves an SSH banner.
	/// </summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="node">The node name.</param>
	/// <param name="up"><see langword="true"/> to wait for a serving <c>sshd</c>, <see langword="false"/> for a stopped one.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the state is reached.</returns>
	internal static async Task WaitSshdAsync(DeployedContainerLab lab, string node, bool up, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(lab);
		ArgumentException.ThrowIfNullOrWhiteSpace(node);

		string wanted = up ? "LISTENING" : "CLOSED";
		_ = await ClabLabs.PollOutputAsync(
			async token =>
			{
				ContainerLabExecResult result = await FleetLabs.ShellAsync(lab, node, $"nc -z -w 1 127.0.0.1 {ClabLabs.OPEN_SSH_PORT} && echo LISTENING || echo CLOSED", token).ConfigureAwait(false);
				return result.Stdout;
			},
			$@"^{wanted}\r?$",
			_stateTimeout,
			_pollInterval,
			$"the sshd listener inside {node} ({(up ? "listening" : "gone")})",
			cancellationToken).ConfigureAwait(false);

		if (!up)
		{
			ContainerLabExecResult status = await lab.ExecAsync(node, $"s6-svstat {SSHD_SERVICE}", cancellationToken).ConfigureAwait(false);
			if (!status.Stdout.StartsWith("down", StringComparison.Ordinal))
			{
				Assert.Fail($"`s6-svstat {SSHD_SERVICE}` inside {node} did not report the service down: {status.Stdout}{status.Stderr}");
			}
		}

		ContainerLabNodeEndpoint endpoint = lab.GetNodeEndpoint(node, ClabLabs.OPEN_SSH_PORT);
		SshBannerWaitStrategy banner = new(TimeSpan.FromSeconds(5));
		if (up)
		{
			if (!await banner.WaitUntilReadyAsync(endpoint, _stateTimeout, _pollInterval, cancellationToken).ConfigureAwait(false))
			{
				Assert.Fail($"{node}'s published endpoint {endpoint.Host}:{endpoint.Port} served no SSH banner within {_stateTimeout.TotalSeconds:F0} s of starting sshd.");
			}
		}
		else if (await banner.IsReadyAsync(endpoint, cancellationToken).ConfigureAwait(false))
		{
			Assert.Fail($"{node}'s published endpoint {endpoint.Host}:{endpoint.Port} still serves an SSH banner after sshd was stopped.");
		}
	}

	/// <inheritdoc/>
	protected override ContainerLabTopology BuildTopology()
	{
		ContainerLabTopologyBuilder builder = ContainerLabTopologyBuilder.Create("clab-nt-sshd");
		foreach (string node in AllNodes())
		{
			_ = builder.AddOpenSshNode(node, Password, netAdmin: false);
		}

		return builder.Build();
	}

	/// <inheritdoc/>
	protected override async Task PrepareAsync(DeployedContainerLab lab, CancellationToken cancellationToken)
	{
		foreach (string node in AllNodes())
		{
			_ = await ClabLabs.WaitForSshAsync(lab, node, cancellationToken: cancellationToken).ConfigureAwait(false);
		}
	}

	private static IEnumerable<string> AllNodes() => [SINGLE_NODE, .. FleetNodes];

	private static async Task RunServiceControlAsync(DeployedContainerLab lab, string node, string flag, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(lab);
		ArgumentException.ThrowIfNullOrWhiteSpace(node);

		ContainerLabExecResult result = await lab.ExecAsync(node, $"s6-svc {flag} {SSHD_SERVICE}", cancellationToken).ConfigureAwait(false);
		if (result.ExitCode != 0)
		{
			Assert.Fail($"`s6-svc {flag} {SSHD_SERVICE}` inside {node} exited with {result.ExitCode}: {result.Stdout}{result.Stderr}");
		}
	}
}
