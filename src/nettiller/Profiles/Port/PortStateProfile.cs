// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

namespace GoldBull.NetTiller.Profiles.Port;

/// <summary>
/// How a platform reports the state of one interface and how it changes it: the commands that read the state, the lines that shut the interface down and bring it back, and the patterns that read the output.
/// </summary>
/// <remarks>
/// <para>
/// The profile is what the diagnosis and the remediation of a port that is down need to know about a platform, and nothing else. It is an <see cref="IPlatformExtension"/> held under the key <see cref="KEY"/>: a
/// driver that owns its descriptor puts one there with <see cref="PlatformDescriptor.WithExtension"/>, a package that does not attaches one to a platform of a registry with
/// <see cref="PortStateExtensions.AddPortStateProfile"/> or <see cref="PortStateExtensions.UpdatePortStateProfile"/>, and a reader asks for the profile of a device type with
/// <see cref="PortStateExtensions.GetPortStateProfile"/>. Like every other part of a <see cref="PlatformDescriptor"/> it is <b>pure data</b>: no delegate and no compiled <see cref="Regex"/>. A command is a
/// template with one placeholder, <see cref="INTERFACE_PLACEHOLDER"/>, that the reader replaces by the name of the interface (a plain replacement, nothing is evaluated), and a pattern is text that the reader
/// compiles with the linear-time engine, anchors at every line and the invariant culture. A platform with no profile is one whose interfaces the flow does not inspect.
/// </para>
/// <para>
/// <b>Commands</b> are a function of the interface name only. The flow checks the name against a strict, injection-safe grammar before it reaches a template, so a command never carries anything but a validated
/// interface name; <see cref="Validate"/> checks that each template is one line and that the ones that read the interface name it. The diagnostic commands only read (that each of them starts with a read-only verb and has none of the forms that change a
/// device, write a file or chain a command is a check of the tests of the platforms, not a rule of the profile), and they run as a batch that continues past a failure, so a command a model does not support fails in its own result without stopping the rest.
/// </para>
/// <para>
/// <b>Patterns</b> are evaluated case-sensitively (the management interface patterns are matched ignoring case) with the linear-time engine, anchors at every line and the invariant culture, so a backreference, a
/// lookaround, an atomic group, a balancing group and a conditional are not supported, and no match timeout, because the reader may be a replayed workflow body that must reach the same decision every time. A state
/// is only ever reported from a positive match: output that matches none of the patterns of a platform is unknown, so a platform that cannot say that a link is down lists no pattern for it.
/// </para>
/// <para>
/// <b>Aliases.</b> A profile belongs to a platform and so to its aliases. An alias that the profile does not apply to is named in <see cref="ExceptDeviceTypes"/> (the wireless controller <c>cisco_ioswlc</c> shares
/// the descriptor of Cisco IOS and has no profile). <see cref="PortStateExtensions.GetPortStateProfile"/> applies the exclusion.
/// </para>
/// <para>
/// <b>What is not here.</b> Whether a change takes effect only on a commit, and whether the candidate configuration is shared between sessions, follow from the commit model of the platform
/// (<see cref="PlatformDescriptor.Commit"/>); the reader derives them for the answer (<see cref="ResolvedPortStateProfile"/>), so a profile cannot contradict the descriptor it sits on.
/// </para>
/// <para>
/// <b>Equality.</b> A profile is immutable. Change one with a <see langword="with"/> expression. Collections are copied when they are assigned, so the list a creator keeps cannot change a profile afterwards, and two
/// profiles are equal when their members are equal, the lists compared by content and in order. A record compares a list by reference otherwise, and two plugins that attach equal data to one platform would be
/// reported as a conflict.
/// </para>
/// <para>
/// A pattern of the profile is checked with the linear-time engine, which is slow to construct (about a millisecond for each pattern), and every driver of a platform checks its descriptor when it is created. A
/// profile that was found valid is therefore remembered by instance, which is sound because a profile cannot change: a copy made with a <see langword="with"/> expression is another instance and is checked again.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
[SuppressMessage("Naming", "CA1708:Identifiers should differ by more than case", Justification = "KEY is the constant of the repository's UPPER_SNAKE_CASE rule and Key is the member that IPlatformExtension requires; the second returns the first.")]
public sealed record PortStateProfile : IPlatformExtension
{
	/// <summary>The key the profile is held under in <see cref="PlatformDescriptor.Extensions"/>.</summary>
	public const string KEY = "port-state";

	/// <summary>The token that stands for the name of the interface in a command template.</summary>
	public const string INTERFACE_PLACEHOLDER = "{interface}";

	/// <summary>The options every pattern of the profile is evaluated with: the linear-time engine, anchors at every line, and no dependence on the culture of the process.</summary>
	internal const RegexOptions PATTERN_OPTIONS = RegexOptions.NonBacktracking | RegexOptions.Multiline | RegexOptions.CultureInvariant;

	private static readonly ConditionalWeakTable<PortStateProfile, object> _valid = new();

	/// <summary>Gets the key the profile is held under.</summary>
	/// <value><see cref="KEY"/>, whatever the content of the profile.</value>
	public string Key => KEY;

	/// <summary>Gets the command that shows the state of one interface.</summary>
	/// <value>A command template that is one line and contains <see cref="INTERFACE_PLACEHOLDER"/>, for example <c>show interfaces {interface}</c>. Its output is what the state patterns and <see cref="NamePattern"/> read.</value>
	public required string StatusCommand { get; init; }

	/// <summary>Gets the read-only commands that collect evidence about one interface.</summary>
	/// <value>
	/// A non-empty list of command templates, each one line and each containing <see cref="INTERFACE_PLACEHOLDER"/>. The first is <see cref="StatusCommand"/>. The list is copied when it is assigned.
	/// </value>
	public IReadOnlyList<string> DiagnosticCommands { get; init => field = DescriptorChecks.Copy(value); } = [];

	/// <summary>Gets the lines that shut an interface down (administratively), in the order they are sent.</summary>
	/// <value>
	/// Command templates, each one line; when the list is not empty at least one contains <see cref="INTERFACE_PLACEHOLDER"/> (the lines that enter the interface context name it, a line that runs inside the context,
	/// such as <c>shutdown</c>, does not). Empty by default, which is a platform that is diagnosed and never changed (<see cref="SupportsRemediation"/> is then <see langword="false"/>). The list is copied when it is assigned.
	/// </value>
	public IReadOnlyList<string> ShutdownCommands { get; init => field = DescriptorChecks.Copy(value); } = [];

	/// <summary>Gets the lines that bring an interface back up (administratively), in the order they are sent.</summary>
	/// <value>The same rules as <see cref="ShutdownCommands"/>. The list is copied when it is assigned.</value>
	public IReadOnlyList<string> NoShutdownCommands { get; init => field = DescriptorChecks.Copy(value); } = [];

	/// <summary>Gets the patterns that say the interface is administratively down.</summary>
	/// <value>Patterns matched against the output of <see cref="StatusCommand"/>; empty by default. The list is copied when it is assigned.</value>
	public IReadOnlyList<string> AdminDownPatterns { get; init => field = DescriptorChecks.Copy(value); } = [];

	/// <summary>Gets the patterns that say the interface is administratively up and its link is up.</summary>
	/// <value>Patterns matched against the output of <see cref="StatusCommand"/>; empty by default. The list is copied when it is assigned.</value>
	public IReadOnlyList<string> OperUpPatterns { get; init => field = DescriptorChecks.Copy(value); } = [];

	/// <summary>Gets the patterns that say the interface is administratively up and its link is down.</summary>
	/// <value>
	/// Patterns matched against the output of <see cref="StatusCommand"/>; empty by default, which means that the platform never reports a link that is down. A pattern here must not match the output of a link that
	/// is up: when both match, the state is unknown. The list is copied when it is assigned.
	/// </value>
	public IReadOnlyList<string> OperDownPatterns { get; init => field = DescriptorChecks.Copy(value); } = [];

	/// <summary>Gets the patterns that say the platform disabled the interface itself (an error-disabled port).</summary>
	/// <value>Patterns matched against the output of <see cref="StatusCommand"/>; empty by default. The list is copied when it is assigned.</value>
	public IReadOnlyList<string> ErrDisabledPatterns { get; init => field = DescriptorChecks.Copy(value); } = [];

	/// <summary>Gets the patterns that say the device has no such interface, or did not accept the command.</summary>
	/// <value>
	/// Patterns matched against the output of <see cref="StatusCommand"/>; empty by default. An abbreviation that the device cannot resolve to one interface belongs here, so that it is never read as a link that is
	/// down. The list is copied when it is assigned.
	/// </value>
	public IReadOnlyList<string> NotFoundPatterns { get; init => field = DescriptorChecks.Copy(value); } = [];

	/// <summary>Gets the patterns for the names of the management interface of the platform, which carries the session and must not be bounced by mistake.</summary>
	/// <value>
	/// Patterns matched ignoring case against the interface name, and only for this platform: a name such as <c>eth0</c> is a management port on one platform and an ordinary data port on another. Empty by
	/// default. The list is copied when it is assigned.
	/// </value>
	public IReadOnlyList<string> ManagementInterfacePatterns { get; init => field = DescriptorChecks.Copy(value); } = [];

	/// <summary>Gets the pattern that reads the full name of the interface from the output of <see cref="StatusCommand"/>.</summary>
	/// <value>A pattern with a group called <c>name</c>, or <see langword="null"/> (the default) when the status output of the platform does not lead with the interface name.</value>
	public string? NamePattern { get; init; }

	/// <summary>Gets whether remediation on this platform needs an interface name that explicitly matches an allow pattern (Linux, where an interface may be the one that carries the session).</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool RequiresExplicitAllow { get; init; }

	/// <summary>Gets whether the commands and the state patterns of this profile are trusted enough to send a change.</summary>
	/// <value>
	/// <see langword="true"/> (the default) for a platform whose commands and patterns follow a well-documented, stable convention, and which then lists the lines of <see cref="ShutdownCommands"/> and
	/// <see cref="NoShutdownCommands"/>. <see langword="false"/> for a platform whose interface link-state commands are not verified against a real device: the diagnosis still runs, but remediation is refused.
	/// </value>
	public bool SupportsRemediation { get; init; } = true;

	/// <summary>Gets whether a status read that prints nothing at all means that the device has no such interface.</summary>
	/// <value>
	/// <see langword="false"/> by default: output that is empty or only white space is <c>unknown</c> on every platform, because a read that printed nothing proves nothing. <see langword="true"/> for a platform whose
	/// status command filters the listing by the name of the interface (MikroTik RouterOS prints one line for an interface it has and neither a line nor an error for one it does not), where the empty reply is the one answer a
	/// missing interface gives and no pattern can say it, since a pattern never runs on empty output. Output that was cut at the limit of the worker stays <c>unknown</c> whatever this says.
	/// </value>
	public bool EmptyReplyIsNotFound { get; init; }

	/// <summary>Gets the device types that this profile does not apply to although they resolve to the platform that carries it.</summary>
	/// <value>
	/// Device types, in practice aliases of the platform (<see cref="PlatformDescriptor.Aliases"/>); empty by default. The wireless controller <c>cisco_ioswlc</c> resolves to the descriptor
	/// of Cisco IOS and has no port-state profile. Entries are trimmed when they are assigned, and compared ignoring case when a device type is looked up. An entry that is no alias of the platform excludes nothing, so a
	/// copy of a descriptor under another name (<c>descriptor with { Name = ..., Aliases = [] }</c>) stays valid. The list is copied when it is assigned.
	/// </value>
	public IReadOnlyList<string> ExceptDeviceTypes { get; init => field = [.. DescriptorChecks.Copy(value).Select(static deviceType => deviceType?.Trim() ?? string.Empty)]; } = [];

	/// <summary>Determines whether another profile has the same content.</summary>
	/// <param name="other">The other profile.</param>
	/// <returns>
	/// <see langword="true"/> when every member is equal, the lists compared by content and in order, the texts compared exactly; <see langword="false"/> for <see langword="null"/> or any difference.
	/// </returns>
	/// <remarks>
	/// The equality that a record generates compares a list by reference. Attachments to a platform are collapsed when they are equal, and a plugin is configured once for each credential domain it is added to, so
	/// two profiles of the same data in separate lists must be equal.
	/// </remarks>
	public bool Equals(PortStateProfile? other) =>
		ReferenceEquals(this, other)
		|| (other is not null
			&& string.Equals(StatusCommand, other.StatusCommand, StringComparison.Ordinal)
			&& string.Equals(NamePattern, other.NamePattern, StringComparison.Ordinal)
			&& RequiresExplicitAllow == other.RequiresExplicitAllow
			&& SupportsRemediation == other.SupportsRemediation
			&& EmptyReplyIsNotFound == other.EmptyReplyIsNotFound
			&& SameContent(DiagnosticCommands, other.DiagnosticCommands)
			&& SameContent(ShutdownCommands, other.ShutdownCommands)
			&& SameContent(NoShutdownCommands, other.NoShutdownCommands)
			&& SameContent(AdminDownPatterns, other.AdminDownPatterns)
			&& SameContent(OperUpPatterns, other.OperUpPatterns)
			&& SameContent(OperDownPatterns, other.OperDownPatterns)
			&& SameContent(ErrDisabledPatterns, other.ErrDisabledPatterns)
			&& SameContent(NotFoundPatterns, other.NotFoundPatterns)
			&& SameContent(ManagementInterfacePatterns, other.ManagementInterfacePatterns)
			&& SameContent(ExceptDeviceTypes, other.ExceptDeviceTypes));

	/// <summary>Gets a hash code that agrees with <see cref="Equals(PortStateProfile)"/>.</summary>
	/// <returns>A hash code of the texts, the flags and the content of every list.</returns>
	public override int GetHashCode()
	{
		HashCode hash = new();
		hash.Add(StatusCommand, StringComparer.Ordinal);
		hash.Add(NamePattern, StringComparer.Ordinal);
		hash.Add(RequiresExplicitAllow);
		hash.Add(SupportsRemediation);
		hash.Add(EmptyReplyIsNotFound);
		AddContent(ref hash, DiagnosticCommands);
		AddContent(ref hash, ShutdownCommands);
		AddContent(ref hash, NoShutdownCommands);
		AddContent(ref hash, AdminDownPatterns);
		AddContent(ref hash, OperUpPatterns);
		AddContent(ref hash, OperDownPatterns);
		AddContent(ref hash, ErrDisabledPatterns);
		AddContent(ref hash, NotFoundPatterns);
		AddContent(ref hash, ManagementInterfacePatterns);
		AddContent(ref hash, ExceptDeviceTypes);
		return hash.ToHashCode();
	}

	/// <summary>Renders a command template for one interface.</summary>
	/// <param name="template">The command template, for example an element of <see cref="DiagnosticCommands"/>.</param>
	/// <param name="interfaceName">The name of the interface.</param>
	/// <returns><paramref name="template"/> with every <see cref="INTERFACE_PLACEHOLDER"/> replaced by <paramref name="interfaceName"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="template"/> or <paramref name="interfaceName"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The replacement is plain and ordinal: the name goes in as it is, it is not searched for the placeholder again, and no other brace of the template is touched. The caller checks the name against the grammar of an
	/// interface name first; this method does not.
	/// </remarks>
	internal static string Render(string template, string interfaceName)
	{
		ArgumentNullException.ThrowIfNull(template);
		ArgumentNullException.ThrowIfNull(interfaceName);

		return template.Replace(INTERFACE_PLACEHOLDER, interfaceName, StringComparison.Ordinal);
	}

	/// <summary>Determines whether this profile applies to a device type.</summary>
	/// <param name="deviceType">The device type, for example <c>cisco_ioswlc</c>.</param>
	/// <returns><see langword="false"/> when the device type is one of <see cref="ExceptDeviceTypes"/> (ignoring case and the white space around it); otherwise <see langword="true"/>.</returns>
	internal bool AppliesTo(string deviceType) => !ExceptDeviceTypes.Contains(deviceType.Trim(), StringComparer.OrdinalIgnoreCase);

	/// <summary>Finds every problem with the profile and adds it to a list.</summary>
	/// <param name="path">The path of the profile in the descriptor, for example <c>Extensions[port-state]</c>; a violation is reported at a member below it (<c>Extensions[port-state].StatusCommand</c>).</param>
	/// <param name="violations">The list the problems are added to.</param>
	/// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="violations"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The check is pure: it reads the profile, constructs each pattern once to find out whether it is usable and discards it, and adds fixed texts that never quote a value. It does not throw for any content of the
	/// profile, a <see langword="null"/> list or element included. A profile that was found valid is remembered by instance, and is not checked again.
	/// </remarks>
	public void Validate(string path, ICollection<PlatformViolation> violations)
	{
		ArgumentNullException.ThrowIfNull(path);
		ArgumentNullException.ThrowIfNull(violations);

		if (_valid.TryGetValue(this, out _))
		{
			return;
		}

		int before = violations.Count;
		ValidateTemplate(violations, $"{path}.{nameof(StatusCommand)}", StatusCommand, namesTheInterface: true);

		ValidateTemplates(violations, $"{path}.{nameof(DiagnosticCommands)}", DiagnosticCommands, everyOneNamesTheInterface: true);
		if (DiagnosticCommands.Count == 0 || !string.Equals(DiagnosticCommands[0], StatusCommand, StringComparison.Ordinal))
		{
			DescriptorChecks.Add(violations, $"{path}.{nameof(DiagnosticCommands)}", "The first diagnostic command is the status command.");
		}

		ValidateChange(violations, $"{path}.{nameof(ShutdownCommands)}", ShutdownCommands);
		ValidateChange(violations, $"{path}.{nameof(NoShutdownCommands)}", NoShutdownCommands);

		ValidatePatterns(violations, $"{path}.{nameof(AdminDownPatterns)}", AdminDownPatterns);
		ValidatePatterns(violations, $"{path}.{nameof(OperUpPatterns)}", OperUpPatterns);
		ValidatePatterns(violations, $"{path}.{nameof(OperDownPatterns)}", OperDownPatterns);
		ValidatePatterns(violations, $"{path}.{nameof(ErrDisabledPatterns)}", ErrDisabledPatterns);
		ValidatePatterns(violations, $"{path}.{nameof(NotFoundPatterns)}", NotFoundPatterns);
		ValidatePatterns(violations, $"{path}.{nameof(ManagementInterfacePatterns)}", ManagementInterfacePatterns);
		ValidateNamePattern(violations, $"{path}.{nameof(NamePattern)}");
		ValidateExcludedDeviceTypes(violations, $"{path}.{nameof(ExceptDeviceTypes)}");

		if (violations.Count == before)
		{
			_ = _valid.TryAdd(this, new object());
		}
	}

	private static bool SameContent(IReadOnlyList<string> left, IReadOnlyList<string> right) => left.SequenceEqual(right, StringComparer.Ordinal);

	private static void AddContent(ref HashCode hash, IReadOnlyList<string> values)
	{
		hash.Add(values.Count);
		foreach (string value in values)
		{
			hash.Add(value, StringComparer.Ordinal);
		}
	}

	private static void ValidateTemplate(ICollection<PlatformViolation> violations, string path, string? template, bool namesTheInterface)
	{
		DescriptorChecks.Command(violations, path, template);
		if (namesTheInterface && !string.IsNullOrWhiteSpace(template) && !template.Contains(INTERFACE_PLACEHOLDER, StringComparison.Ordinal))
		{
			DescriptorChecks.Add(violations, path, $"A command that reads the interface contains the placeholder {INTERFACE_PLACEHOLDER}.");
		}
	}

	private static void ValidateTemplates(ICollection<PlatformViolation> violations, string path, IReadOnlyList<string> templates, bool everyOneNamesTheInterface)
	{
		for (int index = 0; index < templates.Count; index++)
		{
			ValidateTemplate(violations, $"{path}[{index}]", templates[index], everyOneNamesTheInterface);
		}
	}

	private void ValidateChange(ICollection<PlatformViolation> violations, string path, IReadOnlyList<string> lines)
	{
		ValidateTemplates(violations, path, lines, everyOneNamesTheInterface: false);
		if (lines.Count == 0)
		{
			if (SupportsRemediation)
			{
				DescriptorChecks.Add(violations, path, "A profile that supports remediation lists the lines of the change; a profile that only reads says so with SupportsRemediation.");
			}
		}
		else if (!lines.Any(static line => line?.Contains(INTERFACE_PLACEHOLDER, StringComparison.Ordinal) == true))
		{
			DescriptorChecks.Add(violations, path, $"At least one line of a change contains the placeholder {INTERFACE_PLACEHOLDER}.");
		}
	}

	private static void ValidatePatterns(ICollection<PlatformViolation> violations, string path, IReadOnlyList<string> patterns)
	{
		for (int index = 0; index < patterns.Count; index++)
		{
			DescriptorChecks.Pattern(violations, $"{path}[{index}]", patterns[index], PATTERN_OPTIONS);
		}
	}

	private void ValidateNamePattern(ICollection<PlatformViolation> violations, string path)
	{
		int before = violations.Count;
		DescriptorChecks.Pattern(violations, path, NamePattern, PATTERN_OPTIONS, required: false);
		if (NamePattern is not null && violations.Count == before && new Regex(NamePattern, PATTERN_OPTIONS).GroupNumberFromName("name") < 0)
		{
			DescriptorChecks.Add(violations, path, "The expression has no group called name.");
		}
	}

	private void ValidateExcludedDeviceTypes(ICollection<PlatformViolation> violations, string path)
	{
		HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
		for (int index = 0; index < ExceptDeviceTypes.Count; index++)
		{
			string deviceType = ExceptDeviceTypes[index];
			if (deviceType.Length == 0)
			{
				DescriptorChecks.Add(violations, $"{path}[{index}]", "A device type must not be blank.");
			}
			else
			{
				if (!seen.Add(deviceType))
				{
					DescriptorChecks.Add(violations, $"{path}[{index}]", "A device type is listed twice.");
				}
			}
		}
	}
}
