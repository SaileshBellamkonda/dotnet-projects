// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Tests of the prompt data of the <c>cisco_asa</c> platform: the rules that read the mode from the prompt, with the configuration rule that asks for the whole word <c>(config</c> where the shared Cisco rule takes <c>(conf</c>, and the part of the
/// prompt that the base prompt drops.
/// </summary>
/// <remarks>
/// <para>
/// The rows read the data of the platform description, so they hold for every session that uses it. The mode of a prompt is the mode of the first rule that matches, in the order of the description; a prompt that no rule matches has no mode. The base prompt of the session
/// is the prompt without the part that the strip pattern matches at its end; the strip pattern keeps the shorter <c>(conf</c>, so it drops the mode from every prompt that opens a parenthesis with those letters. The tests that read the base prompt that the session found are in
/// the test project of the core.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoAsaPromptPatternTests
{
	/// <summary>
	/// Verifies the order of the rules of the description: configuration mode first, then the privileged mode and the user mode.
	/// </summary>
	[Fact]
	public void Modes_OfThePlatform_AreConfigurationPrivilegedAndUserInThatOrder()
	{
		// Arrange
		IReadOnlyList<ModeRule> modes = CiscoAsaPlatform.Descriptor.Prompt.Modes;

		// Act
		PlatformMode[] order = [.. modes.Select(static rule => rule.Mode)];

		// Assert
		Assert.Equal([PlatformMode.Config, PlatformMode.Enable, PlatformMode.User], order);
	}

	/// <summary>
	/// Verifies how the prompt reads the mode: a configuration prompt of any depth that opens with <c>(config</c> and a security context that adds its name to the host are the configuration mode; a mode name that stops short of the word, such as <c>(conf)</c>
	/// or <c>(conf-if)</c>, which the shared Cisco rule would take, is not, and a prompt that is not a clean prompt has no mode.
	/// </summary>
	/// <param name="prompt">The prompt text.</param>
	/// <param name="expected">The mode that the first matching rule names, or <c>None</c> when no rule matches.</param>
	[Theory]
	[InlineData("ciscoasa(config)#", "Config")]
	[InlineData("ciscoasa(config)# ", "Config")]
	[InlineData("ciscoasa(config)#\t", "Config")]
	[InlineData("ciscoasa(config-if)#", "Config")]
	[InlineData("ciscoasa(config-subif)# ", "Config")]
	[InlineData("ciscoasa/ctx1(config)#", "Config")]
	[InlineData("ciscoasa/ctx1(config-if)# ", "Config")]
	[InlineData("ciscoasa/pri/act(config)#", "Config")]
	[InlineData("ciscoasa(conf)#", "Enable")]
	[InlineData("ciscoasa(conf-if)#", "Enable")]
	[InlineData("ciscoasa(confi)#", "Enable")]
	[InlineData("ciscoasa(con)#", "Enable")]
	[InlineData("ciscoasa(Config)#", "Enable")]
	[InlineData("ciscoasa(config(x))#", "Enable")]
	[InlineData("ciscoasa(config)>", "User")]
	[InlineData("ciscoasa(config", "None")]
	[InlineData("ciscoasa(config)# x", "None")]
	[InlineData("ciscoasa#", "Enable")]
	[InlineData("ciscoasa# ", "Enable")]
	[InlineData("ciscoasa/ctx1#", "Enable")]
	[InlineData("ciscoasa>", "User")]
	[InlineData("ciscoasa/ctx1> ", "User")]
	[InlineData("ciscoasa", "None")]
	public void Modes_ReadTheModeFromThePromptText(string prompt, string expected)
	{
		// Arrange
		IReadOnlyList<ModeRule> modes = CiscoAsaPlatform.Descriptor.Prompt.Modes;

		// Act
		ModeRule? rule = modes.FirstOrDefault(candidate => Regex.IsMatch(prompt, candidate.Pattern, candidate.Options, TimeSpan.FromSeconds(2)));

		// Assert
		Assert.Equal(expected, rule is null ? "None" : rule.Mode.ToString());
	}

	/// <summary>
	/// Verifies the part of the prompt that the base prompt drops, as a literal: the mode of a configuration prompt, evaluated without options.
	/// </summary>
	[Fact]
	public void BasePromptStrip_OfThePlatform_IsTheModeOfTheConfigurationPromptRule()
	{
		// Arrange
		PromptSpec spec = CiscoAsaPlatform.Descriptor.Prompt;

		// Act
		// Assert
		Assert.Equal(@"\(config[^()\r\n]*\)", spec.BasePromptStrip);
		Assert.StartsWith(spec.BasePromptStrip!, CiscoAsaPlatform.CONFIG_PROMPT_PATTERN, StringComparison.Ordinal);
		Assert.Equal(RegexOptions.None, spec.BasePromptStripOptions);
	}

	/// <summary>
	/// Verifies what the strip leaves of a prompt: the base prompt keeps the host and the context of every prompt. A match that does not reach the end of the name drops nothing, as the engine does, and a name without the opening of a mode keeps all of it.
	/// </summary>
	/// <param name="prompt">The prompt without its terminator.</param>
	/// <param name="expectedBase">The base prompt that the strip leaves.</param>
	[Theory]
	[InlineData("ciscoasa(config)", "ciscoasa")]
	[InlineData("ciscoasa(config-if)", "ciscoasa")]
	[InlineData("ciscoasa(conf)", "ciscoasa(conf)")]
	[InlineData("ciscoasa(conf-if)", "ciscoasa(conf-if)")]
	[InlineData("ciscoasa(config)x", "ciscoasa(config)x")]
	[InlineData("ciscoasa(config(x))", "ciscoasa(config(x))")]
	[InlineData("ciscoasa(config)(config-if)", "ciscoasa(config)")]
	[InlineData("ciscoasa/ctx1(config)", "ciscoasa/ctx1")]
	[InlineData("ciscoasa/ctx1(config-if)", "ciscoasa/ctx1")]
	[InlineData("ciscoasa/pri/act(config)", "ciscoasa/pri/act")]
	[InlineData("(config)", "")]
	[InlineData("ciscoasa", "ciscoasa")]
	[InlineData("ciscoasa/ctx1", "ciscoasa/ctx1")]
	[InlineData("ciscoasa(con)", "ciscoasa(con)")]
	[InlineData("ciscoasa(Config)", "ciscoasa(Config)")]
	[InlineData("ciscoasa(config\nx", "ciscoasa(config\nx")]
	public void BasePromptStrip_DropsTheModeFromTheEndOfThePrompt(string prompt, string expectedBase)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(prompt);
		PromptSpec spec = CiscoAsaPlatform.Descriptor.Prompt;

		// Act
		Match match = Regex.Match(prompt, $@"(?:{spec.BasePromptStrip})\z", spec.BasePromptStripOptions, TimeSpan.FromSeconds(2));
		string basePrompt = match.Success && match.Length > 0 && match.Index + match.Length == prompt.Length ? prompt[..match.Index] : prompt;

		// Assert
		Assert.Equal(expectedBase, basePrompt);
	}
}
