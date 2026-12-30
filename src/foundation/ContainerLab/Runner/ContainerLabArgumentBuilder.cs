// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ContainerLab.Runner;

/// <summary>
/// Builds the argv for every <c>containerlab</c> subcommand this library drives, as a pure function of its inputs with no Docker or process coupling.
/// </summary>
/// <remarks>
/// <para>
/// Every method returns a fresh <see cref="IReadOnlyList{T}"/> ready to pass to <c>ContainerLabHelperContainer.ExecAsync</c> as the <c>command</c> argument
/// (<c>ContainerLabEngineContainer.ExecAsync(IList&lt;string&gt;, CancellationToken)</c> runs it directly, without a shell) — no element is pre-quoted for a shell, so a
/// caller must not wrap an argument in literal quote characters.
/// </para>
/// <para>
/// Pure and stateless by design: no method here touches Docker, a process, or the filesystem, which is what makes every subcommand's exact argv shape
/// fully unit-testable without Docker.
/// </para>
/// </remarks>
internal static class ContainerLabArgumentBuilder
{
	/// <summary>
	/// Builds the argv for <c>containerlab validate -t &lt;path&gt;</c>.
	/// </summary>
	/// <param name="topologyPath">The topology file path, as containerlab (running inside the helper container) sees it.</param>
	/// <returns>The argv.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="topologyPath"/> is <see langword="null"/>, empty, or whitespace.</exception>
	public static IReadOnlyList<string> BuildValidate(string topologyPath)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(topologyPath);
		return ["validate", "-t", topologyPath];
	}

	/// <summary>
	/// Builds the argv for <c>containerlab deploy -t &lt;path&gt;</c>.
	/// </summary>
	/// <param name="topologyPath">The topology file path, as containerlab (running inside the helper container) sees it.</param>
	/// <returns>The argv.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="topologyPath"/> is <see langword="null"/>, empty, or whitespace.</exception>
	public static IReadOnlyList<string> BuildDeploy(string topologyPath)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(topologyPath);
		return ["deploy", "-t", topologyPath];
	}

	/// <summary>
	/// Builds the argv for <c>containerlab destroy -t &lt;path&gt; --cleanup</c>.
	/// </summary>
	/// <param name="topologyPath">The topology file path, as containerlab (running inside the helper container) sees it.</param>
	/// <returns>The argv.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="topologyPath"/> is <see langword="null"/>, empty, or whitespace.</exception>
	/// <remarks><c>--cleanup</c> is always appended: destroying a lab without removing its generated lab directory would leak files under the shared workdir that only a privileged exec against the daemon's filesystem could remove later.</remarks>
	public static IReadOnlyList<string> BuildDestroy(string topologyPath)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(topologyPath);
		return ["destroy", "-t", topologyPath, "--cleanup"];
	}

	/// <summary>
	/// Builds the argv for <c>containerlab inspect -t &lt;path&gt; --format json</c>.
	/// </summary>
	/// <param name="topologyPath">The topology file path, as containerlab (running inside the helper container) sees it.</param>
	/// <returns>The argv.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="topologyPath"/> is <see langword="null"/>, empty, or whitespace.</exception>
	public static IReadOnlyList<string> BuildInspect(string topologyPath)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(topologyPath);
		return ["inspect", "-t", topologyPath, "--format", "json"];
	}

	/// <summary>
	/// Builds the argv for <c>containerlab exec -t &lt;path&gt; --label clab-node-name=&lt;node&gt; --cmd "&lt;command&gt;" --format json</c>.
	/// </summary>
	/// <param name="topologyPath">The topology file path, as containerlab (running inside the helper container) sees it.</param>
	/// <param name="nodeName">The bare topology node name to target, via containerlab's own auto-injected <c>clab-node-name</c> label.</param>
	/// <param name="command">The command to run inside the node, passed through verbatim as a single argv element (not shell-quoted by this method).</param>
	/// <returns>The argv.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="topologyPath"/>, <paramref name="nodeName"/>, or <paramref name="command"/> is <see langword="null"/>, empty, or whitespace.</exception>
	/// <remarks>
	/// The <c>-t</c> topology scope is required, not optional: containerlab's own docs confirm <c>exec</c> needs a topology file, labels, or both, and omitting
	/// <c>-t</c> while relying on <c>--label</c> alone would let <c>clab-node-name=&lt;node&gt;</c> match a same-named node in every other lab running on the same
	/// host, not just this one.
	/// </remarks>
	public static IReadOnlyList<string> BuildExec(string topologyPath, string nodeName, string command)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(topologyPath);
		ArgumentException.ThrowIfNullOrWhiteSpace(nodeName);
		ArgumentException.ThrowIfNullOrWhiteSpace(command);

		return ["exec", "-t", topologyPath, "--label", $"clab-node-name={nodeName}", "--cmd", command, "--format", "json"];
	}

	/// <summary>
	/// Builds the argv for <c>containerlab tools netem set -n &lt;node-ref&gt; -i &lt;iface&gt; [--delay] [--jitter] [--loss] [--rate] [--corruption]</c>.
	/// </summary>
	/// <param name="prefix">The deployed topology's own container-name prefix, passed to <see cref="ResolveNetemNodeRef"/>.</param>
	/// <param name="labName">The resolved lab name, passed to <see cref="ResolveNetemNodeRef"/>.</param>
	/// <param name="nodeName">The bare topology node name, passed to <see cref="ResolveNetemNodeRef"/>.</param>
	/// <param name="interfaceName">The node interface to impair (for example <c>eth1</c>).</param>
	/// <param name="delay">The <c>--delay</c> value, or <see langword="null"/> to omit it. Passed through verbatim in whatever unit/format containerlab's own CLI expects (for example <c>100ms</c>) — not validated or converted by this method.</param>
	/// <param name="jitter">The <c>--jitter</c> value, or <see langword="null"/> to omit it. Passed through verbatim, like <paramref name="delay"/>.</param>
	/// <param name="lossPercent">The <c>--loss</c> percentage, or <see langword="null"/> to omit it. Formatted with <see cref="CultureInfo.InvariantCulture"/>.</param>
	/// <param name="rate">The <c>--rate</c> value, or <see langword="null"/> to omit it. Passed through verbatim, like <paramref name="delay"/>.</param>
	/// <param name="corruptionPercent">The <c>--corruption</c> percentage, or <see langword="null"/> to omit it. Formatted with <see cref="CultureInfo.InvariantCulture"/>.</param>
	/// <returns>The argv.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="labName"/>, <paramref name="nodeName"/>, or <paramref name="interfaceName"/> is <see langword="null"/>, empty, or whitespace.</exception>
	/// <remarks>
	/// The exact unit/format containerlab's CLI expects for <paramref name="delay"/>, <paramref name="jitter"/>, and <paramref name="rate"/> was not exercised by
	/// the early Docker spike; this method forwards whatever string the caller supplies without validating or converting it.
	/// </remarks>
	public static IReadOnlyList<string> BuildNetemSet(
		string? prefix,
		string labName,
		string nodeName,
		string interfaceName,
		string? delay = null,
		string? jitter = null,
		double? lossPercent = null,
		string? rate = null,
		double? corruptionPercent = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(interfaceName);

		List<string> argv = ["tools", "netem", "set", "-n", ResolveNetemNodeRef(prefix, labName, nodeName), "-i", interfaceName];
		if (!string.IsNullOrWhiteSpace(delay))
		{
			argv.Add("--delay");
			argv.Add(delay);
		}

		if (!string.IsNullOrWhiteSpace(jitter))
		{
			argv.Add("--jitter");
			argv.Add(jitter);
		}

		if (lossPercent is { } loss)
		{
			argv.Add("--loss");
			argv.Add(loss.ToString(CultureInfo.InvariantCulture));
		}

		if (!string.IsNullOrWhiteSpace(rate))
		{
			argv.Add("--rate");
			argv.Add(rate);
		}

		if (corruptionPercent is { } corruption)
		{
			argv.Add("--corruption");
			argv.Add(corruption.ToString(CultureInfo.InvariantCulture));
		}

		return argv;
	}

	/// <summary>
	/// Builds the argv for <c>containerlab tools netem reset -n &lt;node-ref&gt; -i &lt;iface&gt;</c>.
	/// </summary>
	/// <param name="prefix">The deployed topology's own container-name prefix, passed to <see cref="ResolveNetemNodeRef"/>.</param>
	/// <param name="labName">The resolved lab name, passed to <see cref="ResolveNetemNodeRef"/>.</param>
	/// <param name="nodeName">The bare topology node name, passed to <see cref="ResolveNetemNodeRef"/>.</param>
	/// <param name="interfaceName">The node interface to reset.</param>
	/// <returns>The argv.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="labName"/>, <paramref name="nodeName"/>, or <paramref name="interfaceName"/> is <see langword="null"/>, empty, or whitespace.</exception>
	public static IReadOnlyList<string> BuildNetemReset(string? prefix, string labName, string nodeName, string interfaceName)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(interfaceName);
		return ["tools", "netem", "reset", "-n", ResolveNetemNodeRef(prefix, labName, nodeName), "-i", interfaceName];
	}

	/// <summary>
	/// Resolves the <c>-n</c> node reference for <c>containerlab tools netem set|reset</c>.
	/// </summary>
	/// <param name="prefix">
	/// The deployed topology's own container-name prefix (<see cref="GoldBull.ContainerLab.Topology.ContainerLabTopology.Prefix"/>), or
	/// <see langword="null"/> to use containerlab's own default (<c>"clab"</c>) — the same default containerlab itself applies when a topology does not
	/// set one.
	/// </param>
	/// <param name="labName">The resolved lab name.</param>
	/// <param name="nodeName">The bare topology node name.</param>
	/// <returns>The node reference string to pass as <c>-n</c>.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="labName"/> or <paramref name="nodeName"/> is <see langword="null"/>, empty, or whitespace.</exception>
	/// <remarks>
	/// <para>
	/// CONFIRMED against the real pinned image, captured twice (independent Docker-gated runs, identical result both times): <c>-n</c> on
	/// <c>tools netem set|reset</c> resolves directly against the Docker daemon as a literal container reference, unlike <c>exec</c>'s own topology/label-aware
	/// <c>--label clab-node-name=&lt;node&gt;</c> lookup. The bare topology node name fails every time (<code>Error response from daemon: No such container:
	/// n1.</code>, exit code 1); the full <c>&lt;prefix&gt;-&lt;lab&gt;-&lt;node&gt;</c> container name succeeds (exit code 0, impairment table printed). This
	/// method therefore returns <c>$"{prefix ?? "clab"}-{labName}-{nodeName}"</c>.
	/// </para>
	/// <para>
	/// <paramref name="prefix"/> is threaded through from the deployed topology's own resolved <c>Prefix</c> (<see cref="DeployedContainerLab"/> tracks it
	/// alongside the resolved lab name), so a topology with a custom, non-default prefix resolves the correct container reference here, the same way
	/// <c>ContainerLabEnvironment.ConfirmNodesReportedAsync</c> already does.
	/// </para>
	/// </remarks>
	internal static string ResolveNetemNodeRef(string? prefix, string labName, string nodeName)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(labName);
		ArgumentException.ThrowIfNullOrWhiteSpace(nodeName);
		return $"{prefix ?? "clab"}-{labName}-{nodeName}";
	}
}
