// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections;

namespace GoldBull.NetTiller.Drivers;

/// <summary>
/// Holds the copy that the Arista package keeps of the building block of a Cisco-style command line (the prompt rules, the width and paging commands, <c>enable</c>, the configuration mode, the rejections, the save, the commands that read the
/// configuration, the commit model and the timing, and the three texts of the port-state profile) together with the original that the Cisco package keeps for its platforms: the two are compared through the public descriptions that the driver registry of a host answers, so
/// the test needs no access to the internals of either package.
/// </summary>
/// <remarks>
/// <para>
/// The Arista package has no reference to the package of the Cisco drivers, so it cannot share the block and keeps a copy; a difference between the copy and the original is a decision to make, not a thing that may happen by itself. The registry of the host that
/// the test builds holds the default drivers of the umbrella (the Cisco drivers among them, which are not part of <c>AddNetTiller</c>), so the test reads the Cisco platforms from the Cisco package through the registry, with no reference to that package. The original is
/// the description of <c>cisco_nxos</c>, which takes every piece of the block unchanged except its prompt (a mark that the reply ends at the prompt, and a start-up question); the profile of <c>cisco_ios</c> holds the three port-state texts.
/// </para>
/// <para>
/// The comparison is a flattening, not a printout: every property that is reachable from the nine parts of a description that the block sets (the prompt, the setup steps, <c>enable</c>, the configuration mode, the error patterns, the commit model, the save, the
/// retrieval and the timing) becomes one text under the path that leads to it, a collection becomes its length and one text per element, and a missing value is a text of its own. A property that the block gains later is therefore compared without a change to this
/// file, and a list that grows, shrinks or changes an element is a difference. The records print the type of a collection and not its elements, so no record is compared through its <c>ToString</c>. The setup steps are compared by their role,
/// width first, because the order in which the two platforms send them is a deliberate difference of its own.
/// </para>
/// <para>
/// What the Arista platform changes on purpose is not compared, and each such path is listed once in this file and must be a real difference (a test fails for a listed path that no longer differs): the prompt terminators and start-up questions, the prompt pattern (which NX-OS alone sets, for the progress bar of its save), the expected
/// text and the echo check of the width step, the expected text with which it enters the configuration mode, and the evidence that the two rejection patterns name (the Arista copy says that no EOS capture exists). The name, config family, login styles, dialog login, detection,
/// terminal and port-state profile belong to the platform and are outside the nine parts. The number of compared texts is a literal, so a piece cannot be dropped from the comparison without a change to this file.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AristaCiscoDriftTests
{
	private const string ARISTA_KEY = "arista_eos";

	private const string CISCO_KEY = "cisco_nxos";

	private const string CISCO_PROFILE_KEY = "cisco_ios";

	private const int MAX_DEPTH = 8;

	// The parts of a description that the block sets or leaves at its defaults; the rest of a description belongs to the platform.
	private static readonly string[] _comparedParts = ["Prompt", "Setup", "Enable", "Config", "ErrorPatterns", "Commit", "Save", "Retrieval", "Timing"];

	// The paths that the Arista platform changes on purpose (a path stands for itself and for everything under it).
	private static readonly string[] _deliberateDifferences =
	[
		"Prompt.Terminators",
		"Prompt.StartupQuestions",
		"Prompt.Pattern",
		"Setup[0].Expect",
		"Setup[0].VerifyEcho",
		"Config.EnterExpect",
		"ErrorPatterns[0].Source",
		"ErrorPatterns[1].Source",
		"ErrorPatterns[3]",
		"ErrorPatterns.Count",
	];

	/// <summary>
	/// Verifies that every text that the description of the Arista platform holds under the nine parts of the block equals the text of the Cisco platform, except the paths that the Arista platform changes on purpose: the prompt rules and what they trust, the
	/// setup steps with every field, the enable, configuration, save and retrieval specifications with every field, the error patterns with their scope and origin, the commit model and the timing; the lists are compared by length and element.
	/// </summary>
	[Fact]
	public void CommandLinePieces_OfTheAristaCopy_EqualTheOnesOfTheCiscoPlatform()
	{
		// Arrange
		DeviceDriverRegistry registry = BuildRegistry();
		SortedDictionary<string, string> arista = TextsOf(Platform(registry, ARISTA_KEY));
		SortedDictionary<string, string> cisco = TextsOf(Platform(registry, CISCO_KEY));

		// Act
		string[] paths = [.. arista.Keys.Union(cisco.Keys, StringComparer.Ordinal).Where(static path => !IsDeliberate(path)).Order(StringComparer.Ordinal)];
		string[] drifted = [.. paths.Where(path => TextAt(arista, path) != TextAt(cisco, path)).Select(path => $"{path}: arista [{TextAt(arista, path)}] cisco [{TextAt(cisco, path)}]")];

		// Assert
		Assert.Equal(127, paths.Length);
		Assert.Empty(drifted);
	}

	/// <summary>
	/// Verifies that each path that the comparison leaves out is a real difference between the two platforms and that the list is the one written here: a path that the Arista platform no longer changes would hide a drift, and a path added to the list would
	/// do the same.
	/// </summary>
	[Fact]
	public void DeliberateDifferences_OfTheAristaPlatform_AreEachARealDifferenceAndTheListIsFixed()
	{
		// Arrange
		DeviceDriverRegistry registry = BuildRegistry();
		SortedDictionary<string, string> arista = TextsOf(Platform(registry, ARISTA_KEY));
		SortedDictionary<string, string> cisco = TextsOf(Platform(registry, CISCO_KEY));

		// Act
		string[] same = [.. _deliberateDifferences.Where(path => TextsUnder(arista, path).SequenceEqual(TextsUnder(cisco, path), StringComparer.Ordinal))];

		// Assert
		Assert.Equal(
			[
				"Prompt.Terminators",
				"Prompt.StartupQuestions",
				"Prompt.Pattern",
				"Setup[0].Expect",
				"Setup[0].VerifyEcho",
				"Config.EnterExpect",
				"ErrorPatterns[0].Source",
				"ErrorPatterns[1].Source",
				"ErrorPatterns[3]",
				"ErrorPatterns.Count",
			],
			_deliberateDifferences);
		Assert.Empty(same);
	}

	/// <summary>
	/// Verifies that the comparison reads what it says: the eleven texts of the copy are the texts that the pieces name, so a copy that lost a piece, or a comparison that read the same side twice, does not pass as equal.
	/// </summary>
	[Fact]
	public void CommandLinePieces_OfTheAristaCopy_AreTheElevenTextsOfTheBlock()
	{
		// Arrange
		PlatformDescriptor arista = Platform(BuildRegistry(), ARISTA_KEY);

		// Act
		string?[] texts =
		[
			arista.Setup[1].Command,
			arista.Setup[0].Command,
			arista.Save!.Command,
			arista.Retrieval.RunningCommand,
			arista.Retrieval.StartupCommand,
			arista.Prompt.Modes[0].Pattern,
			arista.Prompt.Modes[1].Pattern,
			arista.Prompt.Modes[2].Pattern,
			arista.Enable!.SecretPattern,
			arista.ErrorPatterns[0].Pattern,
			arista.ErrorPatterns[2].Pattern,
		];

		// Assert
		Assert.Equal(
			[
				"terminal width 511",
				"terminal length 0",
				"copy running-config startup-config",
				"show running-config",
				"show startup-config",
				@"\(conf[^()\r\n]*\)#[ \t]*\z",
				@"#[ \t]*\z",
				@">[ \t]*\z",
				@"password[^\r\n]*:[ \t]*\z",
				@"^[ \t]*% *(?:Invalid input|Invalid command|Incomplete\b|Ambiguous command)",
				@"^[ \t]*% *Error\b",
			],
			texts);
	}

	/// <summary>
	/// Verifies that the three texts of the port-state profile that the Arista package copied (the rejection of an unknown interface or command, the abbreviation the device cannot resolve, and the header line that leads with the interface name) equal the
	/// ones of the Cisco IOS profile: the unfound patterns, in order, and the name pattern.
	/// </summary>
	[Fact]
	public void PortStatePatterns_OfTheAristaCopy_EqualTheOnesOfTheCiscoProfile()
	{
		// Arrange
		DeviceDriverRegistry registry = BuildRegistry();

		// Act
		ResolvedPortStateProfile? arista = registry.GetPortStateProfile(ARISTA_KEY);
		ResolvedPortStateProfile? cisco = registry.GetPortStateProfile(CISCO_PROFILE_KEY);

		// Assert
		Assert.NotNull(arista);
		Assert.NotNull(cisco);
		Assert.Equal(["Invalid interface", @"%\s*Invalid input detected", @"%\s*(?:Ambiguous|Incomplete) command"], cisco.Profile.NotFoundPatterns);
		Assert.Equal(cisco.Profile.NotFoundPatterns, arista.Profile.NotFoundPatterns);
		Assert.Equal(@"^(?<name>\S+) is ", cisco.Profile.NamePattern);
		Assert.Equal(cisco.Profile.NamePattern, arista.Profile.NamePattern);
	}

	/// <summary>
	/// Verifies that the two descriptions that the comparison reads are two platforms of the registry: a registry that answers the same description for both keys cannot make the comparison trivially equal.
	/// </summary>
	[Fact]
	public void Registry_OfTheHost_AnswersTwoDifferentPlatformsForTheTwoKeys()
	{
		// Arrange
		DeviceDriverRegistry registry = BuildRegistry();

		// Act
		PlatformDescriptor arista = Platform(registry, ARISTA_KEY);
		PlatformDescriptor cisco = Platform(registry, CISCO_KEY);

		// Assert
		Assert.Equal("arista_eos", arista.Name);
		Assert.Equal("cisco_nxos", cisco.Name);
		Assert.NotSame(arista, cisco);
		Assert.Equal(2, arista.Setup.Count);
		Assert.Equal(2, cisco.Setup.Count);
		Assert.Equal(3, arista.ErrorPatterns.Count);
		Assert.Equal(4, cisco.ErrorPatterns.Count);
	}

	/// <summary>
	/// Verifies the order of the setup steps, which the comparison leaves out: the copy turns paging off first, the original sets the width first.
	/// </summary>
	[Fact]
	public void Setup_OfTheTwoPlatforms_RunsInDifferentOrders()
	{
		// Arrange
		DeviceDriverRegistry registry = BuildRegistry();

		// Act / Assert
		Assert.Equal([SetupStepRole.Paging, SetupStepRole.Width], Platform(registry, ARISTA_KEY).Setup.Select(static step => step.Role));
		Assert.Equal([SetupStepRole.Width, SetupStepRole.Paging], Platform(registry, CISCO_KEY).Setup.Select(static step => step.Role));
	}

	// The texts of the nine parts of a description, each under the path that leads to it.
	private static SortedDictionary<string, string> TextsOf(PlatformDescriptor platform)
	{
		SortedDictionary<string, string> texts = new(StringComparer.Ordinal);
		foreach (string part in _comparedParts)
		{
			PropertyInfo? property = typeof(PlatformDescriptor).GetProperty(part, BindingFlags.Public | BindingFlags.Instance);
			Assert.NotNull(property);
			object? value = part == "Setup" ? platform.Setup.OrderByDescending(static step => step.Role).ToArray() : property.GetValue(platform);
			Flatten(part, value, texts, 0);
		}

		return texts;
	}

	// A text for a scalar, a length and a text per element for a collection, and the texts of the public properties for anything else.
	private static void Flatten(string path, object? value, SortedDictionary<string, string> texts, int depth)
	{
		Assert.True(depth <= MAX_DEPTH, $"The description is nested deeper than {MAX_DEPTH} levels at '{path}'.");
		if (value is null)
		{
			texts[path] = "<null>";
			return;
		}

		if (value is string text)
		{
			texts[path] = text;
			return;
		}

		if (value is IEnumerable items)
		{
			int count = 0;
			foreach (object? item in items)
			{
				Flatten($"{path}[{count}]", item, texts, depth + 1);
				count++;
			}

			texts[$"{path}.Count"] = count.ToString(CultureInfo.InvariantCulture);
			return;
		}

		Type type = value.GetType();
		if (type.IsPrimitive || type.IsEnum || value is TimeSpan)
		{
			texts[path] = Convert.ToString(value, CultureInfo.InvariantCulture) ?? "<null>";
			return;
		}

		foreach (PropertyInfo property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
		{
			if (property.GetIndexParameters().Length == 0)
			{
				Flatten($"{path}.{property.Name}", property.GetValue(value), texts, depth + 1);
			}
		}
	}

	private static bool IsDeliberate(string path) => _deliberateDifferences.Any(deliberate => IsUnder(path, deliberate));

	private static bool IsUnder(string path, string root) =>
		path == root || path.StartsWith(root + "[", StringComparison.Ordinal) || path.StartsWith(root + ".", StringComparison.Ordinal);

	private static string TextAt(SortedDictionary<string, string> texts, string path) => texts.TryGetValue(path, out string? text) ? text : "<missing>";

	private static string[] TextsUnder(SortedDictionary<string, string> texts, string root) => [.. texts.Where(pair => IsUnder(pair.Key, root)).Select(static pair => $"{pair.Key}={pair.Value}")];

	private static PlatformDescriptor Platform(DeviceDriverRegistry registry, string key)
	{
		Assert.True(registry.TryGetPlatform(key, out PlatformDescriptor? platform), $"The registry of the host holds no platform for '{key}'.");
		return platform;
	}

	// The registry of a host with the drivers of the umbrella (the Cisco ones too), on top of what AddNetTiller registers.
	private static DeviceDriverRegistry BuildRegistry()
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(static drivers => _ = drivers.AddDefaultDrivers());
		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<DeviceDriverRegistry>();
	}
}
