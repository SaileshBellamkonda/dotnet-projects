// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Live;

/// <summary>
/// One interface as <c>ip -o link show</c> printed it: its name, its index, the flags between the angle brackets, and the line itself.
/// </summary>
/// <param name="Index">The kernel's index of the interface.</param>
/// <param name="Name">The name of the interface, without the <c>@peer</c> suffix a veth end carries.</param>
/// <param name="Flags">The flags of the <c>&lt;...&gt;</c> list, for example <c>BROADCAST</c>, <c>UP</c>, <c>LOWER_UP</c>, <c>NO-CARRIER</c>.</param>
/// <param name="RawLine">The line as printed (without its terminator).</param>
internal sealed record KernelLinkEntry(int Index, string Name, IReadOnlyList<string> Flags, string RawLine)
{
	/// <summary>Gets whether the interface is administratively up (the <c>UP</c> flag, which is not the <c>UP</c> inside <c>LOWER_UP</c>).</summary>
	public bool AdminUp => Flags.Contains("UP", StringComparer.Ordinal);

	/// <summary>Gets whether the interface has a carrier (the <c>LOWER_UP</c> flag): it is up and the link to its peer is up.</summary>
	public bool LowerUp => Flags.Contains("LOWER_UP", StringComparer.Ordinal);

	/// <summary>Gets the status the seam knows: the interface exists, and is administratively up and with a carrier or not.</summary>
	public InterfaceStatus Status => new(Exists: true, AdminUp, LowerUp);
}

/// <summary>
/// The pure parser behind <c>ContainerLabInterfaceState</c>: reads the one-line-per-interface form of <c>ip -o link show</c> (BusyBox <c>ip</c> and iproute2 print the same shape), and
/// turns one such line back into the lines <c>ip link show</c> prints for an interface.
/// </summary>
/// <remarks>
/// <para>
/// The format is <c>3766: eth1@if3765: &lt;BROADCAST,MULTICAST,UP,LOWER_UP,M-DOWN&gt; mtu 9500 qdisc noqueue state UP \    link/ether aa:c1:ab:89:cb:c5 brd ff:ff:ff:ff:ff:ff</c>. Everything the
/// seam needs is in the flag list: <c>UP</c> is the administrative state and <c>LOWER_UP</c> the carrier (an interface whose peer is down, or that is itself down, has no <c>LOWER_UP</c>; the peer
/// of a downed veth end reads <c>NO-CARRIER,...,UP</c>). The text that the tests of this parser pin it to was captured from a live containerlab node (BusyBox v1.36.1, Alpine 3.20).
/// </para>
/// </remarks>
internal static class IpLinkParser
{
	private static readonly Regex _line = new(
		@"^(?<index>\d+):\s+(?<name>[^\s:@]+)(?:@[^\s:]*)?:\s+<(?<flags>[^>]*)>",
		RegexOptions.CultureInvariant,
		TimeSpan.FromSeconds(2));

	/// <summary>Parses the output of <c>ip -o link show</c>; lines that are not an interface line (blank lines) are ignored.</summary>
	/// <param name="output">The standard output of the command.</param>
	/// <returns>The interfaces by name, in the order they were printed.</returns>
	public static IReadOnlyDictionary<string, KernelLinkEntry> Parse(string output)
	{
		ArgumentNullException.ThrowIfNull(output);

		Dictionary<string, KernelLinkEntry> entries = new(StringComparer.Ordinal);
		foreach (string line in output.Split('\n'))
		{
			string text = line.TrimEnd('\r');
			if (TryParseLine(text) is { } entry)
			{
				entries[entry.Name] = entry;
			}
		}

		return entries;
	}

	/// <summary>Parses one interface line of <c>ip -o link show</c>.</summary>
	/// <param name="line">The line, without its terminator.</param>
	/// <returns>The interface, or <see langword="null"/> when the line is not an interface line.</returns>
	public static KernelLinkEntry? TryParseLine(string line)
	{
		ArgumentNullException.ThrowIfNull(line);

		Match match = _line.Match(line);
		if (!match.Success)
		{
			return null;
		}

		string[] flags = match.Groups["flags"].Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		return new KernelLinkEntry(int.Parse(match.Groups["index"].Value, CultureInfo.InvariantCulture), match.Groups["name"].Value, flags, line);
	}

	/// <summary>
	/// Turns an interface line of <c>ip -o link show</c> into the lines <c>ip link show</c> prints for it: the one-line form joins the lines with a backslash, so each backslash starts a new line
	/// (the first line keeps the space that ends it, as the real command prints it).
	/// </summary>
	/// <param name="rawLine">The line, without its terminator.</param>
	/// <returns>The lines.</returns>
	public static IReadOnlyList<string> ToDisplayLines(string rawLine)
	{
		ArgumentNullException.ThrowIfNull(rawLine);

		return rawLine.Split('\\');
	}
}
