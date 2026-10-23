// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Contracts;

/// <summary>
/// Tests of the driver contract suite itself: a platform of the tests' own making that is complete passes every scenario, and the same platform made incomplete in one place fails the scenario of that place with
/// a message that says where. Every scenario has at least one such failing example.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DriverContractSuiteTests
{
	private const string DESCRIPTOR = "Descriptor_Validated_ReportsNoViolation";

	private const string KEYS = "Keys_OfThePlatform_AreRegisteredAsTheNameAndTheAliases";

	private const string DETECTION = "Detection_OfThePlatform_HasCompilingSignaturesUnlessItIsGeneric";

	private const string EXTENSIONS = "Extensions_OfThePlatform_AreValidAndDeclared";

	private const string FILE_TRANSFER = "FileTransfer_OfThePlatform_NamesACommandSetOfTheRegistryOrNone";

	private const string TEMPLATES = "Templates_OfThePlatform_ResolveOrAreDeclaredAbsent";

	private const string PROMPT = "Prompt_OfThePlatform_ReadsTheSamplesOfTheDevice";

	private const string LOGIN_STYLES = "Protocols_OfAnyName_AreAcceptedByTheLoginStylesOfTheDescription";

	private const string SETUP = "Setup_OnTheFakeClock_StaysWithinTheExpectedBudget";

	// An incomplete platform: the scenario that must fail, a name for the case, how the good platform is broken, and what the message must say.
	private static readonly (string Scenario, string Case, Func<TestDriverHarness, TestDriverHarness> Break, string Message)[] _failures =
	[
		(DESCRIPTOR, "extension-that-reports-a-violation", static h => h with { Descriptor = h.Descriptor.WithExtension(new TestDriverHarness.TestExtension(TestDriverHarness.EXTENSION_KEY, IsValid: false)) }, "Extensions[acme.window].Value"),
		(DESCRIPTOR, "blank-prompt-terminator", static h => h with { Descriptor = h.Descriptor with { Prompt = new PromptSpec { Terminators = [" "] } } }, "Prompt.Terminators[0]"),

		(KEYS, "alias-not-registered", static h => h with { Registry = TestDriverHarness.RegistryOf(h.Descriptor with { Aliases = [] }) }, "lacks the key(s) ['acme']"),
		(KEYS, "key-nobody-implies", static h => h with { Registry = TestDriverHarness.RegistryOf(h.Descriptor, configure: static builder => builder.AddAlias("acme_extra", TestDriverHarness.NAME)) }, "holds the key(s) ['acme_extra']"),

		(DETECTION, "no-signature", static h => h with { Descriptor = h.Descriptor with { Detection = [] } }, "carries no detection signature"),
		(DETECTION, "generic-with-a-signature", static h => h with { Capabilities = Declares(h, generic: true) }, "is declared generic, but carries 1 detection signature(s)"),
		(DETECTION, "pattern-does-not-compile", static h => h with { Descriptor = h.Descriptor with { Detection = [new DetectionSignature { Command = "show version", Pattern = "(" }] } }, "pattern of detection signature 0 of 'acme_os' does not compile"),
		(DETECTION, "priority-out-of-range", static h => h with { Descriptor = h.Descriptor with { Detection = [new DetectionSignature { Command = "show version", Pattern = "x", Priority = 100 }] } }, "has priority 100, outside 1 to 99"),

		(EXTENSIONS, "key-differs-from-the-dictionary-key", static h => h with { Descriptor = h.Descriptor with { Extensions = new Dictionary<string, IPlatformExtension> { [TestDriverHarness.EXTENSION_KEY] = new TestDriverHarness.TestExtension("acme.other") } } }, "Extensions[acme.window]: The key of an extension must equal the key it is held under."),
		(EXTENSIONS, "extension-that-reports-a-violation", static h => h with { Descriptor = h.Descriptor.WithExtension(new TestDriverHarness.TestExtension(TestDriverHarness.EXTENSION_KEY, IsValid: false)) }, "Extensions[acme.window].Value: The value of the test extension is refused."),
		(EXTENSIONS, "key-that-is-not-a-name", static h => h with { Descriptor = h.Descriptor with { Extensions = new Dictionary<string, IPlatformExtension> { ["Acme Window"] = new TestDriverHarness.TestExtension("Acme Window") } } }, "Extensions[0]"),
		(EXTENSIONS, "declared-key-is-missing", static h => h with { Capabilities = Declares(h, extensionKeys: [TestDriverHarness.EXTENSION_KEY, "acme.missing"]) }, "declares the extension key(s) ['acme.missing'], but the platform 'acme_os' carries no extension under them"),
		(EXTENSIONS, "undeclared-key-is-present", static h => h with { Capabilities = Declares(h, extensionKeys: []) }, "the platform 'acme_os' carries the extension key(s) ['acme.window'], which the harness does not declare"),
		(EXTENSIONS, "extension-attached-in-the-registry", static h => h with { Registry = TestDriverHarness.RegistryOf(h.Descriptor, configure: static builder => builder.AddExtension(TestDriverHarness.NAME, new TestDriverHarness.TestExtension("acme.attached"))) }, "carries the extension key(s) ['acme.attached'], which the harness does not declare"),

		(FILE_TRANSFER, "command-set-the-registry-does-not-hold", static h => h with { Descriptor = h.Descriptor with { FileTransferPlatform = "acme_files" } }, "names the file-transfer command set \"acme_files\", which the registry does not hold"),
		(FILE_TRANSFER, "named-but-declared-absent", static h => h with { Capabilities = Declares(h, fileTransfer: false) }, "declares that 'acme_os' cannot transfer files, but its descriptor names the file-transfer command set \"linux\""),
		(FILE_TRANSFER, "declared-but-not-named", static h => h with { Descriptor = h.Descriptor with { FileTransferPlatform = null } }, "names no file-transfer command set"),

		(TEMPLATES, "template-platform-without-templates", static h => h with { Registry = TestDriverHarness.RegistryOf(h.Descriptor with { TemplatePlatform = "acme_templates" }) }, "none of the template platforms of 'acme' (['acme_templates']) has templates"),
		(TEMPLATES, "templates-reached-but-declared-absent", static h => h with { Capabilities = Declares(h, templates: false) }, "declares no templates for 'acme_os', but a template platform of 'acme' (['linux']) has templates"),
		(TEMPLATES, "no-template-platform", static h => h with { Registry = TestDriverHarness.RegistryOf(h.Descriptor, static platform => new TestDriverHarness.TemplatingDriver(platform, static (_, _) => [])) }, "lists no template platform"),
		(TEMPLATES, "first-platform-is-not-the-drivers", static h => h with { Registry = TestDriverHarness.RegistryOf(h.Descriptor, static platform => new TestDriverHarness.TemplatingDriver(platform, static (_, _) => ["other", "linux"])) }, "the first template platform of"),
		(TEMPLATES, "duplicate-platform", static h => h with { Registry = TestDriverHarness.RegistryOf(h.Descriptor, static platform => new TestDriverHarness.TemplatingDriver(platform, static (driver, key) => [driver.GetTemplatePlatform(key), "LINUX", "linux"])) }, "the number of distinct template platforms of"),

		(PROMPT, "prompt-not-recognized", static h => h with { Descriptor = h.Descriptor with { Prompt = new PromptSpec { Terminators = ["$"], Pattern = @"\$[ \t]*\z" } } }, "do not recognize it"),
		(PROMPT, "wrong-mode", static h => h with { PromptSamples = [new DriverPromptSample { Text = "acme#", Mode = PlatformMode.Config }] }, "the mode read from prompt sample 0 \"acme#\": expected Config but was User"),
		(PROMPT, "output-taken-for-a-prompt", static h => h with { PromptSamples = [new DriverPromptSample { Text = "acme#", IsPrompt = false }] }, "is not a prompt, but the prompt rules of 'acme_os' take it for one"),
		(PROMPT, "pattern-does-not-compile", static h => h with { Descriptor = h.Descriptor with { Prompt = new PromptSpec { Pattern = "(" } } }, "prompt pattern of 'acme_os' does not compile"),

		(LOGIN_STYLES, "descriptor-refuses-the-dialog-the-registry-accepts", static h => h with { Descriptor = h.Descriptor with { AcceptedLogins = [TransportLoginStyle.TransportAuthenticated] } }, "the session of 'acme' over a protocol that logs in as InBandDialog was not refused, but the descriptor does not accept that login style"),
		(LOGIN_STYLES, "descriptor-refuses-the-transport-login-the-registry-accepts", static h => h with { Descriptor = h.Descriptor with { AcceptedLogins = [TransportLoginStyle.InBandDialog] } }, "the session of 'acme' over a protocol that logs in as TransportAuthenticated was not refused, but the descriptor does not accept that login style"),
		(LOGIN_STYLES, "registry-refuses-the-dialog-the-descriptor-accepts", static h => h with { Registry = TestDriverHarness.RegistryOf(h.Descriptor with { AcceptedLogins = [TransportLoginStyle.TransportAuthenticated] }) }, "the session of 'acme' over a protocol that logs in as InBandDialog was refused (The driver of this device type does not support the session protocol of this credential domain. Select a protocol that the driver supports with the matching Use...Protocol verb, or use another device type.), but the descriptor accepts that login style"),
		(LOGIN_STYLES, "registry-refuses-the-transport-login-the-descriptor-accepts", static h => h with { Registry = TestDriverHarness.RegistryOf(h.Descriptor with { AcceptedLogins = [TransportLoginStyle.InBandDialog] }) }, "the session of 'acme' over a protocol that logs in as TransportAuthenticated was refused (The driver of this device type does not support the session protocol of this credential domain. Select a protocol that the driver supports with the matching Use...Protocol verb, or use another device type.), but the descriptor accepts that login style"),
		(LOGIN_STYLES, "session-fails-before-it-uses-the-transport", static h => h with { Registry = RegistryThatFailsToOpen(h.Descriptor) }, "the session of 'acme' over a protocol that logs in as TransportAuthenticated never used the transport, but the descriptor accepts that login style"),

		(SETUP, "session-over-budget", static h => h with { Registry = TestDriverHarness.RegistryOf(h.Descriptor with { Setup = [new SetupStep { Command = "terminal length 0", Role = SetupStepRole.Paging }] }, static platform => new DescriptorDriver(platform)) }, "acme_os over ssh: opening cost"),
		(SETUP, "session-cannot-be-opened", static h => h with { Registry = TestDriverHarness.RegistryOf(h.Descriptor, static platform => new DescriptorDriver(platform)), SetupSamples = [TestDriverHarness.Quiet(TestDriverHarness.NAME) with { OpenDevice = static clock => new ScriptedDeviceTransport(clock) { Responder = static _ => [] } }] }, "acme_os: opening the session over the scripted device failed with"),
	];

	/// <summary>Gets the failing examples: the scenario that must fail and the name of the case.</summary>
	/// <value>One row for each example.</value>
	public static TheoryData<string, string> Failures
	{
		get
		{
			TheoryData<string, string> rows = new();
			foreach ((string scenario, string name, _, _) in _failures)
			{
				rows.Add(scenario, name);
			}

			return rows;
		}
	}

	/// <summary>Gets the scenarios of the suite.</summary>
	/// <value>The names.</value>
	public static TheoryData<string> Scenarios => [.. DriverContractScenarios.All.Select(static scenario => scenario.Name)];

	/// <summary>Gets each scenario of the suite with each of the two login styles a platform may accept alone.</summary>
	/// <value>One row for each scenario and style.</value>
	public static TheoryData<string, TransportLoginStyle> ScenariosAndLoginStyles
	{
		get
		{
			TheoryData<string, TransportLoginStyle> rows = new();
			foreach (ContractScenario<IDriverContractHarness> scenario in DriverContractScenarios.All)
			{
				rows.Add(scenario.Name, TransportLoginStyle.TransportAuthenticated);
				rows.Add(scenario.Name, TransportLoginStyle.InBandDialog);
			}

			return rows;
		}
	}

	/// <summary>
	/// Verifies that the platform of the tests' own making passes every scenario, so that a failure below is caused by the one place where it was made incomplete.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(Scenarios))]
	public async Task Scenario_OnACompletePlatform_Passes(string scenario)
	{
		// Arrange
		await using TestDriverHarness harness = new();

		// Act
		Exception? failure = await Record.ExceptionAsync(() => DriverContractScenarios.Find(scenario).RunAsync(harness, TestSessions.Token));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies that a platform that accepts one login style only passes every scenario, so that the session protocol that logs in the other way is expected to be refused, and is.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <param name="style">The one login style the platform accepts.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(ScenariosAndLoginStyles))]
	public async Task Scenario_OnAPlatformThatAcceptsOneLoginStyleOnly_Passes(string scenario, TransportLoginStyle style)
	{
		// Arrange
		await using TestDriverHarness harness = TestDriverHarness.AcceptingOnly(style);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => DriverContractScenarios.Find(scenario).RunAsync(harness, TestSessions.Token));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies that a platform that declares everything it may leave out as absent, and carries none of it, passes every scenario.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(Scenarios))]
	public async Task Scenario_OnAPlatformThatDeclaresEverythingAbsent_Passes(string scenario)
	{
		// Arrange
		await using TestDriverHarness harness = TestDriverHarness.Bare();

		// Act
		Exception? failure = await Record.ExceptionAsync(() => DriverContractScenarios.Find(scenario).RunAsync(harness, TestSessions.Token));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies that a platform made incomplete in one place fails the scenario of that place, and that the message starts with the name of the scenario and says what is wrong.
	/// </summary>
	/// <param name="scenario">The name of the scenario that must fail.</param>
	/// <param name="name">The name of the case.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(Failures))]
	public async Task Scenario_OnAnIncompletePlatform_FailsWithAMessageThatSaysWhere(string scenario, string name)
	{
		// Arrange
		(string _, string _, Func<TestDriverHarness, TestDriverHarness> breakIt, string message) = _failures.Single(failure => failure.Scenario == scenario && failure.Case == name);
		await using TestDriverHarness complete = new();
		await using TestDriverHarness harness = breakIt(complete);

		// Act
		ContractViolationException violation = await Assert.ThrowsAsync<ContractViolationException>(() => DriverContractScenarios.Find(scenario).RunAsync(harness, TestSessions.Token));

		// Assert
		Assert.StartsWith(scenario + ": ", violation.Message, StringComparison.Ordinal);
		Assert.Contains(message, violation.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that every scenario of the suite has a failing example, so a scenario that can never fail is found.
	/// </summary>
	[Fact]
	public void EveryScenario_HasAtLeastOneFailingExample()
	{
		// Act
		string[] withExample = [.. _failures.Select(static failure => failure.Scenario).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal([.. DriverContractScenarios.All.Select(static scenario => scenario.Name).Order(StringComparer.Ordinal)], withExample);
		Assert.Equal(_failures.Length, _failures.Select(static failure => (failure.Scenario, failure.Case)).Distinct().Count());
	}

	/// <summary>
	/// Verifies that a harness without prompt samples ends the prompt scenario as not applicable, and one without a scripted device ends the setup scenario so, with the reason, instead of passing.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <param name="reason">What the reason must say.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[InlineData(PROMPT, "no prompt sample")]
	[InlineData(SETUP, "no scripted device")]
	public async Task Scenario_WithoutTheDataItNeeds_IsNotApplicable(string scenario, string reason)
	{
		// Arrange
		await using TestDriverHarness harness = new() { PromptSamples = [], SetupSamples = [] };

		// Act
		ContractNotApplicableException notApplicable = await Assert.ThrowsAsync<ContractNotApplicableException>(() => DriverContractScenarios.Find(scenario).RunAsync(harness, TestSessions.Token));

		// Assert
		Assert.Contains(reason, notApplicable.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the template resolution is skipped, and the shape of the lookup still checked, when the harness does not know the template platforms of the host.
	/// </summary>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Fact]
	public async Task Templates_WithoutTheKnownTemplatePlatforms_ChecksTheShapeOnly()
	{
		// Arrange
		await using TestDriverHarness unknown = new() { TemplatePlatforms = null, Capabilities = new DriverContractCapabilities { ExtensionKeys = [TestDriverHarness.EXTENSION_KEY], HasTemplates = false, HasFileTransfer = true } };
		await using TestDriverHarness shapeless = unknown with { Registry = TestDriverHarness.RegistryOf(unknown.Descriptor, static platform => new TestDriverHarness.TemplatingDriver(platform, static (_, _) => [])) };

		// Act
		Exception? failure = await Record.ExceptionAsync(() => DriverContractScenarios.Find(TEMPLATES).RunAsync(unknown, TestSessions.Token));
		ContractViolationException violation = await Assert.ThrowsAsync<ContractViolationException>(() => DriverContractScenarios.Find(TEMPLATES).RunAsync(shapeless, TestSessions.Token));

		// Assert
		Assert.Null(failure);
		Assert.Contains("lists no template platform", violation.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the lookup and the guards of the scenario list: a name finds its scenario, an unknown or blank name is refused, and every scenario states its clause.
	/// </summary>
	[Fact]
	public void Find_WithAKnownOrUnknownName_ReturnsTheScenarioOrRefuses()
	{
		// Assert
		Assert.Same(DriverContractScenarios.All[0], DriverContractScenarios.Find(DriverContractScenarios.All[0].Name));
		Assert.Throws<ArgumentException>(() => DriverContractScenarios.Find("No_Such_Scenario"));
		Assert.Throws<ArgumentException>(() => DriverContractScenarios.Find(" "));
		Assert.All(DriverContractScenarios.All, static scenario => Assert.True(scenario.Clause.Length > 20));
	}

	// A registry whose driver factory fails with an exception that is no refusal from the first session it is asked to open: the platform of each key is read once first (one creation for each key), so the failure falls on the open, which then ends without the transport used.
	private static DeviceDriverRegistry RegistryThatFailsToOpen(PlatformDescriptor descriptor)
	{
		int created = 0;
		int reads = 1 + descriptor.Aliases.Count;
		return TestDriverHarness.RegistryOf(descriptor, platform => ++created > reads ? throw new InvalidOperationException("The driver cannot be created for a session.") : new TestDriverHarness.QuietDriver(platform));
	}

	private static DriverContractCapabilities Declares(TestDriverHarness harness, bool? generic = null, string[]? extensionKeys = null, bool? templates = null, bool? fileTransfer = null) =>
		new()
		{
			IsGeneric = generic ?? harness.Capabilities.IsGeneric,
			ExtensionKeys = extensionKeys ?? harness.Capabilities.ExtensionKeys,
			HasTemplates = templates ?? harness.Capabilities.HasTemplates,
			HasFileTransfer = fileTransfer ?? harness.Capabilities.HasFileTransfer,
		};
}
