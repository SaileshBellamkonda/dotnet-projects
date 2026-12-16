// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// One platform of the PortDown simulation matrix: its device type, the names of the port under test, the commands the flow sends, and the expectations that differ by
/// platform. It is theory data (a test receives the <see cref="Key"/> and looks the case up), modelled on <c>ConfigCase</c>.
/// </summary>
/// <remarks>
/// <para>
/// The command templates are copies of the built-in port-state profiles of <c>NetTiller.Profiles</c>, the profiles the <c>Port/Profile</c> step serves to the flow, written out here so that what the simulation
/// expects does not follow the code under test: a change to a profile fails the rows of the platform that changed, which is the point.
/// </para>
/// <para>
/// To add a platform: add a <see cref="PortDialect"/> member, an arm in <see cref="PortStatusRenderer"/> (its wording, including "not found") and in <c>SimulatedPortDevices.CreateScript</c>
/// (the transcript simulator that plays it), a new syntax to <see cref="PortConfigLine"/> if its configuration lines are not one of the known shapes, and one entry in <see cref="All"/>.
/// Then name its key in the <c>Platforms</c> of a test class: a new class deriving from <c>PortDownSimulatedBounceTests</c> (every scenario of the matrix) or <c>PortDownSimulatedCoreTests</c> (the
/// vendor-dependent scenarios only, for a platform whose driver is slow), with the extra theories its capabilities call for. <c>PortSimulationTests</c> fails when a case is run by no class, and
/// when a case is run by more than one.
/// </para>
/// </remarks>
internal sealed partial record PortPlatformCase
{
	private static readonly Lazy<IReadOnlyList<PortPlatformCase>> _all = new(Build);

	/// <summary>Gets the device type the target names, which is also the key of the case.</summary>
	public required string DeviceType { get; init; }

	/// <summary>Gets the CLI dialect.</summary>
	public required PortDialect Dialect { get; init; }

	/// <summary>Gets the full name of the port under test, as the platform prints it.</summary>
	public required string LongName { get; init; }

	/// <summary>Gets an abbreviation of <see cref="LongName"/> the platform accepts and resolves to it, or <see langword="null"/> when there is none (a physical Junos port, VyOS, Linux).</summary>
	public string? ShortName { get; init; }

	/// <summary>Gets a port name that the built-in deny list protects (management, loopback), which the device has and which is down.</summary>
	public required string ProtectedName { get; init; }

	/// <summary>Gets a name no port of the device has.</summary>
	public required string MissingName { get; init; }

	/// <summary>Gets the status command, with <c>{0}</c> for the interface.</summary>
	public required string StatusCommand { get; init; }

	/// <summary>Gets the diagnostic commands the flow runs, with <c>{0}</c> for the interface; the first is the status command.</summary>
	public required IReadOnlyList<string> DiagnosticCommands { get; init; }

	/// <summary>Gets the lines that shut an interface down, with <c>{0}</c> for the interface; empty when PortDown only diagnoses the platform.</summary>
	public IReadOnlyList<string> ShutdownLines { get; init; } = [];

	/// <summary>Gets the lines that bring an interface up again, with <c>{0}</c> for the interface; empty when PortDown only diagnoses the platform.</summary>
	public IReadOnlyList<string> NoShutdownLines { get; init; } = [];

	/// <summary>Gets whether a change is only a candidate until a <c>commit</c> activates it.</summary>
	public bool CommitModel { get; init; }

	/// <summary>Gets whether the platform has no bounce without an allow pattern (Linux).</summary>
	public bool NeedsAllow { get; init; }

	/// <summary>Gets whether the platform shares its candidate configuration and so needs the explicit opt-in to commit (Junos).</summary>
	public bool NeedsOptIn { get; init; }

	/// <summary>Gets whether PortDown remediates the platform (<see langword="false"/>: it only diagnoses PAN-OS and Fortinet).</summary>
	public bool SupportsRemediation { get; init; } = true;

	/// <summary>Gets whether the platform has an err-disabled state its profile recognises.</summary>
	public bool HasErrDisabled { get; init; }

	/// <summary>
	/// Gets whether the driver enters the platform's configuration-mode wrapper in every session, whatever the session does (the ASA driver enters configuration mode to set the terminal
	/// width, the Linux driver runs <c>sudo -s</c>), so that entering it says nothing about a change.
	/// </summary>
	public bool EntersWrapperInEverySession { get; init; }

	/// <summary>Gets whether the case only repeats another case's profile under an alias device type; its rows are limited to the one scenario that proves the alias.</summary>
	public bool IsAlias { get; init; }

	/// <summary>Gets the command that detects the device type, or <see langword="null"/> when the simulator does not answer one.</summary>
	public string? DetectCommand { get; init; }

	/// <summary>Gets what the simulator prints for <see cref="DetectCommand"/>.</summary>
	public IReadOnlyList<string> DetectOutput { get; init; } = [];

	/// <summary>Gets the error code a refused shutdown line ends the bounce with.</summary>
	public string RejectedShutdownErrorCode { get; init; } = DeviceErrorCodes.CONFIG_REJECTED;

	/// <summary>
	/// Gets whether a refused shutdown line leaves the bounce for an operator. A platform that rolls the refusal back in the same session (IOS-like), a commit-model platform whose
	/// refused line was the only line sent (Junos, VyOS: nothing earlier can be on the device), and a commit-model platform whose private candidate is discarded when the session
	/// ends (IOS XR, VRPv8, even though <c>interface X</c> was accepted before the refused line: it went into a candidate that is gone, which the worker reports as a retained count of
	/// zero) do not; the default is <see langword="false"/>, and a platform would set it only if a refused line could leave part of the change on the device (see <c>ConfigPushPolicy</c>).
	/// </summary>
	public bool RejectedShutdownRequiresOperator { get; init; }

	/// <summary>Gets a value indicating whether the simulated device takes options after the account name at login (RouterOS), which the driver of the platform appends; the default is <see langword="false"/>.</summary>
	public bool AcceptsLoginOptions { get; init; }

	/// <summary>Gets every case, aliases included.</summary>
	public static IReadOnlyList<PortPlatformCase> All => _all.Value;

	/// <summary>Gets the key of the case, which names a theory row.</summary>
	public string Key => DeviceType;

	/// <summary>Gets the Linux name the port under test has in the interface state.</summary>
	public string LinuxName => Dialect is PortDialect.VyOs or PortDialect.Linux ? LongName : "eth1";

	/// <summary>Gets the Linux name of the protected port in the interface state.</summary>
	public string ProtectedLinuxName => Dialect is PortDialect.VyOs or PortDialect.Linux ? ProtectedName : "eth0";

	/// <summary>Gets whether the profile reads the device's own name for an interface from the status output.</summary>
	public bool ReportsDeviceName => Dialect is not (PortDialect.VyOs or PortDialect.Linux or PortDialect.PaloAlto or PortDialect.Fortinet or PortDialect.RouterOs);

	/// <summary>
	/// Gets the lines <c>/system resource print without-paging</c> printed on a real RouterOS 7.23.8 at the sized login (every line padded with spaces to the same width), without the echo of the command and the prompt.
	/// unverified: not captured at the login without options, which is the login of a detection session (it uses the generic device type); the lines are under 80 columns, so the wrap at 80 columns that the login
	/// without options shows for long lines would not apply to them.
	/// </summary>
	/// <returns>The lines of the listing.</returns>
	private static string[] RouterOsResourceLines()
	{
		string capture = MikroTikCaptures.SizedSystemResourcePrintWithoutPaging;
		int start = capture.IndexOf("\r\n", StringComparison.Ordinal) + "\r\n".Length;
		int end = capture.LastIndexOf("\r\n\r\r\r\u001b[9999B", StringComparison.Ordinal);
		return [.. capture[start..end].TrimStart('\r').Split("\r\n")];
	}

	/// <summary>Gets the case of a device type.</summary>
	/// <param name="deviceType">The device type, which is the key.</param>
	/// <returns>The case.</returns>
	public static PortPlatformCase For(string deviceType) =>
		All.FirstOrDefault(candidate => string.Equals(candidate.DeviceType, deviceType, StringComparison.Ordinal))
		?? throw new ArgumentOutOfRangeException(nameof(deviceType), deviceType, "No port platform case for this device type.");

	/// <summary>Gets the keys of the cases that satisfy a condition, as theory data (aliases are left out unless the condition asks for them).</summary>
	/// <param name="condition">The condition.</param>
	/// <returns>The theory data.</returns>
	public static TheoryData<string> Keys(Func<PortPlatformCase, bool> condition)
	{
		ArgumentNullException.ThrowIfNull(condition);

		return [.. All.Where(condition).Select(static candidate => candidate.Key)];
	}

	/// <summary>Renders a template for an interface name.</summary>
	/// <param name="template">The template, with <c>{0}</c> for the interface.</param>
	/// <param name="name">The interface name.</param>
	/// <returns>The command or line.</returns>
	public static string Render(string template, string name)
	{
		ArgumentNullException.ThrowIfNull(template);
		ArgumentNullException.ThrowIfNull(name);

		return template.Replace("{0}", name, StringComparison.Ordinal);
	}

	/// <summary>Renders the diagnostic commands for an interface name.</summary>
	/// <param name="name">The interface name.</param>
	/// <returns>The commands, in the order the flow runs them.</returns>
	public IReadOnlyList<string> Diagnostics(string name) => [.. DiagnosticCommands.Select(template => Render(template, name))];

	/// <summary>Renders the lines of a complete bounce for an interface name: the shutdown lines, then the lines that undo them.</summary>
	/// <param name="name">The interface name.</param>
	/// <returns>The lines, in order.</returns>
	public IReadOnlyList<string> Bounce(string name) => [.. ShutdownLines.Select(template => Render(template, name)), .. NoShutdownLines.Select(template => Render(template, name))];

	/// <summary>Gets the shutdown line a refusal strikes (the last of the shutdown lines: <c>shutdown</c>, or the one <c>set ... disable</c>).</summary>
	public string RejectedShutdownLine => Render(ShutdownLines[^1], LongName);

	/// <inheritdoc/>
	public override string ToString() => Key;

	private static IReadOnlyList<string> HuaweiDiagnostics { get; } =
	[
		"display interface {0}",
		"display interface description {0}",
		"display transceiver interface {0} verbose",
		"display poe power-state interface {0}",
		"display lldp neighbor interface {0}",
		"display logbuffer | include {0}",
	];
}
