// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

namespace GoldBull.Integration.NetTiller.ContainerLab;

/// <summary>
/// Addresses the links and loopbacks of the <see cref="MixedLab"/> and reads each vendor's own view of itself: the class-setup helpers and the independent oracles of the mixed-NOS tests.
/// </summary>
/// <remarks>
/// <para>
/// Addressing is done at class setup with each node's OWN means, not with the code under test: Linux hosts with <c>ip addr</c>, SR Linux with an <c>sr_cli</c> script run as <c>admin</c> (the account NetTiller logs in
/// with; as <c>root</c> it would stage lines in a different private candidate), FRR with <c>vtysh -c</c>, and VyOS, which has no exec oracle, through a Core client commit (the same call <c>VyosNode</c> uses). The
/// addresses are left in place for the whole class.
/// </para>
/// <para>
/// The oracles (<see cref="SrlRunAsync"/>, <see cref="SrlScriptAsync"/>, <see cref="FrrRunAsync"/>, <see cref="LinuxAsync"/>, <see cref="VyosLinuxAsync"/>) take the node name, so a test reads a device without
/// going through the NetTiller driver it exercises. Every command or script line is free of <c>"</c>, <c>\</c> and <c>$(...)</c>, because containerlab splits the exec command line itself.
/// </para>
/// </remarks>
internal static class MixedAddressing
{
	private const string SRL_SCRIPT = "/tmp/nt-mixed-oracle.cli";

	private static readonly TimeSpan _pollInterval = TimeSpan.FromMilliseconds(500);

	private static readonly Regex _scriptLine = new(@"^[A-Za-z0-9 /_.:-]{1,200}$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

	/// <summary>Addresses every link of the lab and every loopback, then waits until every linked port is operationally up. Idempotent.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="fixture">The fixture that describes the lab.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>A task that completes when every address is configured and every linked port is up.</returns>
	public static async Task AssignAsync(DeployedContainerLab lab, MixedLab fixture, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(lab);
		ArgumentNullException.ThrowIfNull(fixture);

		foreach (MixedLink link in fixture.ActiveLinks)
		{
			foreach (MixedPort port in (MixedPort[])[link.A, link.B])
			{
				if (MixedLab.Node(port.Node).IsHost)
				{
					await AssignLinuxAsync(lab, port.Node, port.CliInterface, link.Cidr(port), cancellationToken).ConfigureAwait(false);
				}
			}
		}

		await AssignSrlAsync(lab, fixture, cancellationToken).ConfigureAwait(false);
		await AssignFrrAsync(lab, fixture, cancellationToken).ConfigureAwait(false);
		if (fixture.HasVyos)
		{
			await AssignVyosAsync(lab, fixture, cancellationToken).ConfigureAwait(false);
		}

		await WaitLinksUpAsync(lab, fixture, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Gives a Linux host the address of one interface (flushing the interface's addresses first, so the call is idempotent) and brings the interface up.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="node">The Linux host.</param>
	/// <param name="interfaceName">The interface (for example <c>eth1</c>).</param>
	/// <param name="cidr">The address with its prefix length.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>A task that completes when the address is set.</returns>
	public static async Task AssignLinuxAsync(DeployedContainerLab lab, string node, string interfaceName, string cidr, CancellationToken cancellationToken)
	{
		ClabLabs.EnsureInterfaceName(interfaceName);
		_ = await FleetLabs.ShellOrFailAsync(lab, node, $"ip link set dev {interfaceName} up && ip -4 addr flush dev {interfaceName} && ip addr add {cidr} dev {interfaceName}", cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Addresses the SR Linux node: a subinterface <c>0</c> with an IPv4 address on each linked port, the system loopback, all in the default network instance; one committed <c>sr_cli</c> script.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="fixture">The fixture that describes the lab.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>A task that completes when the commit has been accepted.</returns>
	public static async Task AssignSrlAsync(DeployedContainerLab lab, MixedLab fixture, CancellationToken cancellationToken)
	{
		List<string> script = ["enter candidate private"];
		foreach (MixedLink link in fixture.ActiveLinks)
		{
			foreach (MixedPort port in ((MixedPort[])[link.A, link.B]).Where(static port => port.Node == MixedLab.SRL))
			{
				script.Add($"set / interface {port.CliInterface} subinterface 0 ipv4 admin-state enable");
				script.Add($"set / interface {port.CliInterface} subinterface 0 ipv4 address {link.Cidr(port)}");
				script.Add($"set / network-instance default interface {port.CliInterface}.0");
			}
		}

		MixedNode srl = MixedLab.Node(MixedLab.SRL);
		script.Add("set / interface lo0 subinterface 0 ipv4 admin-state enable");
		script.Add($"set / interface lo0 subinterface 0 ipv4 address {srl.Loopback}/32");
		script.Add("set / network-instance default interface lo0.0");
		script.Add("commit now");

		string output = await SrlScriptAsync(lab, MixedLab.SRL, script, cancellationToken).ConfigureAwait(false);
		if (output.Contains("Error", StringComparison.Ordinal) || output.Contains("Parsing error", StringComparison.Ordinal))
		{
			Assert.Fail($"Addressing {MixedLab.SRL} with sr_cli failed:\n{output}");
		}
	}

	/// <summary>Addresses the FRR node: one address on each linked port and on <c>lo</c>; one <c>vtysh</c> call (the running configuration only, nothing is written to disk).</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="fixture">The fixture that describes the lab.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>A task that completes when the addresses are configured.</returns>
	public static async Task AssignFrrAsync(DeployedContainerLab lab, MixedLab fixture, CancellationToken cancellationToken)
	{
		StringBuilder command = new("vtysh -c \"configure terminal\"");
		foreach (MixedLink link in fixture.ActiveLinks)
		{
			foreach (MixedPort port in ((MixedPort[])[link.A, link.B]).Where(static port => port.Node == MixedLab.FRR))
			{
				_ = command.Append(CultureInfo.InvariantCulture, $" -c \"interface {port.CliInterface}\" -c \"ip address {link.Cidr(port)}\" -c \"exit\"");
			}
		}

		MixedNode frr = MixedLab.Node(MixedLab.FRR);
		_ = command.Append(CultureInfo.InvariantCulture, $" -c \"interface lo\" -c \"ip address {frr.Loopback}/32\" -c \"exit\"");

		ContainerLabExecResult result = await lab.ExecAsync(MixedLab.FRR, command.ToString(), cancellationToken).ConfigureAwait(false);
		if (result.ExitCode != 0 || result.Stdout.Contains('%', StringComparison.Ordinal))
		{
			Assert.Fail($"Addressing {MixedLab.FRR} with vtysh exited with {result.ExitCode}: {result.Stdout}{result.Stderr}");
		}
	}

	/// <summary>Addresses the VyOS node (through a Core client commit, one session): the port of <c>LINK4</c> and the loopback.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="fixture">The fixture that describes the lab.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>A task that completes when the commit has finished.</returns>
	public static async Task AssignVyosAsync(DeployedContainerLab lab, MixedLab fixture, CancellationToken cancellationToken)
	{
		List<string> lines = [];
		foreach (MixedLink link in fixture.ActiveLinks)
		{
			foreach (MixedPort port in ((MixedPort[])[link.A, link.B]).Where(static port => port.Node == MixedLab.VYOS))
			{
				lines.Add($"set interfaces ethernet {port.CliInterface} address {link.Cidr(port)}");
			}
		}

		lines.Add($"set interfaces loopback lo address {MixedLab.Node(MixedLab.VYOS).Loopback}/32");

		using MixedVyosClient vyos = MixedVyosClient.Create(lab, fixture);
		await vyos.CommitAsync(lines, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Waits until every linked port of the lab has carrier, seen from the node's own side.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="fixture">The fixture that describes the lab.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when every port is up.</returns>
	public static async Task WaitLinksUpAsync(DeployedContainerLab lab, MixedLab fixture, CancellationToken cancellationToken)
	{
		foreach (MixedLink link in fixture.ActiveLinks)
		{
			foreach (MixedPort port in (MixedPort[])[link.A, link.B])
			{
				await WaitPortUpAsync(lab, port, cancellationToken).ConfigureAwait(false);
			}
		}
	}

	/// <summary>Waits until one port reports carrier, with the node's own command (<c>ip link</c> for Linux and VyOS, <c>sr_cli</c> for SR Linux, <c>vtysh</c> for FRR).</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="port">The port.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the port is up.</returns>
	public static async Task WaitPortUpAsync(DeployedContainerLab lab, MixedPort port, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(port);

		switch (port.Node)
		{
			case MixedLab.SRL:
				_ = await ClabLabs.PollOutputAsync(
					token => SrlRunAsync(lab, MixedLab.SRL, $"info from state interface {port.CliInterface} oper-state", token),
					@"^\s*oper-state\s+up\s*$",
					TimeSpan.FromSeconds(60),
					_pollInterval,
					$"the oper-state of {port.Endpoint}",
					cancellationToken).ConfigureAwait(false);
				break;
			case MixedLab.FRR:
				_ = await ClabLabs.PollOutputAsync(
					token => FrrRunAsync(lab, MixedLab.FRR, $"show interface {port.CliInterface}", token),
					"line protocol is up",
					TimeSpan.FromSeconds(60),
					_pollInterval,
					$"the carrier of {port.Endpoint}",
					cancellationToken).ConfigureAwait(false);
				break;
			default:
				_ = await ClabLabs.WaitForInterfaceAsync(lab, port.Node, port.CliInterface, ClabLabs.INTERFACE_LOWER_UP, TimeSpan.FromSeconds(60), cancellationToken).ConfigureAwait(false);
				break;
		}
	}

	/// <summary>Runs one SR Linux CLI command through <c>sr_cli</c> as <c>root</c> (a read of the running or state datastore sees the same data as any user) and returns its output; fails the test when it exits with an error.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="node">The SR Linux node.</param>
	/// <param name="command">The command, without double quotes.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>The output.</returns>
	public static async Task<string> SrlRunAsync(DeployedContainerLab lab, string node, string command, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(lab);
		ArgumentException.ThrowIfNullOrWhiteSpace(command);

		ContainerLabExecResult result = await lab.ExecAsync(node, $"sr_cli \"{command}\"", cancellationToken).ConfigureAwait(false);
		if (result.ExitCode != 0)
		{
			Assert.Fail($"`sr_cli \"{command}\"` inside {node} exited with {result.ExitCode}: {result.Stdout}{result.Stderr}");
		}

		return result.Stdout;
	}

	/// <summary>
	/// Runs a multi-line <c>sr_cli</c> script as <c>admin</c> (<c>su admin</c>: the private candidate belongs to the ACCOUNT, and NetTiller logs in as <c>admin</c>) and returns its output. The script goes through a file
	/// because containerlab splits the exec command line itself.
	/// </summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="node">The SR Linux node.</param>
	/// <param name="lines">The CLI lines (plain words, digits, spaces and <c>/ _ . : -</c> only).</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>The output of the script.</returns>
	public static async Task<string> SrlScriptAsync(DeployedContainerLab lab, string node, IReadOnlyList<string> lines, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(lab);
		ArgumentNullException.ThrowIfNull(lines);

		foreach (string line in lines)
		{
			if (!_scriptLine.IsMatch(line))
			{
				throw new ArgumentException($"'{line}' cannot be placed in a script line: plain words, digits, spaces and '/ _ . : -' only.", nameof(lines));
			}
		}

		string write = string.Join("; ", lines.Select((line, index) => $"echo '{line}' {(index == 0 ? ">" : ">>")} {SRL_SCRIPT}"));
		ContainerLabExecResult result = await lab.ExecAsync(node, $"sh -c \"{write}; chmod 644 {SRL_SCRIPT}; su admin -s /bin/bash -c 'sr_cli < {SRL_SCRIPT}'\"", cancellationToken).ConfigureAwait(false);
		if (result.ExitCode != 0)
		{
			Assert.Fail($"The sr_cli script inside {node} exited with {result.ExitCode}: {result.Stdout}{result.Stderr}");
		}

		return result.Stdout;
	}

	/// <summary>Runs one FRR <c>vtysh -c</c> command as <c>root</c> and returns its output (the <c>vtysh.conf</c> complaint goes to stderr); fails the test when it exits with an error.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="node">The FRR node.</param>
	/// <param name="command">The command, without double quotes.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>The output.</returns>
	public static async Task<string> FrrRunAsync(DeployedContainerLab lab, string node, string command, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(lab);
		ArgumentException.ThrowIfNullOrWhiteSpace(command);

		ContainerLabExecResult result = await lab.ExecAsync(node, $"vtysh -c \"{command}\"", cancellationToken).ConfigureAwait(false);
		if (result.ExitCode != 0)
		{
			Assert.Fail($"`vtysh -c \"{command}\"` inside {node} exited with {result.ExitCode}: {result.Stdout}{result.Stderr}");
		}

		return result.Stdout;
	}

	/// <summary>Applies configuration lines to FRR's running configuration with one <c>vtysh</c> call (<c>configure terminal</c>, then each line as its own <c>-c</c>); fails the test on a <c>%</c> error line.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="node">The FRR node.</param>
	/// <param name="lines">The configuration lines, without double quotes.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>The output of the call.</returns>
	public static async Task<string> FrrConfigAsync(DeployedContainerLab lab, string node, IReadOnlyList<string> lines, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(lab);
		ArgumentNullException.ThrowIfNull(lines);

		string command = "vtysh -c \"configure terminal\"" + string.Concat(lines.Select(static line => $" -c \"{line}\""));
		ContainerLabExecResult result = await lab.ExecAsync(node, command, cancellationToken).ConfigureAwait(false);
		if (result.ExitCode != 0 || result.Stdout.Contains("% ", StringComparison.Ordinal) && !result.Stdout.Contains("% Configuration applied with notes", StringComparison.Ordinal))
		{
			Assert.Fail($"`{command}` inside {node} exited with {result.ExitCode}: {result.Stdout}{result.Stderr}");
		}

		return result.Stdout;
	}

	/// <summary>Runs a shell script inside a Linux host (see <c>FleetLabs.ShellAsync</c> for the quoting rules) and returns its trimmed output; fails the test when it exits with an error.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="node">The node name.</param>
	/// <param name="script">The script: no double quote, no backslash.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>The trimmed standard output.</returns>
	public static async Task<string> LinuxAsync(DeployedContainerLab lab, string node, string script, CancellationToken cancellationToken = default) =>
		(await FleetLabs.ShellOrFailAsync(lab, node, script, cancellationToken).ConfigureAwait(false)).Stdout.Trim();

	/// <summary>
	/// Runs one VyOS operational command with VyOS's own wrapper (<c>/opt/vyatta/bin/vyatta-op-cmd-wrapper</c>, as <c>root</c> through <c>containerlab exec</c>) and returns its output: an oracle that costs a few hundred
	/// milliseconds, where a NetTiller session on VyOS costs 5 to 8 s. <c>show configuration commands</c> is the set-format running configuration (the real values: nothing masked).
	/// </summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="node">The VyOS node.</param>
	/// <param name="command">The operational command, for example <c>show configuration commands</c> (no double quotes).</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>The output.</returns>
	public static async Task<string> VyosOpAsync(DeployedContainerLab lab, string node, string command, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(lab);
		ArgumentException.ThrowIfNullOrWhiteSpace(command);

		ContainerLabExecResult result = await lab.ExecAsync(node, $"/opt/vyatta/bin/vyatta-op-cmd-wrapper {command}", cancellationToken).ConfigureAwait(false);
		if (result.ExitCode != 0)
		{
			Assert.Fail($"`vyatta-op-cmd-wrapper {command}` inside {node} exited with {result.ExitCode}: {result.Stdout}{result.Stderr}");
		}

		return result.Stdout;
	}

	/// <summary>
	/// Starts an FRR daemon (for example <c>bgpd</c>) that the image leaves off (it runs only <c>zebra</c>, <c>staticd</c> and <c>mgmtd</c> under <c>watchfrr</c>) and waits until <c>vtysh</c> can reach it. The daemon is started
	/// by hand, next to <c>watchfrr</c>, so nothing restarts and the running configuration (the addresses) is kept; it is not supervised and is gone with the lab. Idempotent.
	/// </summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="node">The FRR node.</param>
	/// <param name="daemon">The daemon name (letters only, for example <c>bgpd</c>).</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>A task that completes when the daemon's <c>vtysh</c> socket exists.</returns>
	public static async Task EnableFrrDaemonAsync(DeployedContainerLab lab, string node, string daemon, CancellationToken cancellationToken = default)
	{
		ClabLabs.EnsureInterfaceName(daemon);
		_ = await FleetLabs.ShellOrFailAsync(lab, node, $"test -S /var/run/frr/{daemon}.vty || /usr/lib/frr/{daemon} -d -F traditional -A 127.0.0.1", cancellationToken).ConfigureAwait(false);
		_ = await ClabLabs.PollOutputAsync(
			async token => (await FleetLabs.ShellAsync(lab, node, $"test -S /var/run/frr/{daemon}.vty && echo up || echo down", token).ConfigureAwait(false)).Stdout,
			"^up",
			TimeSpan.FromSeconds(20),
			_pollInterval,
			$"the vtysh socket of {daemon} inside {node}",
			cancellationToken).ConfigureAwait(false);
	}
}

/// <summary>
/// A Core NetTiller client of its own for the VyOS node of the <see cref="MixedLab"/> (a separate DI container, so it shares no session gate with a worker host): the setup and restore path of VyOS, whose
/// configuration has no exec oracle for WRITING (reading has one: <see cref="MixedAddressing.VyosOpAsync"/>). It goes through the Core client, not the Durable Task activities the tests exercise, but through the same
/// <c>vyos</c> driver.
/// </summary>
internal sealed class MixedVyosClient : IDisposable
{
	private readonly ServiceProvider _provider;

	private readonly INetTillerClient _client;

	private readonly DeviceTarget _target;

	private MixedVyosClient(ServiceProvider provider, INetTillerClient client, DeviceTarget target)
	{
		_provider = provider;
		_client = client;
		_target = target;
	}

	/// <summary>Creates a client for the VyOS node of the lab.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="fixture">The fixture that describes the lab (it must have a VyOS node).</param>
	/// <returns>The client; dispose it when done.</returns>
	public static MixedVyosClient Create(DeployedContainerLab lab, MixedLab fixture)
	{
		ArgumentNullException.ThrowIfNull(fixture);

		NetTillerOptions options = fixture.VyosDomain(lab).Core;
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers(copy => NetTillerWorkerHost.CopyOptions(options, copy)).UseSshProtocol(ssh => NetTillerWorkerHost.CopySshOptions(LabSshSettings.For(options), ssh));
		ServiceProvider provider = services.BuildServiceProvider();
		DeviceTarget target = new(options.Host ?? throw new InvalidOperationException("The VyOS options have no host."), options.Port, options.DeviceType, MixedLab.VYOS);
		return new MixedVyosClient(provider, provider.GetRequiredService<INetTillerClient>(), target);
	}

	/// <summary>Stages the lines and commits them in one session; fails the test when the commit did not happen.</summary>
	/// <param name="lines">The <c>set</c> or <c>delete</c> lines.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>A task that completes when the commit has finished.</returns>
	public async Task CommitAsync(IReadOnlyList<string> lines, CancellationToken cancellationToken = default)
	{
		ConfigResult result = await _client.SendConfigAsync(_target, lines, new ConfigOptions { CommitAfter = true }, cancellationToken).ConfigureAwait(false);
		if (!result.Committed)
		{
			Assert.Fail($"The VyOS commit of [{string.Join("; ", lines)}] did not happen: {result.Output}");
		}
	}

	/// <inheritdoc/>
	public void Dispose() => _provider.Dispose();
}
