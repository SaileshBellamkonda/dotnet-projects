// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Profiles.Port.PortProfileSamples;

namespace GoldBull.NetTiller.Profiles.Port;

/// <summary>
/// Tests of <see cref="PortStateProfile"/>: the validation that reports every problem at once, the rendering of a command template, the exclusion of device types, copying, and its place in
/// <see cref="PlatformDescriptor.Validate"/> as an extension of the descriptor.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PortStateProfileTests
{
	private const string MARKER = "port-state-marker-4c1e";

	private static readonly Dictionary<string, (Func<PortStateProfile, PortStateProfile> Break, string Member)> _breakages = new(StringComparer.Ordinal)
	{
		["status-blank"] = (static s => s with { StatusCommand = " " }, "StatusCommand"),
		["status-null"] = (static s => s with { StatusCommand = null! }, "StatusCommand"),
		["status-multiline"] = (static s => s with { StatusCommand = STATUS + "\nshow version" }, "StatusCommand"),
		["status-without-placeholder"] = (static s => s with { StatusCommand = "show interfaces" }, "StatusCommand"),
		["diagnostics-empty"] = (static s => s with { DiagnosticCommands = [] }, "DiagnosticCommands"),
		["diagnostics-first-is-not-the-status"] = (static s => s with { DiagnosticCommands = ["show interfaces {interface} description", STATUS] }, "DiagnosticCommands"),
		["diagnostic-without-placeholder"] = (static s => s with { DiagnosticCommands = [STATUS, "show version"] }, "DiagnosticCommands[1]"),
		["diagnostic-multiline"] = (static s => s with { DiagnosticCommands = [STATUS, "show logging\r\nshow version {interface}"] }, "DiagnosticCommands[1]"),
		["diagnostic-null"] = (static s => s with { DiagnosticCommands = [STATUS, null!] }, "DiagnosticCommands[1]"),
		["shutdown-without-placeholder"] = (static s => s with { ShutdownCommands = ["shutdown"] }, "ShutdownCommands"),
		["shutdown-multiline"] = (static s => s with { ShutdownCommands = ["interface {interface}", "shut\ndown"] }, "ShutdownCommands[1]"),
		["shutdown-empty-with-remediation"] = (static s => s with { ShutdownCommands = [] }, "ShutdownCommands"),
		["noshutdown-without-placeholder"] = (static s => s with { NoShutdownCommands = ["no shutdown"] }, "NoShutdownCommands"),
		["noshutdown-blank-line"] = (static s => s with { NoShutdownCommands = ["interface {interface}", string.Empty] }, "NoShutdownCommands[1]"),
		["noshutdown-empty-with-remediation"] = (static s => s with { NoShutdownCommands = [] }, "NoShutdownCommands"),
		["admin-down-invalid"] = (static s => s with { AdminDownPatterns = ["("] }, "AdminDownPatterns[0]"),
		["oper-up-empty"] = (static s => s with { OperUpPatterns = [string.Empty] }, "OperUpPatterns[0]"),
		["oper-down-unsupported-construct"] = (static s => s with { OperDownPatterns = ["(?=a)b"] }, "OperDownPatterns[0]"),
		["err-disabled-matches-empty"] = (static s => s with { ErrDisabledPatterns = ["x*"] }, "ErrDisabledPatterns[0]"),
		["not-found-null"] = (static s => s with { NotFoundPatterns = [null!] }, "NotFoundPatterns[0]"),
		["management-invalid"] = (static s => s with { ManagementInterfacePatterns = ["["] }, "ManagementInterfacePatterns[0]"),
		["name-invalid"] = (static s => s with { NamePattern = "(" }, "NamePattern"),
		["name-empty"] = (static s => s with { NamePattern = string.Empty }, "NamePattern"),
		["name-without-group"] = (static s => s with { NamePattern = @"^(\S+) is " }, "NamePattern"),
		["name-with-another-group"] = (static s => s with { NamePattern = @"^(?<port>\S+) is " }, "NamePattern"),
		["except-blank"] = (static s => s with { ExceptDeviceTypes = [" "] }, "ExceptDeviceTypes[0]"),
		["except-duplicate"] = (static s => s with { ExceptDeviceTypes = ["cisco_ioswlc", "CISCO_IOSWLC"] }, "ExceptDeviceTypes[1]"),
	};

	/// <summary>Gets the name of each breakage of a valid profile that the validator must report.</summary>
	/// <value>The names, one per rule.</value>
	public static TheoryData<string> BreakageNames => [.. _breakages.Keys];

	/// <summary>
	/// Verifies that the key of the profile is the one the constant names, and that the constant is the documented text.
	/// </summary>
	[Fact]
	public void Key_IsThePortStateKey()
	{
		// Act & Assert
		Assert.Equal("port-state", PortStateProfile.KEY);
		Assert.Equal(PortStateProfile.KEY, ((IPlatformExtension)Valid()).Key);
		Assert.Equal(PortStateProfile.KEY, Valid().Key);
	}

	/// <summary>
	/// Verifies that the key of the profile follows the grammar of an extension key, so a descriptor accepts it.
	/// </summary>
	[Fact]
	public void Key_IsAValidExtensionKey()
	{
		// Arrange
		PlatformDescriptor descriptor = Platform("acme_os").WithExtension(Valid());

		// Act
		IReadOnlyList<PlatformViolation> violations = descriptor.Validate();

		// Assert
		Assert.Empty(violations);
		Assert.True(descriptor.TryGetExtension(PortStateProfile.KEY, out PortStateProfile? held));
		Assert.NotNull(held);
	}

	/// <summary>
	/// Verifies that a profile with the lists, patterns and flags of a typical platform is valid, so every breakage below starts from a consistent profile.
	/// </summary>
	[Fact]
	public void Validate_WithATypicalProfile_ReturnsNoViolations()
	{
		// Arrange
		PortStateProfile profile = Valid();
		List<PlatformViolation> violations = [];

		// Act
		profile.Validate(PATH, violations);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that a profile which only reads (no change lines, no remediation) is valid and that its defaults are the documented ones.
	/// </summary>
	[Fact]
	public void Validate_WithADiagnosticsOnlyProfile_ReturnsNoViolationsAndKeepsTheDefaults()
	{
		// Arrange
		PortStateProfile profile = new() { StatusCommand = STATUS, DiagnosticCommands = [STATUS], SupportsRemediation = false };
		List<PlatformViolation> violations = [];

		// Act
		profile.Validate(PATH, violations);

		// Assert
		Assert.Empty(violations);
		Assert.Empty(profile.ShutdownCommands);
		Assert.Empty(profile.NoShutdownCommands);
		Assert.Empty(profile.AdminDownPatterns);
		Assert.Empty(profile.OperUpPatterns);
		Assert.Empty(profile.OperDownPatterns);
		Assert.Empty(profile.ErrDisabledPatterns);
		Assert.Empty(profile.NotFoundPatterns);
		Assert.Empty(profile.ManagementInterfacePatterns);
		Assert.Empty(profile.ExceptDeviceTypes);
		Assert.Null(profile.NamePattern);
		Assert.False(profile.RequiresExplicitAllow);
	}

	/// <summary>
	/// Verifies that remediation is trusted by default, so a profile that names no change line must say that it is diagnostics only.
	/// </summary>
	[Fact]
	public void SupportsRemediation_ByDefault_IsTrue()
	{
		// Arrange
		PortStateProfile profile = new() { StatusCommand = STATUS };
		List<PlatformViolation> violations = [];

		// Act
		profile.Validate(PATH, violations);

		// Assert
		Assert.True(profile.SupportsRemediation);
		Assert.Contains(violations, violation => violation.Path == PATH + ".ShutdownCommands");
		Assert.Contains(violations, violation => violation.Path == PATH + ".NoShutdownCommands");
	}

	/// <summary>
	/// Verifies that every rule of the validator fires on its own member, starting from a profile that is valid.
	/// </summary>
	/// <param name="breakage">The name of the breakage.</param>
	[Theory]
	[MemberData(nameof(BreakageNames))]
	public void Validate_WithABrokenRule_ReportsAViolationAtThatMember(string breakage)
	{
		// Arrange
		(Func<PortStateProfile, PortStateProfile> breakIt, string member) = _breakages[breakage];
		PortStateProfile broken = breakIt(Valid());
		List<PlatformViolation> violations = [];

		// Act
		broken.Validate(PATH, violations);

		// Assert
		Assert.Contains(violations, violation => violation.Path == PATH + "." + member);
	}

	/// <summary>
	/// Verifies that an excluded device type that carries a protocol suffix is a name like any other: it is not reported, because no suffix is cut from a device type when it is compared.
	/// </summary>
	[Fact]
	public void Validate_WithAnExcludedDeviceTypeThatCarriesASuffix_ReportsNothing()
	{
		// Arrange
		PortStateProfile profile = Valid() with { ExceptDeviceTypes = ["cisco_ioswlc", "cisco_ioswlc2_telnet"] };
		List<PlatformViolation> violations = [];

		// Act
		profile.Validate(PATH, violations);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that a profile with many problems reports all of them in one call, not only the first.
	/// </summary>
	[Fact]
	public void Validate_WithManyProblems_ReportsAllOfThemAtOnce()
	{
		// Arrange
		PortStateProfile profile = new()
		{
			StatusCommand = "show interfaces",
			DiagnosticCommands = [],
			ShutdownCommands = ["shutdown"],
			NoShutdownCommands = ["no\nshutdown"],
			AdminDownPatterns = ["("],
			OperUpPatterns = [string.Empty],
			OperDownPatterns = ["(?=a)b"],
			ErrDisabledPatterns = ["x*"],
			NotFoundPatterns = [null!],
			ManagementInterfacePatterns = ["["],
			NamePattern = "(",
			ExceptDeviceTypes = [string.Empty],
		};
		List<PlatformViolation> violations = [];

		// Act
		profile.Validate(PATH, violations);

		// Assert
		string[] members =
		[
			"StatusCommand", "DiagnosticCommands", "ShutdownCommands", "NoShutdownCommands", "AdminDownPatterns", "OperUpPatterns", "OperDownPatterns", "ErrDisabledPatterns", "NotFoundPatterns",
			"ManagementInterfacePatterns", "NamePattern", "ExceptDeviceTypes",
		];
		foreach (string member in members)
		{
			Assert.Contains(violations, violation => violation.Path == PATH + "." + member || violation.Path.StartsWith(PATH + "." + member + "[", StringComparison.Ordinal));
		}
	}

	/// <summary>
	/// Verifies that a profile holding nulls where lists are expected is normalized to empty lists, and that a null element is reported and not thrown on.
	/// </summary>
	[Fact]
	public void Validate_WithNullListsAndElements_DoesNotThrowAndReportsTheElements()
	{
		// Arrange
		PortStateProfile profile = new()
		{
			StatusCommand = STATUS,
			DiagnosticCommands = null!,
			ShutdownCommands = null!,
			NoShutdownCommands = null!,
			AdminDownPatterns = null!,
			OperUpPatterns = null!,
			OperDownPatterns = null!,
			ErrDisabledPatterns = null!,
			NotFoundPatterns = null!,
			ManagementInterfacePatterns = null!,
			ExceptDeviceTypes = null!,
		};
		List<PlatformViolation> violations = [];

		// Act
		Exception? failure = Record.Exception(() => profile.Validate(PATH, violations));

		// Assert
		Assert.Null(failure);
		Assert.Empty(profile.DiagnosticCommands);
		Assert.Empty(profile.ShutdownCommands);
		Assert.Empty(profile.NoShutdownCommands);
		Assert.Empty(profile.AdminDownPatterns);
		Assert.Empty(profile.OperUpPatterns);
		Assert.Empty(profile.OperDownPatterns);
		Assert.Empty(profile.ErrDisabledPatterns);
		Assert.Empty(profile.NotFoundPatterns);
		Assert.Empty(profile.ManagementInterfacePatterns);
		Assert.Empty(profile.ExceptDeviceTypes);
		Assert.Contains(violations, violation => violation.Path == PATH + ".DiagnosticCommands");
	}

	/// <summary>
	/// Verifies that no violation message quotes a value of the profile, because a command or a pattern can hold text that must not reach a log.
	/// </summary>
	[Fact]
	public void Validate_WithValuesThatAreWrong_NeverQuotesThem()
	{
		// Arrange
		PortStateProfile profile = new()
		{
			StatusCommand = MARKER + "\n",
			DiagnosticCommands = [MARKER + "\n", MARKER],
			ShutdownCommands = [MARKER + "\n"],
			NoShutdownCommands = [MARKER],
			AdminDownPatterns = [MARKER + "("],
			OperUpPatterns = [MARKER + "["],
			OperDownPatterns = [MARKER + "(?=a)b"],
			ErrDisabledPatterns = [MARKER + "|"],
			NotFoundPatterns = [MARKER + "("],
			ManagementInterfacePatterns = [MARKER + "("],
			NamePattern = MARKER + "(",
			ExceptDeviceTypes = [MARKER, MARKER],
		};
		List<PlatformViolation> violations = [];

		// Act
		profile.Validate(PATH, violations);

		// Assert
		Assert.NotEmpty(violations);
		Assert.DoesNotContain(violations, violation => violation.ToString().Contains(MARKER, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the check adds to any collection it is given, not only to a list, and that it reports at the path it is given.
	/// </summary>
	[Fact]
	public void Validate_IntoAnyCollection_AddsToThatCollection()
	{
		// Arrange
		PortStateProfile broken = Valid() with { StatusCommand = "show interfaces" };
		HashSet<PlatformViolation> violations = [];

		// Act
		broken.Validate("Somewhere", violations);

		// Assert
		Assert.Contains(violations, violation => violation.Path == "Somewhere.StatusCommand");
		Assert.All(violations, static violation => Assert.StartsWith("Somewhere.", violation.Path, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the check refuses a path or a collection that is <see langword="null"/>, and adds nothing.
	/// </summary>
	[Fact]
	public void Validate_WithNullArguments_Throws()
	{
		// Arrange
		PortStateProfile profile = Valid();

		// Act & Assert
		Assert.Throws<ArgumentNullException>("path", () => profile.Validate(null!, []));
		Assert.Throws<ArgumentNullException>("violations", () => profile.Validate(PATH, null!));
	}

	/// <summary>
	/// Verifies that the patterns are checked with the options that the Port/Down flow evaluates them with, and that a pattern the linear-time engine supports is accepted.
	/// </summary>
	[Fact]
	public void PatternOptions_AreTheLinearTimeMultilineInvariantOptions()
	{
		// Act & Assert
		Assert.Equal(RegexOptions.NonBacktracking | RegexOptions.Multiline | RegexOptions.CultureInvariant, PortStateProfile.PATTERN_OPTIONS);
	}

	/// <summary>
	/// Verifies that the placeholder is the one token <c>{interface}</c>.
	/// </summary>
	[Fact]
	public void InterfacePlaceholder_IsTheDocumentedToken()
	{
		// Act & Assert
		Assert.Equal("{interface}", PortStateProfile.INTERFACE_PLACEHOLDER);
	}

	/// <summary>
	/// Verifies that rendering replaces every occurrence of the placeholder with the interface name and nothing else.
	/// </summary>
	/// <param name="template">The command template.</param>
	/// <param name="interfaceName">The name of the interface.</param>
	/// <param name="expected">The rendered command.</param>
	[Theory]
	[InlineData("show interfaces {interface}", "GigabitEthernet0/1", "show interfaces GigabitEthernet0/1")]
	[InlineData("show logging | include {interface}", "Eth1/1", "show logging | include Eth1/1")]
	[InlineData("{interface} and {interface}", "eth1", "eth1 and eth1")]
	[InlineData("shutdown", "eth1", "shutdown")]
	[InlineData("set / interface {interface} admin-state disable", "ethernet-1/1", "set / interface ethernet-1/1 admin-state disable")]
	[InlineData("show {Interface} {other}", "eth1", "show {Interface} {other}")]
	[InlineData("", "eth1", "")]
	public void Render_ReplacesEveryPlaceholder(string template, string interfaceName, string expected)
	{
		// Act
		string rendered = PortStateProfile.Render(template, interfaceName);

		// Assert
		Assert.Equal(expected, rendered);
	}

	/// <summary>
	/// Verifies that the interface name goes in as it is: text that looks like the placeholder or like a replacement pattern is neither expanded nor rendered again.
	/// </summary>
	/// <param name="interfaceName">The name of the interface.</param>
	[Theory]
	[InlineData("{interface}")]
	[InlineData("a$1b")]
	[InlineData("$&")]
	[InlineData("x{interface}y{interface}")]
	public void Render_InsertsTheNameVerbatim(string interfaceName)
	{
		// Act
		string rendered = PortStateProfile.Render("show interfaces {interface} detail", interfaceName);

		// Assert
		Assert.Equal("show interfaces " + interfaceName + " detail", rendered);
	}

	/// <summary>
	/// Verifies that rendering refuses a template or a name that is <see langword="null"/>.
	/// </summary>
	[Fact]
	public void Render_WithNullArguments_Throws()
	{
		// Act & Assert
		Assert.Throws<ArgumentNullException>("template", () => PortStateProfile.Render(null!, "eth1"));
		Assert.Throws<ArgumentNullException>("interfaceName", () => PortStateProfile.Render(STATUS, null!));
	}

	/// <summary>
	/// Verifies which device types a profile applies to: all of them, except the listed ones, whatever the letter case and the white space around it; no suffix is cut, so a name that carries one is another device type.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="expected">Whether the profile applies.</param>
	[Theory]
	[InlineData("cisco_ioswlc", false)]
	[InlineData("CISCO_IOSWLC", false)]
	[InlineData("  cisco_ioswlc\t", false)]
	[InlineData("cisco_ios", true)]
	[InlineData("cisco_xe", true)]
	[InlineData("cisco_ioswlc_serial", true)]
	[InlineData("cisco_ioswlc_ssh", true)]
	[InlineData("", true)]
	public void AppliesTo_ExcludesTheListedDeviceTypes(string deviceType, bool expected)
	{
		// Arrange
		PortStateProfile profile = Valid() with { ExceptDeviceTypes = ["cisco_ioswlc"] };

		// Act
		bool applies = profile.AppliesTo(deviceType);

		// Assert
		Assert.Equal(expected, applies);
	}

	/// <summary>
	/// Verifies that a profile which excludes nothing applies to every device type.
	/// </summary>
	[Fact]
	public void AppliesTo_WithNoExclusion_AppliesToEveryDeviceType()
	{
		// Arrange
		PortStateProfile profile = Valid();

		// Act & Assert
		Assert.True(profile.AppliesTo("cisco_ioswlc"));
		Assert.True(profile.AppliesTo("anything"));
	}

	/// <summary>
	/// Verifies that a list assigned to a member is copied, so the creator cannot change a profile through the list it kept.
	/// </summary>
	[Fact]
	public void Collections_AreCopiedWhenAssigned()
	{
		// Arrange
		List<string> diagnostics = [STATUS];
		List<string> except = ["cisco_ioswlc"];
		List<string> shutdown = ["interface {interface}", "shutdown"];
		List<string> noShutdown = ["interface {interface}", "no shutdown"];
		List<string> adminDown = ["is administratively down"];
		List<string> operUp = ["line protocol is up"];
		List<string> operDown = ["line protocol is down"];
		List<string> errDisabled = ["err-disabled"];
		List<string> notFound = ["Invalid interface"];
		List<string> management = [@"^mgmt0$"];

		// Act
		PortStateProfile profile = new()
		{
			StatusCommand = STATUS,
			DiagnosticCommands = diagnostics,
			ShutdownCommands = shutdown,
			NoShutdownCommands = noShutdown,
			AdminDownPatterns = adminDown,
			OperUpPatterns = operUp,
			OperDownPatterns = operDown,
			ErrDisabledPatterns = errDisabled,
			NotFoundPatterns = notFound,
			ManagementInterfacePatterns = management,
			ExceptDeviceTypes = except,
		};
		diagnostics.Add("show version {interface}");
		except.Clear();
		shutdown.Clear();
		noShutdown.Clear();
		adminDown.Clear();
		operUp.Clear();
		operDown.Clear();
		errDisabled.Clear();
		notFound.Clear();
		management.Clear();

		// Assert
		Assert.Equal([STATUS], profile.DiagnosticCommands);
		Assert.Equal(["cisco_ioswlc"], profile.ExceptDeviceTypes);
		Assert.Equal(["interface {interface}", "shutdown"], profile.ShutdownCommands);
		Assert.Equal(["interface {interface}", "no shutdown"], profile.NoShutdownCommands);
		Assert.Equal(["is administratively down"], profile.AdminDownPatterns);
		Assert.Equal(["line protocol is up"], profile.OperUpPatterns);
		Assert.Equal(["line protocol is down"], profile.OperDownPatterns);
		Assert.Equal(["err-disabled"], profile.ErrDisabledPatterns);
		Assert.Equal(["Invalid interface"], profile.NotFoundPatterns);
		Assert.Equal([@"^mgmt0$"], profile.ManagementInterfacePatterns);
	}

	/// <summary>
	/// Verifies that the entries of the excluded device types are trimmed when they are assigned, like the aliases of a descriptor.
	/// </summary>
	[Fact]
	public void ExceptDeviceTypes_AreTrimmedWhenAssigned()
	{
		// Act
		PortStateProfile profile = Valid() with { ExceptDeviceTypes = ["  cisco_ioswlc\t", null!] };

		// Assert
		Assert.Equal(["cisco_ioswlc", string.Empty], profile.ExceptDeviceTypes);
	}

	/// <summary>
	/// Verifies that a <see langword="with"/> expression copies the profile and leaves the original untouched.
	/// </summary>
	[Fact]
	public void With_LeavesTheOriginalUnchanged()
	{
		// Arrange
		PortStateProfile original = Valid();

		// Act
		PortStateProfile changed = original with { RequiresExplicitAllow = !original.RequiresExplicitAllow, StatusCommand = "show interface {interface}" };

		// Assert
		Assert.Equal(STATUS, original.StatusCommand);
		Assert.NotEqual(original.RequiresExplicitAllow, changed.RequiresExplicitAllow);
		Assert.Same(original.DiagnosticCommands, changed.DiagnosticCommands);
	}

	/// <summary>
	/// Verifies that a profile found valid reports nothing for any path it is checked under, and that a copy made with a <see langword="with"/> expression is checked again, so a change that breaks it is reported.
	/// </summary>
	[Fact]
	public void Validate_OfAValidProfileAndOfABrokenCopy_ReportsNothingForTheFirstWhateverThePathAndTheBreakForTheCopy()
	{
		// Arrange
		PortStateProfile valid = Valid();
		PortStateProfile broken = valid with { StatusCommand = " " };
		List<PlatformViolation> first = [];
		List<PlatformViolation> again = [];
		List<PlatformViolation> copy = [];

		// Act
		valid.Validate(PATH, first);
		valid.Validate("Elsewhere", again);
		broken.Validate(PATH, copy);

		// Assert
		Assert.Empty(first);
		Assert.Empty(again);
		Assert.Contains(copy, violation => violation.Path == PATH + ".StatusCommand");
	}

	/// <summary>
	/// Verifies that violations already in the list do not stop a valid profile from being found valid, and that a profile that is not valid is reported on every call.
	/// </summary>
	[Fact]
	public void Validate_WithViolationsAlreadyListed_JudgesOnlyItsOwn()
	{
		// Arrange
		PlatformViolation other = new("Elsewhere", "Another part.");
		List<PlatformViolation> listed = [other];
		PortStateProfile broken = Valid() with { OperUpPatterns = ["("] };
		List<PlatformViolation> once = [];
		List<PlatformViolation> twice = [];

		// Act
		Valid().Validate(PATH, listed);
		broken.Validate(PATH, once);
		broken.Validate(PATH, twice);

		// Assert
		Assert.Equal([other], listed);
		Assert.Single(once);
		Assert.Equal(once.Select(static violation => violation.Path), twice.Select(static violation => violation.Path));
	}

	/// <summary>
	/// Verifies that a descriptor without a port-state profile has none and is valid, and that a descriptor with a valid one is valid.
	/// </summary>
	[Fact]
	public void Descriptor_WithAndWithoutAPortStateProfile_IsValid()
	{
		// Arrange
		PlatformDescriptor without = Platform("acme_os");
		PlatformDescriptor with = without.WithExtension(Valid());

		// Act & Assert
		Assert.False(without.TryGetExtension(PortStateProfile.KEY, out PortStateProfile? none));
		Assert.Null(none);
		Assert.Empty(without.Validate());
		Assert.True(with.TryGetExtension(PortStateProfile.KEY, out PortStateProfile? held));
		Assert.NotNull(held);
		Assert.Empty(with.Validate());
	}

	/// <summary>
	/// Verifies that the problems of the profile are reported by the descriptor under the path of the extension.
	/// </summary>
	[Fact]
	public void Descriptor_WithAnInvalidPortStateProfile_ReportsTheProblemsUnderTheExtensionPath()
	{
		// Arrange
		PlatformDescriptor descriptor = Platform("acme_os").WithExtension(Valid() with { StatusCommand = "show interfaces", AdminDownPatterns = ["("] });

		// Act
		IReadOnlyList<PlatformViolation> violations = descriptor.Validate();

		// Assert
		Assert.Contains(violations, violation => violation.Path == "Extensions[port-state].StatusCommand");
		Assert.Contains(violations, violation => violation.Path == "Extensions[port-state].AdminDownPatterns[0]");
	}

	/// <summary>
	/// Verifies that a driver of a platform that carries an invalid profile is refused when it is built, with the path of the problem in the message and no value in it.
	/// </summary>
	[Fact]
	public void Driver_OfAPlatformWithAnInvalidPortStateProfile_ThrowsWithThePathAndNoValue()
	{
		// Arrange
		PlatformDescriptor descriptor = Platform("acme_os").WithExtension(Valid() with { StatusCommand = MARKER });

		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>(() => new PlatformDriver(descriptor));

		// Assert
		Assert.Contains("Extensions[port-state].StatusCommand", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(MARKER, failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the excluded device types of a profile do not have to be aliases of the platform that carries it, so that a copy of a descriptor under another name and without the aliases
	/// (<c>descriptor with { Name = ..., Aliases = [] }</c>) is still valid; the entry then excludes nothing.
	/// </summary>
	/// <param name="excluded">The excluded device type.</param>
	[Theory]
	[InlineData("acme_legacy")]
	[InlineData("other_os")]
	[InlineData("acme_os")]
	public void Descriptor_WithAnExcludedDeviceTypeThatIsNotAnAlias_IsValid(string excluded)
	{
		// Arrange
		PlatformDescriptor descriptor = Platform("acme_os").WithExtension(Valid() with { ExceptDeviceTypes = [excluded] });

		// Act
		IReadOnlyList<PlatformViolation> violations = descriptor.Validate();

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that a blank entry of the excluded device types is reported by the descriptor under the path of the extension.
	/// </summary>
	[Fact]
	public void Descriptor_WithABlankExcludedDeviceType_ReportsItUnderTheExtensionPath()
	{
		// Arrange
		PlatformDescriptor descriptor = Platform("acme_os").WithExtension(Valid() with { ExceptDeviceTypes = [" "] });

		// Act
		IReadOnlyList<PlatformViolation> violations = descriptor.Validate();

		// Assert
		Assert.Contains(violations, violation => violation.Path == "Extensions[port-state].ExceptDeviceTypes[0]");
	}
}
