// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

namespace GoldBull.Integration.NetTiller.ContainerLab;

/// <summary>
/// The shared lab of <see cref="NokiaSrlContainerLabTests"/>: one real Nokia SR Linux node (<c>srl1</c>) joined by one data link per port to an Alpine peer (<c>peer</c>), so a test can give a port of the router a real,
/// externally caused "port down" condition by bringing the peer's end down.
/// </summary>
/// <remarks>
/// <para>
/// The link <c>srl1:e1-N</c> — <c>peer:ethN</c> is the router's <c>ethernet-1/N</c>. SR Linux enables only the ports that have a link, so all nine are administratively up and, while the peer's end is up, operationally up.
/// <see cref="PrepareAsync"/> waits for that, so every test starts from known state. Each test owns its own port (see the constants), so the tests share no link state and the order does not matter; none of them
/// touches <c>mgmt0</c>, the SSH path.
/// </para>
/// <para>
/// The router's own view of a port is read with <see cref="SrlCli"/> (<c>sr_cli</c> through <c>containerlab exec</c>), which does not depend on the driver the tests exercise: waiting for a state, and checking afterwards what
/// a test left behind, never goes through the code under test.
/// </para>
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces its type to be public.")]
public sealed class NokiaSrlLab : ClabLabFixture
{
	/// <summary>The name of the SR Linux node.</summary>
	internal const string SRL_NODE = "srl1";

	/// <summary>The name of the Alpine peer node.</summary>
	internal const string PEER_NODE = "peer";

	/// <summary>The port the diagnose-only test owns.</summary>
	internal const int DIAGNOSE_PORT = 1;

	/// <summary>The port the already-up and management-interface test owns (it is left alone, up).</summary>
	internal const int ALREADY_UP_PORT = 2;

	/// <summary>The port the test that finds an administratively disabled port owns.</summary>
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

	/// <summary>The port the multi-interface test owns as its up port.</summary>
	internal const int MULTI_UP_PORT = 9;

	private const int PORT_COUNT = 9;

	/// <inheritdoc/>
	protected override ContainerLabTopology BuildTopology()
	{
		ContainerLabTopologyBuilder builder = ContainerLabTopologyBuilder.Create("clab-nt-srl").AddSrlNode(SRL_NODE).AddAlpineNode(PEER_NODE);
		for (int port = 1; port <= PORT_COUNT; port++)
		{
			builder = builder.AddLink(ClabLabs.SrlEndpoint(SRL_NODE, port), $"{PEER_NODE}:eth{port}");
		}

		return builder.Build();
	}

	/// <inheritdoc/>
	protected override async Task PrepareAsync(DeployedContainerLab lab, CancellationToken cancellationToken)
	{
		_ = await ClabLabs.WaitForSshAsync(lab, SRL_NODE, ClabLabs.SRL_SSH_PORT, cancellationToken: cancellationToken).ConfigureAwait(false);

		// The router reports a linked port up once its peer's end is up; the tests start from there.
		for (int port = 1; port <= PORT_COUNT; port++)
		{
			_ = await SrlCli.WaitForOperStateAsync(lab, port, "up", cancellationToken: cancellationToken).ConfigureAwait(false);
		}

	}
}

/// <summary>
/// The router's own view of itself, read and written with <c>sr_cli</c> through <c>containerlab exec</c> inside the SR Linux node: an oracle that is independent of the NetTiller driver the tests exercise.
/// </summary>
/// <remarks>
/// <para>
/// Reads of the running and state datastores run as <c>root</c> (what <c>containerlab exec</c> is), which sees the same data as any user. The private candidate of <c>enter candidate private</c> is another
/// matter: it belongs to the ACCOUNT (<c>private-admin</c> for <c>admin</c>, <c>private-root</c> for <c>root</c>), so the candidate scripts of <see cref="CandidateDiffAsync"/>, <see cref="StageAsync"/> and
/// <see cref="DiscardAsync"/> run as <c>admin</c> (<c>su admin</c>), the account NetTiller logs in with. The driver itself enters a named candidate of its own for each session, so what it staged is not in that
/// one: <see cref="CandidatesAsync"/> lists every candidate the router holds.
/// </para>
/// </remarks>
internal static class SrlCli
{
	private const string DIFF_SCRIPT = "/tmp/nt-it-diff.cli";

	private const string STAGE_SCRIPT = "/tmp/nt-it-stage.cli";

	private static readonly TimeSpan _pollInterval = TimeSpan.FromMilliseconds(500);

	private static readonly Regex _stageable = new(@"^[A-Za-z0-9 /_.-]{1,200}$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

	/// <summary>Runs one CLI command through <c>sr_cli</c> and returns its output; fails the test when it exits with an error.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="command">The command, without double quotes.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>The output.</returns>
	public static async Task<string> RunAsync(DeployedContainerLab lab, string command, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(lab);
		ArgumentException.ThrowIfNullOrWhiteSpace(command);

		ContainerLabExecResult result = await lab.ExecAsync(NokiaSrlLab.SRL_NODE, $"sr_cli \"{command}\"", cancellationToken).ConfigureAwait(false);
		if (result.ExitCode != 0)
		{
			Assert.Fail($"`sr_cli \"{command}\"` inside {NokiaSrlLab.SRL_NODE} exited with {result.ExitCode}: {result.Stdout}{result.Stderr}");
		}

		return result.Stdout;
	}

	/// <summary>Polls one CLI command until its output matches a pattern (multi-line mode); fails the test with the last output at the timeout.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="command">The command, without double quotes.</param>
	/// <param name="pattern">A regular expression the output must match.</param>
	/// <param name="timeout">The longest wait; <see langword="null"/> for 45 seconds.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>The matching output.</returns>
	public static Task<string> WaitAsync(DeployedContainerLab lab, string command, string pattern, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(lab);

		return ClabLabs.PollOutputAsync(token => RunAsync(lab, command, token), pattern, timeout ?? TimeSpan.FromSeconds(45), _pollInterval, $"`sr_cli \"{command}\"` inside {NokiaSrlLab.SRL_NODE}", cancellationToken);
	}

	/// <summary>Waits until the router reports the operational state of one of its ports (<c>info from state interface ethernet-1/N oper-state</c>).</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="port">The port number, from 1.</param>
	/// <param name="state">The state to wait for: <c>up</c> or <c>down</c>.</param>
	/// <param name="timeout">The longest wait; <see langword="null"/> for 45 seconds.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>The matching output.</returns>
	public static Task<string> WaitForOperStateAsync(DeployedContainerLab lab, int port, string state, TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
		WaitAsync(lab, $"info from state interface {ClabLabs.SrlInterface(port)} oper-state", $@"^\s*oper-state\s+{Regex.Escape(state)}\s*$", timeout, cancellationToken);

	/// <summary>Waits until the router reports the configured (administrative) state of one of its ports.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="port">The port number, from 1.</param>
	/// <param name="state">The state to wait for: <c>enable</c> or <c>disable</c>.</param>
	/// <param name="timeout">The longest wait; <see langword="null"/> for 45 seconds.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>The matching output.</returns>
	public static Task<string> WaitForAdminStateAsync(DeployedContainerLab lab, int port, string state, TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
		WaitAsync(lab, $"info from state interface {ClabLabs.SrlInterface(port)} admin-state", $@"^\s*admin-state\s+{Regex.Escape(state)}\s*$", timeout, cancellationToken);

	/// <summary>Reads the system information subtree of the RUNNING configuration (<c>location</c>, <c>contact</c>): empty when nothing is set.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>The output.</returns>
	public static Task<string> SystemInformationAsync(DeployedContainerLab lab, CancellationToken cancellationToken = default) =>
		RunAsync(lab, "info from running / system information", cancellationToken);

	/// <summary>Lists the configuration candidates the router holds (<c>info from state / system configuration candidate *</c>): the ones of NetTiller start with <c>nettiller-</c>.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>The output.</returns>
	public static Task<string> CandidatesAsync(DeployedContainerLab lab, CancellationToken cancellationToken = default) =>
		RunAsync(lab, "info from state / system configuration candidate *", cancellationToken);

	/// <summary>Discards the lines of the private candidate of <c>admin</c>.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>The output of the script.</returns>
	public static async Task<string> DiscardAsync(DeployedContainerLab lab, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(lab);

		return await RunScriptAsync(lab, STAGE_SCRIPT, ["enter candidate private", "discard stay"], cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Shows what the private candidate of <c>admin</c> (the NetTiller account) holds that the running configuration does not (<c>diff</c> inside the candidate): empty when the candidate is clean.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>The output.</returns>
	public static async Task<string> CandidateDiffAsync(DeployedContainerLab lab, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(lab);

		return await RunScriptAsync(lab, DIFF_SCRIPT, ["enter candidate private", "diff"], cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Stages configuration lines in the private candidate of <c>admin</c> and leaves them there, uncommitted, the way an operator who logged out without discarding would. The lines are not committed;
	/// whoever enters the candidate next finds them.
	/// </summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="lines">The <c>set</c> lines: plain words, digits, spaces and <c>/ _ . -</c> only (no quotes).</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>The output of the script (empty: <c>set</c> prints nothing).</returns>
	public static async Task<string> StageAsync(DeployedContainerLab lab, IReadOnlyList<string> lines, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(lab);
		ArgumentNullException.ThrowIfNull(lines);

		return await RunScriptAsync(lab, STAGE_SCRIPT, ["enter candidate private", .. lines], cancellationToken).ConfigureAwait(false);
	}

	private static async Task<string> RunScriptAsync(DeployedContainerLab lab, string scriptFile, IReadOnlyList<string> commands, CancellationToken cancellationToken)
	{
		foreach (string command in commands)
		{
			if (!_stageable.IsMatch(command))
			{
				throw new ArgumentException($"'{command}' cannot be placed in a script line: plain words, digits, spaces and '/ _ . -' only.", nameof(commands));
			}
		}

		// The script goes through a file: containerlab splits the command line itself, so the quoting that would carry a multi-line script on the command line does not survive it.
		string write = string.Join("; ", commands.Select((command, index) => $"echo '{command}' {(index == 0 ? ">" : ">>")} {scriptFile}"));
		ContainerLabExecResult result = await lab.ExecAsync(NokiaSrlLab.SRL_NODE, $"sh -c \"{write}; chmod 644 {scriptFile}; su admin -s /bin/bash -c 'sr_cli < {scriptFile}'\"", cancellationToken).ConfigureAwait(false);
		if (result.ExitCode != 0)
		{
			Assert.Fail($"The sr_cli script {scriptFile} inside {NokiaSrlLab.SRL_NODE} exited with {result.ExitCode}: {result.Stdout}{result.Stderr}");
		}

		return result.Stdout;
	}
}
