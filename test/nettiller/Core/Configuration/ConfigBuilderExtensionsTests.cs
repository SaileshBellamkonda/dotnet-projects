// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Tests of <see cref="ConfigBuilderExtensions"/>: what a plugin may add as a volatile-line rule or a secret-line rule, what is refused when the rule is added (with text that never repeats the pattern), and how
/// the rules are kept (once by value, with the device type cut of its transport suffix).
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigBuilderExtensionsTests
{
	private const string MARKER = "marker-9f3a-do-not-echo";

	private static ConfigRuleRegistry RegistryOf(IServiceCollection services) => ConfigRuleRegistry.For(services);

	#region AddVolatileLineRule: arguments

	/// <summary>
	/// Verifies that a missing builder or rule is refused before anything else is looked at.
	/// </summary>
	[Fact]
	public void AddVolatileLineRule_WithNullBuilderOrRule_Throws()
	{
		// Arrange
		INetTillerBuilder builder = new ServiceCollection().AddNetTillerWithDefaultDrivers();

		// Act
		ArgumentNullException noBuilder = Assert.Throws<ArgumentNullException>(() => ConfigBuilderExtensions.AddVolatileLineRule(null!, new VolatileLineRule("^a$")));
		ArgumentNullException noRule = Assert.Throws<ArgumentNullException>(() => builder.ConfigureConfigRules(static rules => rules.AddVolatileLineRule(null!)));

		// Assert
		Assert.Equal("builder", noBuilder.ParamName);
		Assert.Equal("rule", noRule.ParamName);
	}

	/// <summary>
	/// Verifies that the call returns the builder it was given, so that registration chains.
	/// </summary>
	[Fact]
	public void AddVolatileLineRule_WithAValidRule_ReturnsTheSameBuilderAndKeepsTheRule()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();

		// Act
		INetTillerBuilder returned = builder.ConfigureConfigRules(static rules => rules.AddVolatileLineRule(new VolatileLineRule(@"^! stamp \d+$", "vendor_x", "The device prints a counter that changes on every read.")));

		// Assert
		Assert.Same(builder, returned);
		VolatileLineRule kept = Assert.Single(RegistryOf(services).VolatileRules);
		Assert.Equal(@"^! stamp \d+$", kept.Pattern);
		Assert.Equal("vendor_x", kept.DeviceType);
		Assert.Equal("The device prints a counter that changes on every read.", kept.Evidence);
	}

	/// <summary>
	/// Verifies that a pattern that is null, empty or white space is refused with the fixed text.
	/// </summary>
	/// <param name="pattern">The pattern.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("\t\r\n")]
	public void AddVolatileLineRule_WithABlankPattern_IsRefusedWithFixedText(string? pattern)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		int registrations = services.Count;
		int records = FeatureLog.For(services).History.Count;

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => builder.ConfigureConfigRules(rules => rules.AddVolatileLineRule(new VolatileLineRule(pattern!))));

		// Assert
		Assert.Contains(ConfigBuilderExtensions.BLANK_PATTERN_MESSAGE, exception.Message, StringComparison.Ordinal);
		Assert.Equal("rule", exception.ParamName);
		Assert.Empty(RegistryOf(services).VolatileRules);
		Assert.Equal(registrations, services.Count);
		Assert.Equal(records, FeatureLog.For(services).History.Count);
	}

	/// <summary>
	/// Verifies the length cap: a pattern of exactly the cap is accepted, one character more is refused, and the text of the refusal names neither the pattern nor any part of it.
	/// </summary>
	[Fact]
	public void AddVolatileLineRule_AtAndOverTheLengthCap_AcceptsTheCapAndRefusesMore()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		string atCap = new('a', ConfigBuilderExtensions.MAX_PATTERN_LENGTH);
		string overCap = new('b', ConfigBuilderExtensions.MAX_PATTERN_LENGTH + 1);

		// Act
		_ = builder.ConfigureConfigRules(rules => rules.AddVolatileLineRule(new VolatileLineRule(atCap)));
		ArgumentException exception = Assert.Throws<ArgumentException>(() => builder.ConfigureConfigRules(rules => rules.AddVolatileLineRule(new VolatileLineRule(overCap))));

		// Assert
		Assert.Equal(1024, ConfigBuilderExtensions.MAX_PATTERN_LENGTH);
		_ = Assert.Single(RegistryOf(services).VolatileRules);
		Assert.Contains(ConfigBuilderExtensions.PATTERN_TOO_LONG_MESSAGE, exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("bbbbbbbbbb", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a pattern that is not a regular expression is refused with the fixed text, that the message does not repeat the pattern, and that the parser's own exception, which does repeat it, is not chained.
	/// </summary>
	[Fact]
	public void AddVolatileLineRule_WithAnUnparsablePattern_IsRefusedWithoutEchoingIt()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => builder.ConfigureConfigRules(static rules => rules.AddVolatileLineRule(new VolatileLineRule($"^{MARKER}("))));

		// Assert
		Assert.Contains(ConfigBuilderExtensions.INVALID_PATTERN_MESSAGE, exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(MARKER, exception.Message, StringComparison.Ordinal);
		Assert.Null(exception.InnerException);
		Assert.Empty(RegistryOf(services).VolatileRules);
	}

	/// <summary>
	/// Verifies that a pattern the linear-time engine cannot run (a lookaround, a back reference) is refused for a volatile-line rule, because a timeout of the backtracking engine inside the hash would make the hash
	/// nondeterministic; the message is fixed text and the pattern is not repeated.
	/// </summary>
	/// <param name="pattern">A pattern with a construct that only the backtracking engine runs (a lookaround, a back reference, an atomic group, a conditional); it carries the marker.</param>
	[Theory]
	[InlineData("^marker-9f3a-do-not-echo(?=\\d)")]
	[InlineData("^(?!marker-9f3a-do-not-echo)\\w+$")]
	[InlineData("(?<=marker-9f3a-do-not-echo)x")]
	[InlineData("^(marker-9f3a-do-not-echo)\\1$")]
	[InlineData("^(?>marker-9f3a-do-not-echo)x")]
	[InlineData("^(a)?(?(1)b|c)marker-9f3a-do-not-echo$")]
	public void AddVolatileLineRule_WithAPatternThatIsNotLinearTime_IsRefusedWithoutEchoingIt(string pattern)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => builder.ConfigureConfigRules(rules => rules.AddVolatileLineRule(new VolatileLineRule(pattern))));

		// Assert
		Assert.Contains(ConfigBuilderExtensions.NOT_LINEAR_TIME_MESSAGE, exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(MARKER, exception.Message, StringComparison.Ordinal);
		Assert.Null(exception.InnerException);
		Assert.Empty(RegistryOf(services).VolatileRules);
	}

	/// <summary>
	/// Verifies that a device type that is empty or white space is refused: read as "every device type" it would widen the rule without anyone asking.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("")]
	[InlineData("  ")]
	public void AddVolatileLineRule_WithABlankDeviceType_IsRefused(string deviceType)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => builder.ConfigureConfigRules(rules => rules.AddVolatileLineRule(new VolatileLineRule("^a$", deviceType))));

		// Assert
		Assert.Contains(ConfigBuilderExtensions.INVALID_DEVICE_TYPE_MESSAGE, exception.Message, StringComparison.Ordinal);
		Assert.Empty(RegistryOf(services).VolatileRules);
	}

	#endregion

	#region AddVolatileLineRule: how the rules are kept

	/// <summary>
	/// Verifies that the device type is stored without the white space around it and otherwise as it was written, a protocol suffix included: a name is a name, as the options of the normalizer treat their keys.
	/// </summary>
	/// <param name="given">The device type as the plugin wrote it.</param>
	/// <param name="stored">The device type that is kept.</param>
	[Theory]
	[InlineData("vendor_x", "vendor_x")]
	[InlineData("  Vendor_X ", "Vendor_X")]
	[InlineData("vendor_x_serial", "vendor_x_serial")]
	public void AddVolatileLineRule_WithAnyDeviceType_KeepsItTrimmed(string given, string stored)
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureConfigRules(rules => rules.AddVolatileLineRule(new VolatileLineRule("^a$", given)));

		// Assert
		Assert.Equal(stored, Assert.Single(RegistryOf(services).VolatileRules).DeviceType);
	}

	/// <summary>
	/// Verifies that a rule without a device type stays without one: it applies to every device type.
	/// </summary>
	[Fact]
	public void AddVolatileLineRule_WithoutADeviceType_KeepsNone()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureConfigRules(static rules => rules.AddVolatileLineRule(new VolatileLineRule("^a$")));

		// Assert
		Assert.Null(Assert.Single(RegistryOf(services).VolatileRules).DeviceType);
	}

	/// <summary>
	/// Verifies that the same rule is kept once however it is spelled: a new instance with equal values, a device type that differs only by case, and other evidence, which
	/// changes nothing a device sees. The first rule is the one that is kept.
	/// </summary>
	[Fact]
	public void AddVolatileLineRule_TheSameRuleAgain_IsKeptOnce()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();

		// Act
		_ = builder
			.ConfigureConfigRules(static rules => rules.AddVolatileLineRule(new VolatileLineRule("^a$", "vendor_x", "first"))
			.AddVolatileLineRule(new VolatileLineRule("^a$", "vendor_x", "first"))
			.AddVolatileLineRule(new VolatileLineRule("^a$", "VENDOR_X", "other words")));

		// Assert
		VolatileLineRule kept = Assert.Single(RegistryOf(services).VolatileRules);
		Assert.Equal("first", kept.Evidence);
	}

	/// <summary>
	/// Verifies that rules which differ in the pattern, or in the device type (including none against one), are all kept, in the order they were added.
	/// </summary>
	[Fact]
	public void AddVolatileLineRule_DifferentRules_AreAllKeptInOrder()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();

		// Act
		_ = builder
			.ConfigureConfigRules(static rules => rules.AddVolatileLineRule(new VolatileLineRule("^a$", "vendor_x"))
			.AddVolatileLineRule(new VolatileLineRule("^b$", "vendor_x"))
			.AddVolatileLineRule(new VolatileLineRule("^a$", "vendor_y"))
			.AddVolatileLineRule(new VolatileLineRule("^a$"))
			.AddVolatileLineRule(new VolatileLineRule("^A$", "vendor_x")));

		// Assert
		Assert.Equal(["^a$|vendor_x", "^b$|vendor_x", "^a$|vendor_y", "^a$|", "^A$|vendor_x"], RegistryOf(services).VolatileRules.Select(static rule => rule.Pattern + "|" + rule.DeviceType));
	}

	/// <summary>
	/// Verifies that a rule added through a keyed builder lands in the same registry as one added through the default builder: the rules belong to the service collection, not to a credential domain.
	/// </summary>
	[Fact]
	public void AddVolatileLineRule_FromTwoCredentialDomains_IsOneRegistryAndOneRule()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder shared = services.AddNetTillerWithDefaultDrivers();
		INetTillerBuilder lab = services.AddNetTiller(serviceKey: "lab");

		// Act
		_ = shared.ConfigureConfigRules(static rules => rules.AddVolatileLineRule(new VolatileLineRule("^a$", "vendor_x")));
		_ = lab.ConfigureConfigRules(static rules => rules.AddVolatileLineRule(new VolatileLineRule("^a$", "vendor_x")));
		_ = lab.ConfigureConfigRules(static rules => rules.AddVolatileLineRule(new VolatileLineRule("^b$")));

		// Assert
		Assert.Equal(1, services.Count(static descriptor => descriptor.ServiceType == typeof(ConfigRuleRegistry)));
		Assert.Equal(2, RegistryOf(services).VolatileRules.Count);
	}

	#endregion

	#region AddSecretLineRule

	/// <summary>
	/// Verifies that a missing builder or rule is refused.
	/// </summary>
	[Fact]
	public void AddSecretLineRule_WithNullBuilderOrRule_Throws()
	{
		// Arrange
		INetTillerBuilder builder = new ServiceCollection().AddNetTillerWithDefaultDrivers();

		// Act
		ArgumentNullException noBuilder = Assert.Throws<ArgumentNullException>(() => ConfigBuilderExtensions.AddSecretLineRule(null!, new SecretLineRule("^a$")));
		ArgumentNullException noRule = Assert.Throws<ArgumentNullException>(() => builder.ConfigureConfigRules(static rules => rules.AddSecretLineRule(null!)));

		// Assert
		Assert.Equal("builder", noBuilder.ParamName);
		Assert.Equal("rule", noRule.ParamName);
	}

	/// <summary>
	/// Verifies that the call returns the builder it was given and keeps the rule.
	/// </summary>
	[Fact]
	public void AddSecretLineRule_WithAValidRule_ReturnsTheSameBuilderAndKeepsTheRule()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();

		// Act
		INetTillerBuilder returned = builder.ConfigureConfigRules(static rules => rules.AddSecretLineRule(new SecretLineRule(@"^site-token (?<secret>\S+)$", "The vendor prints its site token in the clear.")));

		// Assert
		Assert.Same(builder, returned);
		SecretLineRule kept = Assert.Single(RegistryOf(services).SecretRules);
		Assert.Equal(@"^site-token (?<secret>\S+)$", kept.Pattern);
		Assert.Equal("The vendor prints its site token in the clear.", kept.Evidence);
		Assert.Equal([@"^site-token (?<secret>\S+)$"], RegistryOf(services).SecretRules.Select(static rule => rule.Pattern));
	}

	/// <summary>
	/// Verifies that a pattern that is null, empty or white space is refused with the fixed text.
	/// </summary>
	/// <param name="pattern">The pattern.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData(" \t ")]
	public void AddSecretLineRule_WithABlankPattern_IsRefusedWithFixedText(string? pattern)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		int registrations = services.Count;
		int records = FeatureLog.For(services).History.Count;

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => builder.ConfigureConfigRules(rules => rules.AddSecretLineRule(new SecretLineRule(pattern!))));

		// Assert
		Assert.Contains(ConfigBuilderExtensions.BLANK_PATTERN_MESSAGE, exception.Message, StringComparison.Ordinal);
		Assert.Empty(RegistryOf(services).SecretRules);
		Assert.Equal(registrations, services.Count);
		Assert.Equal(records, FeatureLog.For(services).History.Count);
	}

	/// <summary>
	/// Verifies the length cap of a secret-line rule: exactly the cap is accepted, one more is refused with fixed text.
	/// </summary>
	[Fact]
	public void AddSecretLineRule_AtAndOverTheLengthCap_AcceptsTheCapAndRefusesMore()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		string atCap = new('a', ConfigBuilderExtensions.MAX_PATTERN_LENGTH);
		string overCap = new('b', ConfigBuilderExtensions.MAX_PATTERN_LENGTH + 1);

		// Act
		_ = builder.ConfigureConfigRules(rules => rules.AddSecretLineRule(new SecretLineRule(atCap)));
		ArgumentException exception = Assert.Throws<ArgumentException>(() => builder.ConfigureConfigRules(rules => rules.AddSecretLineRule(new SecretLineRule(overCap))));

		// Assert
		_ = Assert.Single(RegistryOf(services).SecretRules);
		Assert.Contains(ConfigBuilderExtensions.PATTERN_TOO_LONG_MESSAGE, exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("bbbbbbbbbb", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a secret-line pattern that is not a regular expression is refused, never skipped (skipping it would leak what it was meant to hide), without repeating the pattern and without chaining the
	/// parser's exception.
	/// </summary>
	[Fact]
	public void AddSecretLineRule_WithAnUnparsablePattern_IsRefusedWithoutEchoingIt()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => builder.ConfigureConfigRules(static rules => rules.AddSecretLineRule(new SecretLineRule($"^{MARKER}("))));

		// Assert
		Assert.Contains(ConfigBuilderExtensions.INVALID_PATTERN_MESSAGE, exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(MARKER, exception.Message, StringComparison.Ordinal);
		Assert.Null(exception.InnerException);
		Assert.Empty(RegistryOf(services).SecretRules);
	}

	/// <summary>
	/// Verifies that a secret-line rule follows the compile rules of the redactor, which runs a lookaround or a back reference with a match timeout and masks a line on which it times out: such a pattern is accepted, unlike
	/// a volatile-line pattern.
	/// </summary>
	/// <param name="pattern">A pattern that only the backtracking engine runs.</param>
	[Theory]
	[InlineData(@"^token (?<secret>\S+)(?=;)")]
	[InlineData(@"^(?<secret>\w+) \1$")]
	public void AddSecretLineRule_WithAPatternThatIsNotLinearTime_IsAccepted(string pattern)
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureConfigRules(rules => rules.AddSecretLineRule(new SecretLineRule(pattern)));

		// Assert
		Assert.Equal(pattern, Assert.Single(RegistryOf(services).SecretRules).Pattern);
	}

	/// <summary>
	/// Verifies that the same secret-line pattern is kept once, whatever its evidence, and that different patterns are all kept in the order they were added.
	/// </summary>
	[Fact]
	public void AddSecretLineRule_TheSamePatternAgain_IsKeptOnce()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder shared = services.AddNetTillerWithDefaultDrivers();
		INetTillerBuilder lab = services.AddNetTiller(serviceKey: "lab");

		// Act
		_ = shared.ConfigureConfigRules(static rules => rules.AddSecretLineRule(new SecretLineRule("^a (?<secret>.+)$", "first")).AddSecretLineRule(new SecretLineRule("^b (?<secret>.+)$")));
		_ = lab.ConfigureConfigRules(static rules => rules.AddSecretLineRule(new SecretLineRule("^a (?<secret>.+)$", "second")).AddSecretLineRule(new SecretLineRule("^A (?<secret>.+)$")));

		// Assert
		Assert.Equal(["^a (?<secret>.+)$", "^b (?<secret>.+)$", "^A (?<secret>.+)$"], RegistryOf(services).SecretRules.Select(static rule => rule.Pattern));
		Assert.Equal("first", RegistryOf(services).SecretRules[0].Evidence);
	}

	#endregion

	#region The records

	/// <summary>
	/// Verifies that the rules are values: two records with equal members are equal, which is what lets a plugin create its rules on every call.
	/// </summary>
	[Fact]
	public void Rules_WithEqualMembers_AreEqual()
	{
		// Arrange / Act / Assert
		Assert.Equal(new VolatileLineRule("^a$", "vendor_x", "why"), new VolatileLineRule("^a$", "vendor_x", "why"));
		Assert.NotEqual(new VolatileLineRule("^a$", "vendor_x"), new VolatileLineRule("^a$", "vendor_y"));
		Assert.Equal(new SecretLineRule("^a$", "why"), new SecretLineRule("^a$", "why"));
		Assert.NotEqual(new SecretLineRule("^a$"), new SecretLineRule("^b$"));
	}

	#endregion
}
