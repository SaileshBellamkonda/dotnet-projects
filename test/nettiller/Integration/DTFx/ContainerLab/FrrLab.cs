// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

namespace GoldBull.Integration.NetTiller.ContainerLab;

/// <summary>
/// The shared lab of <see cref="FrrContainerLabTests"/>: one real FRRouting node (<c>frr1</c>, <c>vtysh</c> as the login shell of its <c>admin</c> user) joined by one data link per port to an Alpine peer (<c>peer</c>), so a
/// test can give a port of the router a real, externally caused "port down" condition by bringing the peer's end down.
/// </summary>
/// <remarks>
/// <para>
/// The link <c>frr1:ethN</c> — <c>peer:ethN</c> is the router's own <c>ethN</c>; <c>eth0</c> is the management interface (the SSH path), and <c>eth9</c> is deliberately NOT linked so that it does not exist. Each test
/// owns its port (see the constants), so the tests share no link state and the order does not matter. The FRR image removes its default route and locks the <c>admin</c> password; <see cref="PrepareAsync"/> restores
/// the first and sets the second (<see cref="ClabLabs.PrepareFrrAsync"/>) before it waits for SSH.
/// </para>
/// <para>
/// The router's own view of itself is read with <see cref="FrrVtysh"/> (<c>vtysh -c</c> through <c>containerlab exec</c> as root), which does not depend on the driver the tests exercise.
/// </para>
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces its type to be public.")]
public sealed class FrrLab : ClabLabFixture
{
	/// <summary>The name of the FRR node.</summary>
	internal const string FRR_NODE = "frr1";

	/// <summary>The name of the Alpine peer node.</summary>
	internal const string PEER_NODE = "peer";

	/// <summary>The port the diagnose-only test owns.</summary>
	internal const int DIAGNOSE_PORT = 1;

	/// <summary>The port the up-port, configuration and backup tests own (it stays up; they only change its description).</summary>
	internal const int STEADY_PORT = 2;

	/// <summary>The port the test that finds an administratively shut down port owns.</summary>
	internal const int ADMIN_DOWN_PORT = 3;

	/// <summary>The port the dry-run test owns.</summary>
	internal const int PLANNED_PORT = 4;

	/// <summary>The port the test whose peer comes back during the bounce owns.</summary>
	internal const int RESTORED_PORT = 5;

	/// <summary>The port the test whose peer stays down owns.</summary>
	internal const int STILL_DOWN_PORT = 6;

	/// <summary>The port the policy test owns.</summary>
	internal const int POLICY_PORT = 7;

	/// <summary>The port the multi-interface test owns as its down port.</summary>
	internal const int MULTI_DOWN_PORT = 8;

	/// <summary>The interface name that does not exist on the router (there is no link for it).</summary>
	internal const string MISSING_INTERFACE = "eth9";

	private const int PORT_COUNT = 8;

	/// <summary>Gets the login (and only) password of the <c>admin</c> user, generated per fixture.</summary>
	public string Password { get; } = ClabLabs.NewPassword();

	/// <inheritdoc/>
	protected override ContainerLabTopology BuildTopology()
	{
		ContainerLabTopologyBuilder builder = ContainerLabTopologyBuilder.Create("clab-nt-frr").AddFrrNode(FRR_NODE).AddAlpineNode(PEER_NODE);
		for (int port = 1; port <= PORT_COUNT; port++)
		{
			builder = builder.AddLink($"{FRR_NODE}:eth{port}", $"{PEER_NODE}:eth{port}");
		}

		return builder.Build();
	}

	/// <inheritdoc/>
	protected override async Task PrepareAsync(DeployedContainerLab lab, CancellationToken cancellationToken)
	{
		// The route first (a published port is unreachable without it), then SSH.
		_ = await ClabLabs.PrepareFrrAsync(lab, FRR_NODE, Password, cancellationToken).ConfigureAwait(false);
		_ = await ClabLabs.WaitForSshAsync(lab, FRR_NODE, ClabLabs.FRR_SSH_PORT, cancellationToken: cancellationToken).ConfigureAwait(false);

		// The router reports a linked port up once its peer's end is up; the tests start from there.
		for (int port = 1; port <= PORT_COUNT; port++)
		{
			_ = await FrrVtysh.WaitForInterfaceAsync(lab, $"eth{port}", "line protocol is up", cancellationToken: cancellationToken).ConfigureAwait(false);
		}
	}
}

/// <summary>
/// The router's own view of itself, read with <c>vtysh -c</c> through <c>containerlab exec</c> as root inside the FRR node: an oracle that is independent of the NetTiller driver the tests exercise.
/// </summary>
internal static class FrrVtysh
{
	private static readonly TimeSpan _pollInterval = TimeSpan.FromMilliseconds(250);

	/// <summary>Runs one <c>vtysh</c> command and returns its output (the <c>vtysh.conf</c> complaint goes to stderr and is not part of it); fails the test when it exits with an error.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="command">The command, without double quotes.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>The output.</returns>
	public static async Task<string> RunAsync(DeployedContainerLab lab, string command, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(lab);
		ArgumentException.ThrowIfNullOrWhiteSpace(command);

		ContainerLabExecResult result = await lab.ExecAsync(FrrLab.FRR_NODE, $"vtysh -c \"{command}\"", cancellationToken).ConfigureAwait(false);
		if (result.ExitCode != 0)
		{
			Assert.Fail($"`vtysh -c \"{command}\"` inside {FrrLab.FRR_NODE} exited with {result.ExitCode}: {result.Stdout}{result.Stderr}");
		}

		return result.Stdout;
	}

	/// <summary>Waits until the router's own report of an interface (<c>show interface X</c>) matches a pattern (multi-line mode); fails the test with the last output at the timeout.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="interfaceName">The interface name, for example <c>eth1</c>.</param>
	/// <param name="pattern">A regular expression the output must match.</param>
	/// <param name="timeout">The longest wait; <see langword="null"/> for 30 seconds.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>The matching output.</returns>
	public static Task<string> WaitForInterfaceAsync(DeployedContainerLab lab, string interfaceName, string pattern, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(lab);
		ClabLabs.EnsureInterfaceName(interfaceName);

		return ClabLabs.PollOutputAsync(
			token => RunAsync(lab, $"show interface {interfaceName}", token),
			pattern,
			timeout ?? TimeSpan.FromSeconds(30),
			_pollInterval,
			$"`vtysh -c \"show interface {interfaceName}\"` inside {FrrLab.FRR_NODE}",
			cancellationToken);
	}

	/// <summary>Reads the running configuration of the router.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>The output of <c>show running-config</c>.</returns>
	public static Task<string> RunningConfigAsync(DeployedContainerLab lab, CancellationToken cancellationToken = default) =>
		RunAsync(lab, "show running-config", cancellationToken);

	/// <summary>Finds a text in the saved configuration files of the router (<c>/etc/frr/*.conf</c>, which <c>write memory</c> writes), one file per daemon.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="text">A plain word to look for (letters, digits and dashes only).</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>The matching lines prefixed with the file name, or <c>absent</c> when no file holds the text.</returns>
	public static async Task<string> SavedConfigurationAsync(DeployedContainerLab lab, string text, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(lab);
		ClabLabs.EnsureInterfaceName(text);

		ContainerLabExecResult result = await lab.ExecAsync(FrrLab.FRR_NODE, $"sh -c \"grep -H {text} /etc/frr/*.conf || echo absent\"", cancellationToken).ConfigureAwait(false);
		return result.Stdout.Trim();
	}
}
