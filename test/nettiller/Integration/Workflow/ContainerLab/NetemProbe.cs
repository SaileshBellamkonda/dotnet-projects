// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.ContainerLab.Exceptions;
using GoldBull.ContainerLab.Netem;

namespace GoldBull.Integration.NetTiller.ContainerLab;

/// <summary>
/// Tells whether the host's kernel can really impair a lab link with <c>netem</c>. A containerlab link impairment is a kernel qdisc (<c>sch_netem</c>), not something the library or Docker provides, so a host without
/// the module (a WSL2 kernel that has not loaded it, for one) cannot run a netem test at all. That is a capability of the machine, not a Docker problem, so the netem tests SKIP, with a reason that names what was probed.
/// </summary>
/// <remarks>
/// <para>
/// The probe is three observations on one link, in this order, and the first that fails is the reason: (1) <c>containerlab tools netem set --delay</c> succeeds; (2) <c>tc qdisc show</c> inside the node lists a
/// <c>netem</c> qdisc, when the node image ships <c>tc</c> at all (the OpenSSH and Alpine images do not, and then the listing is not part of the evidence); (3) a <c>ping</c> across the link measurably slows down: its
/// average round trip rises by at least half the delay. The impairment is always reset afterwards.
/// </para>
/// </remarks>
internal static class NetemProbe
{
	/// <summary>The delay the probe applies, as <c>containerlab tools netem set --delay</c> spells it.</summary>
	public const string PROBE_DELAY = "200ms";

	/// <summary>The probe delay in milliseconds.</summary>
	public const int PROBE_DELAY_MILLISECONDS = 200;

	private static readonly Regex _summary = new(
		@"(?:round-trip|rtt)\s+min/avg/max(?:/mdev)?\s*=\s*(?<min>\d+(?:\.\d+)?)/(?<avg>\d+(?:\.\d+)?)/(?<max>\d+(?:\.\d+)?)",
		RegexOptions.CultureInvariant,
		TimeSpan.FromSeconds(1));

	/// <summary>Reads the average round-trip time from the summary line of <c>ping</c>: BusyBox prints <c>round-trip min/avg/max = a/b/c ms</c>, iputils <c>rtt min/avg/max/mdev = a/b/c/d ms</c>.</summary>
	/// <param name="pingOutput">The output of <c>ping -c N</c>.</param>
	/// <returns>The average in milliseconds, or <see langword="null"/> when there is no summary line (every probe was lost).</returns>
	public static double? ParseAverageRoundTripMilliseconds(string? pingOutput)
	{
		if (string.IsNullOrEmpty(pingOutput))
		{
			return null;
		}

		Match match = _summary.Match(pingOutput);
		return match.Success ? double.Parse(match.Groups["avg"].Value, CultureInfo.InvariantCulture) : null;
	}

	/// <summary>Decides whether a round trip measurably rose because of a delay: by at least half of it.</summary>
	/// <param name="baselineMilliseconds">The average round trip before the delay.</param>
	/// <param name="impairedMilliseconds">The average round trip with the delay applied.</param>
	/// <param name="delayMilliseconds">The delay that was applied.</param>
	/// <returns><see langword="true"/> when the impaired average is at least the baseline plus half the delay.</returns>
	public static bool RoundTripRose(double baselineMilliseconds, double impairedMilliseconds, int delayMilliseconds) =>
		impairedMilliseconds >= baselineMilliseconds + (delayMilliseconds / 2.0);

	/// <summary>Collapses every run of white space (containerlab pads its error text with long runs of it) to one space, so a skip reason reads as one line.</summary>
	/// <param name="text">The text.</param>
	/// <returns>The text with single spaces, trimmed.</returns>
	internal static string Compact(string text) => Regex.Replace(text, @"\s+", " ", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)).Trim();

	/// <summary>Measures the average round trip of three pings from one node to an address.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="node">The node that pings.</param>
	/// <param name="address">The address pinged.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>The average in milliseconds, or <see langword="null"/> when no reply came back.</returns>
	public static async Task<double?> MeasureAsync(DeployedContainerLab lab, string node, string address, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(lab);

		ContainerLabExecResult ping = await lab.ExecAsync(node, $"ping -c 3 -W 5 {address}", cancellationToken).ConfigureAwait(false);
		return ParseAverageRoundTripMilliseconds(ping.Stdout + ping.Stderr);
	}

	/// <summary>
	/// Runs the probe on one link of a lab (see the remarks of the type) and always resets the impairment.
	/// </summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="impairedNode">The node whose interface is impaired (its egress is delayed).</param>
	/// <param name="impairedInterface">The interface that is impaired.</param>
	/// <param name="pingFrom">The node that pings across the link.</param>
	/// <param name="pingTo">The address pinged: the other end of the link.</param>
	/// <param name="cancellationToken">A token that abandons the probe.</param>
	/// <returns><see langword="null"/> when the link can be impaired; otherwise the reason it cannot, naming what was observed.</returns>
	public static async Task<string?> ProbeAsync(DeployedContainerLab lab, string impairedNode, string impairedInterface, string pingFrom, string pingTo, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(lab);

		double? baseline = await MeasureAsync(lab, pingFrom, pingTo, cancellationToken).ConfigureAwait(false);
		if (baseline is null)
		{
			Assert.Fail($"The netem probe could not measure the round trip of an unimpaired link: `ping -c 3 {pingTo}` inside {pingFrom} printed no summary line. The data link itself is broken, which is a failure, not a missing capability.");
		}

		try
		{
			try
			{
				await lab.SetNetemAsync(impairedNode, impairedInterface, new ContainerLabNetemOptions { Delay = PROBE_DELAY }, cancellationToken).ConfigureAwait(false);
			}
			catch (ContainerLabException exception)
			{
				return $"Link impairment is not available on this host (its kernel probably has no sch_netem): `containerlab tools netem set --delay {PROBE_DELAY}` on {impairedNode}:{impairedInterface} failed: {Compact(exception.Message)}";
			}

			ContainerLabExecResult qdiscs = await lab.ExecAsync(impairedNode, $"tc qdisc show dev {impairedInterface}", cancellationToken).ConfigureAwait(false);
			bool tcAvailable = qdiscs.ExitCode == 0;
			if (tcAvailable && !qdiscs.Stdout.Contains("netem", StringComparison.Ordinal))
			{
				return $"`containerlab tools netem set --delay {PROBE_DELAY}` on {impairedNode}:{impairedInterface} succeeded but `tc qdisc show dev {impairedInterface}` inside {impairedNode} lists no netem qdisc: {Compact(qdiscs.Stdout)}";
			}

			double? impaired = await MeasureAsync(lab, pingFrom, pingTo, cancellationToken).ConfigureAwait(false);
			if (impaired is null || !RoundTripRose(baseline.Value, impaired.Value, PROBE_DELAY_MILLISECONDS))
			{
				string qdiscNote = tcAvailable ? "the netem qdisc is listed" : "tc is not in the node image, so the qdisc listing was not checked";
				string measured = impaired is null ? "no reply came back" : $"{impaired.Value:F1} ms";
				return $"A {PROBE_DELAY} netem delay on {impairedNode}:{impairedInterface} did not slow the link ({qdiscNote}): `ping -c 3 {pingTo}` inside {pingFrom} averaged {baseline.Value:F1} ms before and {measured} with the delay applied.";
			}

			return null;
		}
		finally
		{
			try
			{
				await lab.ResetNetemAsync(impairedNode, impairedInterface, CancellationToken.None).ConfigureAwait(false);
			}
			catch (ContainerLabException)
			{
				// Nothing was impaired (the set failed), so there is nothing to reset.
			}
		}
	}
}
