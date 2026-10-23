// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Live;

/// <summary>What a configuration line means for the interface table.</summary>
internal enum PortConfigKind
{
	/// <summary>The line means nothing to the table (a description, a mode change, a commit).</summary>
	None = 0,

	/// <summary>The line enters the configuration context of an interface (<c>interface Gi0/1</c>); the following lines apply to it.</summary>
	EntersInterface = 1,

	/// <summary>The line shuts the interface down.</summary>
	Shutdown = 2,

	/// <summary>The line brings the interface up.</summary>
	NoShutdown = 3,
}

/// <summary>One parsed configuration line.</summary>
/// <param name="Kind">What the line means.</param>
/// <param name="Name">The vendor name of the interface the line names; <see langword="null"/> when the line applies to the current context.</param>
internal readonly record struct PortConfigLine(PortConfigKind Kind, string? Name)
{
	private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(2);

	private static readonly Regex _interface = new(@"^interface\s+(?<name>\S+)$", RegexOptions.CultureInvariant, _timeout);

	private static readonly Regex _shutdown = new(@"^shutdown$", RegexOptions.CultureInvariant, _timeout);

	private static readonly Regex _noShutdown = new(@"^(?:no|undo)\s+shutdown$", RegexOptions.CultureInvariant, _timeout);

	private static readonly Regex _setDisable = new(@"^set\s+interfaces\s+(?:ethernet\s+)?(?<name>\S+)\s+disable$", RegexOptions.CultureInvariant, _timeout);

	private static readonly Regex _deleteDisable = new(@"^delete\s+interfaces\s+(?:ethernet\s+)?(?<name>\S+)\s+disable$", RegexOptions.CultureInvariant, _timeout);

	private static readonly Regex _ipLink = new(@"^ip\s+link\s+set\s+dev\s+(?<name>\S+)\s+(?<direction>down|up)$", RegexOptions.CultureInvariant, _timeout);

	private static readonly Regex _routerOsInterface = new(@"^/interface\s+(?<verb>disable|enable)\s+(?<name>\S+)$", RegexOptions.CultureInvariant, _timeout);

	private static readonly Regex _adminState = new(@"^set\s+/\s+interface\s+(?<name>\S+)\s+admin-state\s+(?<state>disable|enable)$", RegexOptions.CultureInvariant, _timeout);

	/// <summary>Parses a configuration line typed in configuration mode (or a Linux <c>ip link set</c> command).</summary>
	/// <param name="line">The line, as typed.</param>
	/// <returns>The meaning of the line.</returns>
	public static PortConfigLine Parse(string line)
	{
		ArgumentNullException.ThrowIfNull(line);

		string text = line.Trim();
		Match match = _interface.Match(text);
		if (match.Success)
		{
			return new PortConfigLine(PortConfigKind.EntersInterface, match.Groups["name"].Value);
		}

		if (_shutdown.IsMatch(text))
		{
			return new PortConfigLine(PortConfigKind.Shutdown, null);
		}

		if (_noShutdown.IsMatch(text))
		{
			return new PortConfigLine(PortConfigKind.NoShutdown, null);
		}

		match = _setDisable.Match(text);
		if (match.Success)
		{
			return new PortConfigLine(PortConfigKind.Shutdown, match.Groups["name"].Value);
		}

		match = _deleteDisable.Match(text);
		if (match.Success)
		{
			return new PortConfigLine(PortConfigKind.NoShutdown, match.Groups["name"].Value);
		}

		match = _adminState.Match(text);
		if (match.Success)
		{
			return new PortConfigLine(match.Groups["state"].Value == "disable" ? PortConfigKind.Shutdown : PortConfigKind.NoShutdown, match.Groups["name"].Value);
		}

		match = _routerOsInterface.Match(text);
		if (match.Success)
		{
			return new PortConfigLine(match.Groups["verb"].Value == "disable" ? PortConfigKind.Shutdown : PortConfigKind.NoShutdown, match.Groups["name"].Value);
		}

		match = _ipLink.Match(text);
		return match.Success
			? new PortConfigLine(match.Groups["direction"].Value == "down" ? PortConfigKind.Shutdown : PortConfigKind.NoShutdown, match.Groups["name"].Value)
			: default;
	}
}
