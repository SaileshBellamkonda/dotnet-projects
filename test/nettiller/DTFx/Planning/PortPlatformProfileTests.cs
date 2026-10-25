// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx.Planning;

/// <summary>
/// Unit tests for <see cref="PortPlatformProfile.TryCreate"/>: the compiled profile that the port-down orchestration builds, on every run, from the data the port profile activity returned.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PortPlatformProfileTests
{
	private const string PLACEHOLDER = "{interface}";

	private static PortProfileV2 Acme() => new(
		StatusCommand: "acme show port {interface}",
		DiagnosticCommands: ["acme show port {interface}", "acme show port {interface} counters"],
		ShutdownCommands: ["acme port {interface} down"],
		NoShutdownCommands: ["acme port {interface} up"],
		AdminDownPatterns: [@"^Port \S+ is disabled\b"],
		OperUpPatterns: [@"^Port \S+ link up\b"],
		ErrDisabledPatterns: [@"^Port \S+ is blocked\b"],
		NotFoundPatterns: [@"^No such port\b"])
	{
		OperDownPatterns = [@"^Port \S+ link down\b"],
		ManagementInterfacePatterns = [@"^SYS\d+$"],
		NamePattern = @"^Port (?<name>\S+) ",
		CommitAfter = true,
		SharedCandidate = true,
		RequiresExplicitAllow = true,
		SupportsRemediation = false,
	};

	/// <summary>
	/// Verifies that every member of the data reaches the compiled profile: the commands are functions of the interface name, the pattern lists and the flags are carried as they are.
	/// </summary>
	[Fact]
	public void TryCreate_ACompleteProfile_CarriesEveryMember()
	{
		// Arrange
		PortProfileV2 data = Acme();

		// Act
		bool created = PortPlatformProfile.TryCreate(data, out PortPlatformProfile? profile, out string? error);

		// Assert
		Assert.True(created);
		Assert.Null(error);
		Assert.NotNull(profile);
		Assert.Equal("acme show port eth1", profile.StatusCommand("eth1"));
		Assert.Equal(["acme show port eth1", "acme show port eth1 counters"], profile.DiagnosticCommands.Select(template => template("eth1")));
		Assert.Equal(["acme port eth1 down"], profile.ShutdownCommands.Select(template => template("eth1")));
		Assert.Equal(["acme port eth1 up"], profile.NoShutdownCommands.Select(template => template("eth1")));
		Assert.Equal(data.AdminDownPatterns, profile.AdminDownPatterns);
		Assert.Equal(data.OperUpPatterns, profile.OperUpPatterns);
		Assert.Equal(data.OperDownPatterns, profile.OperDownPatterns);
		Assert.Equal(data.ErrDisabledPatterns, profile.ErrDisabledPatterns);
		Assert.Equal(data.NotFoundPatterns, profile.NotFoundPatterns);
		Assert.Equal(data.ManagementInterfacePatterns, profile.ManagementInterfacePatterns);
		Assert.True(profile.CommitAfter);
		Assert.True(profile.SharedCandidate);
		Assert.True(profile.RequiresExplicitAllow);
		Assert.False(profile.SupportsRemediation);
	}

	/// <summary>
	/// Verifies that the name pattern is compiled like the patterns of the planners: the linear-time engine, anchors at every line, the invariant culture, and no match timeout (the body is replayed, so a timeout
	/// would be a decision of the wall clock), and that it reads the name of the interface from the status output.
	/// </summary>
	[Fact]
	public void TryCreate_ANamePattern_IsCompiledLinearTimeWithoutAMatchTimeout()
	{
		// Act
		bool created = PortPlatformProfile.TryCreate(Acme(), out PortPlatformProfile? profile, out _);

		// Assert
		Assert.True(created);
		Regex? name = profile!.NameRegex;
		Assert.NotNull(name);
		Assert.Equal(RegexOptions.NonBacktracking | RegexOptions.Multiline | RegexOptions.CultureInvariant, name.Options);
		Assert.Equal(Regex.InfiniteMatchTimeout, name.MatchTimeout);
		Assert.Equal("eth1", PortStateClassifier.ReadDeviceName(profile, "Port eth1 link up", outputIncomplete: false));
	}

	/// <summary>
	/// Verifies that a profile without a name pattern has no name expression, and that the optional members default the way the data does (no link-down pattern, no management pattern, no commit, remediation trusted).
	/// </summary>
	[Fact]
	public void TryCreate_AMinimalProfile_HasNoNameRegexAndTheDefaults()
	{
		// Arrange
		PortProfileV2 data = new("show port {interface}", ["show port {interface}"], [], [], [], [], [], []);

		// Act
		bool created = PortPlatformProfile.TryCreate(data, out PortPlatformProfile? profile, out string? error);

		// Assert
		Assert.True(created);
		Assert.Null(error);
		Assert.Null(profile!.NameRegex);
		Assert.Empty(profile.OperDownPatterns);
		Assert.Empty(profile.ManagementInterfacePatterns);
		Assert.False(profile.CommitAfter);
		Assert.False(profile.SharedCandidate);
		Assert.False(profile.RequiresExplicitAllow);
		Assert.True(profile.SupportsRemediation);
		Assert.Empty(profile.ShutdownCommands);
	}

	/// <summary>
	/// Verifies that a template is rendered by a plain, ordinal replacement of every placeholder: the name goes in as it is, a name that spells the placeholder is not expanded again, and a brace of the template
	/// that is no placeholder is left alone.
	/// </summary>
	[Theory]
	[InlineData("show {interface} {interface}", "eth1", "show eth1 eth1")]
	[InlineData("show {interface}", "{interface}", "show {interface}")]
	[InlineData("show {interface} {other}", "eth1", "show eth1 {other}")]
	[InlineData("shutdown", "eth1", "shutdown")]
	public void TryCreate_ATemplate_IsRenderedByAPlainReplacement(string template, string name, string expected)
	{
		// Arrange
		PortProfileV2 data = new(template, [template], [template], [template], [], [], [], []);

		// Act
		bool created = PortPlatformProfile.TryCreate(data, out PortPlatformProfile? profile, out _);

		// Assert
		Assert.True(created);
		Assert.Equal(expected, profile!.StatusCommand(name));
		Assert.Equal([expected], profile.DiagnosticCommands.Select(render => render(name)));
		Assert.Equal([expected], PortDownPolicy.ShutdownCommands(profile, name));
		Assert.Equal([expected], PortDownPolicy.NoShutdownCommands(profile, name));
	}

	/// <summary>
	/// Verifies that the placeholder the data uses is the one the port-state profiles of the profiles package write.
	/// </summary>
	[Fact]
	public void Placeholder_IsTheTokenOfTheCommandTemplates() => Assert.Equal(PLACEHOLDER, PortProfileV2.INTERFACE_PLACEHOLDER);

	/// <summary>
	/// Verifies that a profile without a status command is refused with a message, and creates nothing: there is nothing to read the state of an interface with.
	/// </summary>
	/// <param name="statusCommand">The status command.</param>
	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	public void TryCreate_WithoutAStatusCommand_IsRefused(string statusCommand)
	{
		// Arrange
		PortProfileV2 data = Acme() with { StatusCommand = statusCommand };

		// Act
		bool created = PortPlatformProfile.TryCreate(data, out PortPlatformProfile? profile, out string? error);

		// Assert
		Assert.False(created);
		Assert.Null(profile);
		Assert.Contains("status command", error, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a pattern the linear-time engine cannot compile (invalid syntax, or a construct it does not support) is refused in any of the state lists, with a message that names the list and the position
	/// and never quotes the pattern.
	/// </summary>
	/// <param name="list">The list that holds the pattern.</param>
	/// <param name="pattern">The pattern.</param>
	[Theory]
	[InlineData("AdminDownPatterns", "(unclosed")]
	[InlineData("OperUpPatterns", @"(a)\1")]
	[InlineData("OperDownPatterns", "(?<=a)b")]
	[InlineData("ErrDisabledPatterns", "[z-a]")]
	[InlineData("NotFoundPatterns", "(?>a)")]
	public void TryCreate_AStatePatternThatDoesNotCompile_IsRefused(string list, string pattern)
	{
		// Arrange
		PortProfileV2 acme = Acme();
		PortProfileV2 data = list switch
		{
			"AdminDownPatterns" => acme with { AdminDownPatterns = [pattern] },
			"OperUpPatterns" => acme with { OperUpPatterns = [pattern] },
			"OperDownPatterns" => acme with { OperDownPatterns = [pattern] },
			"ErrDisabledPatterns" => acme with { ErrDisabledPatterns = [pattern] },
			_ => acme with { NotFoundPatterns = [pattern] },
		};

		// Act
		bool created = PortPlatformProfile.TryCreate(data, out PortPlatformProfile? profile, out string? error);

		// Assert
		Assert.False(created);
		Assert.Null(profile);
		Assert.NotNull(error);
		Assert.Contains(list, error, StringComparison.Ordinal);
		Assert.Contains("#0", error, StringComparison.Ordinal);
		Assert.DoesNotContain(pattern, error, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an empty name pattern is no name pattern: the profile has no name expression, like one that names none.
	/// </summary>
	[Fact]
	public void TryCreate_AnEmptyNamePattern_HasNoNameRegex()
	{
		// Act
		bool created = PortPlatformProfile.TryCreate(Acme() with { NamePattern = string.Empty }, out PortPlatformProfile? profile, out _);

		// Assert
		Assert.True(created);
		Assert.Null(profile!.NameRegex);
	}

	/// <summary>
	/// Verifies that a name pattern that does not compile is refused.
	/// </summary>
	[Fact]
	public void TryCreate_ANamePatternThatDoesNotCompile_IsRefused()
	{
		// Arrange
		PortProfileV2 data = Acme() with { NamePattern = @"^(?<name>\S+) \1" };

		// Act
		bool created = PortPlatformProfile.TryCreate(data, out PortPlatformProfile? profile, out string? error);

		// Assert
		Assert.False(created);
		Assert.Null(profile);
		Assert.Contains("name pattern", error, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a management interface pattern that does not compile is refused: the policy would throw for it in the body of the orchestration, on the first name it is matched against.
	/// </summary>
	[Fact]
	public void TryCreate_AManagementPatternThatDoesNotCompile_IsRefused()
	{
		// Arrange
		PortProfileV2 data = Acme() with { ManagementInterfacePatterns = ["^ok$", "(unclosed"] };

		// Act
		bool created = PortPlatformProfile.TryCreate(data, out PortPlatformProfile? profile, out string? error);

		// Assert
		Assert.False(created);
		Assert.Null(profile);
		Assert.Contains("ManagementInterfacePatterns", error, StringComparison.Ordinal);
		Assert.Contains("#1", error, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the management interface patterns are matched ignoring case by the policy, as for a built-in platform.
	/// </summary>
	[Fact]
	public void TryCreate_ManagementPatterns_AreMatchedIgnoringCaseByThePolicy()
	{
		// Arrange
		PortProfileV2 data = Acme() with { SupportsRemediation = true, RequiresExplicitAllow = false, SharedCandidate = false };
		bool created = PortPlatformProfile.TryCreate(data, out PortPlatformProfile? profile, out _);
		PortDownInputV2 input = new(new DeviceTargetV2("r1", "r1", DeviceType: "acme_os"), ["Sys0"]);

		// Act
		PortDownOutcome? management = PortDownPolicy.Evaluate(input, profile!, "Sys0");
		PortDownOutcome? data0 = PortDownPolicy.Evaluate(input, profile!, "port0");

		// Assert
		Assert.True(created);
		Assert.Equal(PortDownOutcome.SkippedByPolicy, management);
		Assert.Null(data0);
	}

	/// <summary>
	/// Verifies that a null or blank state or management pattern is refused with a message that names the list and the position: a blank expression matches any output, so it would classify every interface as that state.
	/// </summary>
	/// <param name="list">The list that holds the entry.</param>
	/// <param name="entry">The entry.</param>
	[Theory]
	[MemberData(nameof(BlankStatePatterns))]
	public void TryCreate_ABlankStatePattern_IsRefused(string list, string? entry)
	{
		// Arrange
		PortProfileV2 acme = Acme();
		string[] patterns = ["^ok$", entry!];
		PortProfileV2 data = list switch
		{
			"AdminDownPatterns" => acme with { AdminDownPatterns = patterns },
			"OperUpPatterns" => acme with { OperUpPatterns = patterns },
			"OperDownPatterns" => acme with { OperDownPatterns = patterns },
			"ErrDisabledPatterns" => acme with { ErrDisabledPatterns = patterns },
			"NotFoundPatterns" => acme with { NotFoundPatterns = patterns },
			_ => acme with { ManagementInterfacePatterns = patterns },
		};

		// Act
		bool created = PortPlatformProfile.TryCreate(data, out PortPlatformProfile? profile, out string? error);

		// Assert
		Assert.False(created);
		Assert.Null(profile);
		Assert.Equal($"The port profile {list} pattern #1 must not be blank.", error);
	}

	/// <summary>
	/// Verifies that the profile of every built-in platform still compiles, so no built-in table relies on a blank pattern.
	/// </summary>
	[Fact]
	public void TryCreate_EveryBuiltInProfile_IsAccepted()
	{
		// Arrange
		PortProfileV2[] profiles = [.. AllDrivers.Registry.DeviceTypes.Select(BuiltInPortProfiles.Dto).OfType<PortProfileV2>()];

		// Act
		string[] refused = [.. profiles.Select(static data => PortPlatformProfile.TryCreate(data, out _, out string? error) ? null : error).OfType<string>()];

		// Assert
		Assert.NotEmpty(profiles);
		Assert.Empty(refused);
	}

	/// <summary>Gets each pattern list with a null, an empty and a white-space entry.</summary>
	public static TheoryData<string, string?> BlankStatePatterns
	{
		get
		{
			TheoryData<string, string?> data = [];
			foreach (string list in (string[])["AdminDownPatterns", "OperUpPatterns", "OperDownPatterns", "ErrDisabledPatterns", "NotFoundPatterns", "ManagementInterfacePatterns"])
			{
				data.Add(list, null);
				data.Add(list, string.Empty);
				data.Add(list, "   ");
			}

			return data;
		}
	}

	/// <summary>
	/// Verifies that a missing profile is refused with an argument exception.
	/// </summary>
	[Fact]
	public void TryCreate_WithoutAProfile_Throws()
		=> Assert.Throws<ArgumentNullException>(static () => PortPlatformProfile.TryCreate(null!, out _, out _));
}
