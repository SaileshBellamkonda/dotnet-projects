// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Arista;

public sealed partial class AristaDataTests
{
	/// <summary>
	/// Verifies, for each text of the table, which texts the prompt rules of the platform take for the mode: the configuration prompt (also of a configuration session), the privileged prompt (also with the name of a pending session in parentheses), the user prompt and
	/// the shell prompt, each only at the end of the text and followed by blanks only, in the case written, so a line of output that merely contains a hash, a chunk that stops before the hash and a prompt that is followed by text are not a prompt of the mode.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="expected">The mode, or <see langword="null"/> when no rule takes the text.</param>
	[Theory]
	[InlineData("arista1>", PlatformMode.User)]
	[InlineData("arista1> ", PlatformMode.User)]
	[InlineData("arista1>\t ", PlatformMode.User)]
	[InlineData("arista1#", PlatformMode.Enable)]
	[InlineData("arista1# ", PlatformMode.Enable)]
	[InlineData("arista1#\t", PlatformMode.Enable)]
	[InlineData("show version\r\narista1#", PlatformMode.Enable)]
	[InlineData("arista1(s1)#", PlatformMode.Enable)]
	[InlineData("arista1(s2)# ", PlatformMode.Enable)]
	[InlineData("arista1(config)#", PlatformMode.Config)]
	[InlineData("arista1(config)# ", PlatformMode.Config)]
	[InlineData("arista1(config)#\t ", PlatformMode.Config)]
	[InlineData("arista1(config-if-Et1)# ", PlatformMode.Config)]
	[InlineData("arista1(config-s-s1)#", PlatformMode.Config)]
	[InlineData("arista1(config-s-s1-if-Et1)#", PlatformMode.Config)]
	[InlineData("loc1-core01-very-long-name(config-router-bgp)#", PlatformMode.Config)]
	[InlineData("arista1(conf)#", PlatformMode.Config)]
	[InlineData("arista1(config)#\r\n", null)]
	[InlineData("arista1(config)#\n", null)]
	[InlineData("arista1(config)# show", null)]
	[InlineData("arista1# show", null)]
	[InlineData("arista1>x", null)]
	[InlineData("arista1(Config)#", PlatformMode.Enable)]
	[InlineData("arista1(CONFIG)#", PlatformMode.Enable)]
	[InlineData("arista1(con)#", PlatformMode.Enable)]
	[InlineData("arista1(config", null)]
	[InlineData("arista1(config)", null)]
	[InlineData("arista1(config(x))#", PlatformMode.Enable)]
	[InlineData("arista1(config\r\n-if)#", PlatformMode.Enable)]
	[InlineData("arista1(config\n-if)#", PlatformMode.Enable)]
	[InlineData("arista1#\r\nshow", null)]
	[InlineData("[admin@arista1 ~]$ ", null)]
	[InlineData("no prompt at all", null)]
	[InlineData("", null)]
	public void Modes_OfThePlatform_TakeOnlyAPromptAtTheEndOfTheTextWithBlanksAfterIt(string text, PlatformMode? expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		PromptSpec spec = PlatformOf().Prompt;

		// Act
		PlatformMode? mode = spec.Modes.FirstOrDefault(rule => Regex.IsMatch(text, rule.Pattern, rule.Options, TimeSpan.FromSeconds(2)))?.Mode;

		// Assert
		Assert.Equal(expected, mode);
	}

	/// <summary>
	/// Verifies, for each text of the table, which texts the enter of the configuration mode is read to: a configuration prompt at the end of the text, with blanks after it, in the case written, and nothing else.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="expected">Whether the read ends there.</param>
	[Theory]
	[InlineData("configure terminal\r\narista1(config)#", true)]
	[InlineData("configure terminal\r\narista1(config)# ", true)]
	[InlineData("configure terminal\r\narista1(config)#\t ", true)]
	[InlineData("configure session s1\r\narista1(config-s-s1)# ", true)]
	[InlineData("configure terminal\r\nloc1-core01-very-long-name(config)#", true)]
	[InlineData("(config)#", true)]
	[InlineData("(conf)#", true)]
	[InlineData("configure terminal\r\n% Invalid input\r\narista1>", false)]
	[InlineData("configure terminal\r\narista1(s1)#", false)]
	[InlineData("arista1(config)#\r\nshow version", false)]
	[InlineData("arista1(config)#\r\n", false)]
	[InlineData("arista1(config)# x", false)]
	[InlineData("arista1(Config)#", false)]
	[InlineData("arista1(config(x))#", false)]
	[InlineData("arista1(config\r\n)#", false)]
	[InlineData("arista1(config)", false)]
	[InlineData("arista1#", false)]
	[InlineData("", false)]
	public void Config_EnterOfThePlatform_IsReadToAConfigurationPromptAtTheEndOfTheText(string text, bool expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		ConfigSpec config = Assert.IsAssignableFrom<ConfigSpec>(PlatformOf().Config);

		// Act
		bool matched = Regex.IsMatch(text, config.EnterExpect!, config.EnterExpectOptions, TimeSpan.FromSeconds(2));

		// Assert
		Assert.Equal(expected, matched);
	}

	/// <summary>
	/// Verifies, for each text of the table, which texts the secret question of the enable is read to: the word, any text on the line, a colon and blanks after it at the end of the text, in any letter case, and nothing else: no colon, text after the colon, a line end
	/// between the word and the colon, or a question that lies before the end.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="expected">Whether the text is the question.</param>
	[Theory]
	[InlineData("Password:", true)]
	[InlineData("password:", true)]
	[InlineData("PASSWORD:", true)]
	[InlineData("Password: ", true)]
	[InlineData("Password:\t ", true)]
	[InlineData("Enter password:", true)]
	[InlineData("Enable password for admin:", true)]
	[InlineData("enable\r\nPassword:", true)]
	[InlineData("Password :", true)]
	[InlineData("Password", false)]
	[InlineData("Password?", false)]
	[InlineData("Password: x", false)]
	[InlineData("Password:\r\n", false)]
	[InlineData("Password:\n", false)]
	[InlineData("Password:\r\narista1>", false)]
	[InlineData("Pass word:", false)]
	[InlineData("Passwor:", false)]
	[InlineData("password\r\n:", false)]
	[InlineData("password\n:", false)]
	[InlineData("Username:", false)]
	[InlineData("", false)]
	public void Enable_SecretQuestionOfThePlatform_IsTheWordAndAColonAtTheEndOfTheText(string text, bool expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		EnableSpec enable = Assert.IsAssignableFrom<EnableSpec>(PlatformOf().Enable);

		// Act
		bool matched = Regex.IsMatch(text, enable.SecretPattern, enable.SecretPatternOptions, TimeSpan.FromSeconds(2));

		// Assert
		Assert.Equal(expected, matched);
	}

	/// <summary>
	/// Verifies, for each text of the table, which lines the rejection patterns of the platform take for the answer of the device to a line of configuration: a line that starts after blanks with a percent sign, optional spaces (a tab or a line end between the sign and the phrase does not count) and one of four phrases, in the case written, and
	/// the line of a failed save that starts with the error mark; the third pattern is for the reply to the save only.
	/// </summary>
	/// <param name="text">The text of the reply.</param>
	/// <param name="line">Whether the text is a rejection of a configuration line.</param>
	/// <param name="save">Whether the text is a failure of the save.</param>
	[Theory]
	[InlineData("% Invalid input detected at '^' marker.", true, true)]
	[InlineData("%Invalid input", true, true)]
	[InlineData("%   Invalid input", true, true)]
	[InlineData("   % Invalid input", true, true)]
	[InlineData("\t% Invalid input", true, true)]
	[InlineData("% Invalid command", true, true)]
	[InlineData("% Incomplete command.", true, true)]
	[InlineData("% Incomplete", true, true)]
	[InlineData("% Ambiguous command:  \"s\"", true, true)]
	[InlineData("vlan 100\r\n% Invalid input", true, true)]
	[InlineData("vlan 100\n% Invalid input", true, true)]
	[InlineData("% Error opening nvram:/startup-config", false, true)]
	[InlineData("%Error", false, true)]
	[InlineData("  % Error: disk full", false, true)]
	[InlineData("% Incompletely", false, false)]
	[InlineData("% Ambiguous", false, false)]
	[InlineData("% invalid input", false, false)]
	[InlineData("% INVALID INPUT", false, false)]
	[InlineData("% Invalid", false, false)]
	[InlineData("x % Invalid input", false, false)]
	[InlineData("%% Invalid input", false, false)]
	[InlineData("%\tInvalid input", false, false)]
	[InlineData("%\nInvalid input", false, false)]
	[InlineData("%\tError", false, false)]
	[InlineData("%\nError", false, false)]
	[InlineData("# Invalid input", false, false)]
	[InlineData("Invalid input", false, false)]
	[InlineData("% Errors", false, false)]
	[InlineData("% error", false, false)]
	[InlineData("% Bad secret", false, false)]
	[InlineData("Copy completed successfully.", false, false)]
	[InlineData("", false, false)]
	public void ErrorPatterns_OfThePlatform_TakeTheLinesThatTheDeviceRejectsWith(string text, bool line, bool save)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		IReadOnlyList<ErrorPattern> patterns = PlatformOf().ErrorPatterns;

		// Act
		bool configLine = Regex.IsMatch(text, patterns[0].Pattern, patterns[0].Options, TimeSpan.FromSeconds(2));
		bool saveRejection = Regex.IsMatch(text, patterns[1].Pattern, patterns[1].Options, TimeSpan.FromSeconds(2));
		bool saveError = Regex.IsMatch(text, patterns[2].Pattern, patterns[2].Options, TimeSpan.FromSeconds(2));

		// Assert
		Assert.Equal(line, configLine);
		Assert.Equal(line, saveRejection);
		Assert.Equal(!line && save, saveError);
	}
}
