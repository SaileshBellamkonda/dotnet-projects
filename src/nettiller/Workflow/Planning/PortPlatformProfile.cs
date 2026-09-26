// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Planning;

/// <summary>
/// Describes how one platform reports and changes an interface's administrative and operational state: the compiled form, for the planners, of the <see cref="PortProfileV2"/> data that the port profile step returns.
/// </summary>
/// <remarks>
/// <para>
/// The workflow builds the profile of a run from the data of the step with <see cref="TryCreate"/>, once per run: the command templates become functions of the interface name, and the name expression is compiled. Nothing is
/// shared between runs, so a profile is as deterministic as the recorded data it is made from.
/// </para>
/// <para>
/// Every pattern here is evaluated by <see cref="PatternEvaluator"/> (case-sensitive, <c>RegexOptions.Multiline</c>, the
/// linear-time engine), so backreferences, lookarounds, atomic groups, balancing groups, and conditionals are not
/// supported. Every command is a function of the interface name only, and <see cref="PortDownInputValidation"/> checks
/// that name against a strict, injection-safe grammar before it ever reaches one, so a command can never carry anything
/// but a validated interface name.
/// </para>
/// </remarks>
internal sealed record PortPlatformProfile(
	Func<string, string> StatusCommand,
	IReadOnlyList<Func<string, string>> DiagnosticCommands,
	IReadOnlyList<Func<string, string>> ShutdownCommands,
	IReadOnlyList<Func<string, string>> NoShutdownCommands,
	IReadOnlyList<string> AdminDownPatterns,
	IReadOnlyList<string> OperUpPatterns,
	IReadOnlyList<string> ErrDisabledPatterns,
	IReadOnlyList<string> NotFoundPatterns)
{
	// The linear-time engine and no match timeout, like PatternEvaluator: the name is read in the workflow body, where a timeout is a wall-clock decision that two replays of the same
	// history could take differently. The patterns are written for that engine (no backreference, lookaround, atomic group, balancing group or conditional).
	private const RegexOptions NAME_OPTIONS = RegexOptions.Multiline | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking;

	/// <summary>
	/// Gets the patterns that say the interface is administratively up and its link is down.
	/// </summary>
	/// <value>
	/// Empty by default, which means that the platform never reports <see cref="PortState.OperDown"/>. A state is only ever reported from a positive match: an output that matches none of the patterns of a
	/// platform is <see cref="PortState.Unknown"/> (see <see cref="PortStateClassifier"/>), so a platform that cannot say that a link is down has no entry here, and a platform whose output says it must be
	/// matched by a pattern that cannot match the output of a link that is up (the classifier answers <see cref="PortState.Unknown"/> when both match).
	/// </value>
	public IReadOnlyList<string> OperDownPatterns { get; init; } = [];

	/// <summary>Gets the regular expression that reads the interface's full name from the status output.</summary>
	/// <value>A regular expression with a <c>name</c> group, or <see langword="null"/> when the platform's status output does not lead with the interface name.</value>
	public Regex? NameRegex { get; init; }

	/// <summary>Gets whether a change on this platform must be committed to take effect.</summary>
	public bool CommitAfter { get; init; }

	/// <summary>
	/// Gets whether the platform's candidate configuration is shared between sessions (Junos, PAN-OS), so committing it
	/// can commit someone else's pending, unrelated change too.
	/// </summary>
	public bool SharedCandidate { get; init; }

	/// <summary>Gets whether remediation on this platform needs an interface name that explicitly matches an allow pattern (Linux).</summary>
	public bool RequiresExplicitAllow { get; init; }

	/// <summary>
	/// Gets patterns for the names of this platform's management interface, which carries the SSH session and must not be bounced by mistake.
	/// </summary>
	/// <value>
	/// Empty by default. They are checked like <see cref="PortDownPolicy"/>'s built-in deny list (case-insensitive, linear-time, and only while
	/// <see cref="PortDownInputV2.UseBuiltInDenyList"/> is on), but only for this platform: a name such as <c>eth0</c> is a management port on one platform and an
	/// ordinary data port on another (Linux, VyOS), so it cannot go into the platform-independent list.
	/// </value>
	public IReadOnlyList<string> ManagementInterfacePatterns { get; init; } = [];

	/// <summary>
	/// Gets whether this profile's shutdown and no-shutdown commands and state patterns are trusted enough to send.
	/// </summary>
	/// <value>
	/// <see langword="true"/> (the default) for every platform whose commands and patterns follow a well-documented, stable CLI
	/// convention. <see langword="false"/> for a platform (Palo Alto PAN-OS, Fortinet) whose exact interface link-state commands are
	/// not verified against a real device: diagnosis still runs, but remediation is refused.
	/// </value>
	public bool SupportsRemediation { get; init; } = true;

	/// <summary>Gets whether a status read that prints nothing at all means that the device has no such interface.</summary>
	/// <value><see langword="false"/> by default: empty output is <see cref="PortState.Unknown"/> (see <see cref="PortStateClassifier"/>). <see langword="true"/> for a platform whose status read answers a missing interface with nothing (RouterOS).</value>
	public bool EmptyReplyIsNotFound { get; init; }

	/// <summary>
	/// Builds the compiled profile of a run from the data that the port profile step returned.
	/// </summary>
	/// <param name="profile">The data.</param>
	/// <param name="created">Receives the profile; <see langword="null"/> when the data cannot be used.</param>
	/// <param name="error">Receives a message that names what is wrong, without the text of a pattern; <see langword="null"/> when the profile was created.</param>
	/// <returns><see langword="true"/> when the profile was created.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="profile"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// A command template becomes a function of the interface name by a plain, ordinal replacement of <see cref="PortProfileV2.INTERFACE_PLACEHOLDER"/>. The name expression is compiled with the linear-time engine, anchors at every line, the invariant
	/// culture and no match timeout, exactly like the patterns of the planners. The state patterns are checked here with that engine, and so are the management interface patterns, so that a pattern the engine cannot compile ends the run
	/// with a message instead of failing in the middle of a decision. The data is refused when it has no status command, a pattern does not compile, or a state or management pattern is <see langword="null"/> or blank (a blank expression
	/// matches any output). A worker validates the descriptor it takes the data from, so this is
	/// the defence of the workflow against data it did not make.
	/// </para>
	/// </remarks>
	public static bool TryCreate(PortProfileV2 profile, [NotNullWhen(true)] out PortPlatformProfile? created, [NotNullWhen(false)] out string? error)
	{
		ArgumentNullException.ThrowIfNull(profile);

		created = null;
		error = FindProblem(profile);
		if (error is not null)
		{
			return false;
		}

		created = new PortPlatformProfile(
			StatusCommand: Template(profile.StatusCommand),
			DiagnosticCommands: Templates(profile.DiagnosticCommands),
			ShutdownCommands: Templates(profile.ShutdownCommands),
			NoShutdownCommands: Templates(profile.NoShutdownCommands),
			AdminDownPatterns: [.. profile.AdminDownPatterns],
			OperUpPatterns: [.. profile.OperUpPatterns],
			ErrDisabledPatterns: [.. profile.ErrDisabledPatterns],
			NotFoundPatterns: [.. profile.NotFoundPatterns])
		{
			OperDownPatterns = [.. profile.OperDownPatterns],
			NameRegex = string.IsNullOrEmpty(profile.NamePattern) ? null : new Regex(profile.NamePattern, NAME_OPTIONS, Regex.InfiniteMatchTimeout),
			CommitAfter = profile.CommitAfter,
			SharedCandidate = profile.SharedCandidate,
			RequiresExplicitAllow = profile.RequiresExplicitAllow,
			ManagementInterfacePatterns = [.. profile.ManagementInterfacePatterns],
			SupportsRemediation = profile.SupportsRemediation,
			EmptyReplyIsNotFound = profile.EmptyReplyIsNotFound,
		};
		error = null;
		return true;
	}

	private static Func<string, string> Template(string template)
		=> name => template.Replace(PortProfileV2.INTERFACE_PLACEHOLDER, name, StringComparison.Ordinal);

	private static Func<string, string>[] Templates(IReadOnlyList<string> templates)
	{
		Func<string, string>[] functions = new Func<string, string>[templates.Count];
		for (int index = 0; index < functions.Length; index++)
		{
			functions[index] = Template(templates[index]);
		}

		return functions;
	}

	private static string? FindProblem(PortProfileV2 profile)
	{
		if (string.IsNullOrWhiteSpace(profile.StatusCommand))
		{
			return "The port profile has no status command.";
		}

		(string Name, IReadOnlyList<string> Patterns)[] lists =
		[
			(nameof(PortProfileV2.AdminDownPatterns), profile.AdminDownPatterns),
			(nameof(PortProfileV2.OperUpPatterns), profile.OperUpPatterns),
			(nameof(PortProfileV2.OperDownPatterns), profile.OperDownPatterns),
			(nameof(PortProfileV2.ErrDisabledPatterns), profile.ErrDisabledPatterns),
			(nameof(PortProfileV2.NotFoundPatterns), profile.NotFoundPatterns),
			(nameof(PortProfileV2.ManagementInterfacePatterns), profile.ManagementInterfacePatterns),
		];
		foreach ((string name, IReadOnlyList<string> patterns) in lists)
		{
			// A blank expression matches any output, so it would classify every interface as the state of its list.
			for (int index = 0; patterns is not null && index < patterns.Count; index++)
			{
				if (string.IsNullOrWhiteSpace(patterns[index]))
				{
					return string.Create(CultureInfo.InvariantCulture, $"The port profile {name} pattern #{index} must not be blank.");
				}
			}

			if (!PatternEvaluator.TryValidate(patterns, $"port profile {name}", out string? error))
			{
				return error;
			}
		}

		return PatternEvaluator.TryValidate([profile.NamePattern], "port profile name", out string? nameError) ? null : nameError;
	}
}
