// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Tests of the text patterns the four Cisco-style drivers (IOS, IOS XR, NX-OS and EOS) share: which replies are a rejected configuration line, which text is the question for the enable secret, and which text is the
/// message of a device without a login password.
/// </summary>
/// <remarks>Each row is a text the device prints; the expectation is what the driver does with it today, so a row that looks like a rejection to a reader but is not matched is a deliberate record of a gap.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoFamilyRejectionTests
{
	private static readonly string[] _deviceTypes = ["cisco_ios", "cisco_xr", "cisco_nxos", "arista_eos"];

	private static readonly (string Text, bool Rejected)[] _rejectionRows =
	[
		("% Invalid input detected at '^' marker.", true),
		("% Incomplete command.", true),
		("% Ambiguous command:  \"sh\"", true),
		("% Invalid command at '^' marker.", true),
		("% Incomplete", true),
		("%  Invalid input", true),
		("%Invalid input detected at '^' marker.", true),
		("%Incomplete command.", true),
		("%Ambiguous command:  \"sh\"", true),
		("%Invalid command at '^' marker.", true),
		("  % Invalid input detected at '^' marker.", true),
		("\t% Invalid command", true),
		("output\n% Invalid input detected at '^' marker.", true),
		("output\r\n% Incomplete command.", true),
		("%   Invalid input detected at '^' marker.", true),
		("%     Ambiguous command:  \"sh\"", true),
		("% Unknown command", false),
		("% Authorization failed", false),
		("% Command authorization failed", false),
		("% Unrecognized command", false),
		("% Bad IP address", false),
		("% Access denied", false),
		("% Error", false),
		("%Error opening the file", false),
		("% Wrong parameter found at '^' position", false),
		("Command rejected: not allowed", false),
		("% Invalid", false),
		("% Ambiguous", false),
		("% Cannot do that", false),
		("% No such configuration item(s)", false),
		("ERROR: not allowed", false),
		("Error: not allowed", false),
		("% INVALID INPUT detected", false),
		("% invalid input detected", false),
		("% incomplete command.", false),
		("router(config)# % Invalid input detected", false),
		("output\r% Invalid input detected at '^' marker.", false),
		("%\tInvalid input detected at '^' marker.", false),
		("% \tInvalid command", false),
		("%\nInvalid input detected at '^' marker.", false),
		("%\r\nIncomplete command.", false),
	];

	private static readonly (string Text, bool Asks)[] _secretQuestionRows =
	[
		("Password:", true),
		("Password: ", true),
		("PASSWORD:", true),
		("Enter enable password:", true),
		("Password for enable:", true),
		("Enable password required:", true),
		("banner line\r\nPassword:", true),
		("Secret:", false),
		("Passcode:", false),
		("Password", false),
		("Password:\r\n", false),
		("Password:\r\nrouter>", false),
	];

	/// <summary>Gets one row per driver and per text of the table of rejections.</summary>
	/// <returns>The device type, the text, and whether the default error pattern of the driver matches it.</returns>
	public static TheoryData<string, string, bool> RejectionRows()
	{
		TheoryData<string, string, bool> rows = [];
		foreach (string deviceType in _deviceTypes)
		{
			foreach ((string text, bool rejected) in _rejectionRows)
			{
				// NX-OS alone also refuses with a line that starts with Error:.
				rows.Add(deviceType, text, rejected || (deviceType == "cisco_nxos" && text.StartsWith("Error:", StringComparison.Ordinal)));
			}
		}

		return rows;
	}

	/// <summary>Gets one row per driver and per text of the table of questions for the enable secret.</summary>
	/// <returns>The device type, the text, and whether the question pattern of the driver matches it.</returns>
	public static TheoryData<string, string, bool> SecretQuestionRows()
	{
		TheoryData<string, string, bool> rows = [];
		string[] enableDeviceTypes = ["cisco_ios", "cisco_nxos", "arista_eos"];
		foreach (string deviceType in enableDeviceTypes)
		{
			foreach ((string text, bool asks) in _secretQuestionRows)
			{
				rows.Add(deviceType, text, asks);
			}
		}

		return rows;
	}

	/// <summary>
	/// Verifies, for the four drivers, which replies the default error pattern takes for a rejected configuration line: the four percent-sign rejections at the start of a line, with the spaces and the tabs in front of them
	/// and any number of spaces after the percent sign (a tab or a line end there makes no rejection), and nothing else: not another percent-sign reply, not a rejection in another case, not a rejection after other text on its line.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="text">The text the device prints.</param>
	/// <param name="expected">Whether the pattern matches the text.</param>
	[Theory]
	[MemberData(nameof(RejectionRows))]
	public void DefaultErrorPattern_ForTheCiscoFamily_MatchesOnlyTheRejectionAtTheStartOfALine(string deviceType, string text, bool expected)
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve(deviceType);
		Regex pattern = new(driver.DefaultErrorPattern, RegexOptions.Multiline, TimeSpan.FromSeconds(2));

		// Act
		bool matched = pattern.IsMatch(text);

		// Assert
		Assert.Equal(expected, matched);
	}

	/// <summary>
	/// Verifies, for the drivers that ask for an enable secret, which text is the question: a line with the word password that ends in a colon at the end of the text, in any case, with or without a space after the
	/// colon, and not another word, a word without the colon, or a question that something follows.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="text">The text the device prints.</param>
	/// <param name="expected">Whether the pattern matches the text.</param>
	[Theory]
	[MemberData(nameof(SecretQuestionRows))]
	public void Enable_ForTheCiscoFamily_RecognisesTheQuestionForTheSecretAtTheEndOfTheText(string deviceType, string text, bool expected)
	{
		// Arrange
		bool described = AllDrivers.Registry.TryGetPlatform(deviceType, out PlatformDescriptor? platform);
		Assert.True(described);
		EnableSpec enable = platform!.Enable!;

		// Act
		bool matched = Regex.IsMatch(text, enable.SecretPattern, enable.SecretPatternOptions, TimeSpan.FromSeconds(2));

		// Assert
		Assert.Equal(expected, matched);
	}

	/// <summary>
	/// Verifies the message of a device that has no login password: the words are found anywhere in the text, in any case, with the comma, and not without it.
	/// </summary>
	/// <param name="text">The text the device prints.</param>
	/// <param name="expected">Whether the pattern matches the text.</param>
	[Theory]
	[InlineData("Password required, but none set", true)]
	[InlineData("% Password required, but none set\r\n", true)]
	[InlineData("PASSWORD REQUIRED, BUT NONE SET", true)]
	[InlineData("login failed\r\nPassword required, but none set\r\nconnection closed", true)]
	[InlineData("Password required but none set", false)]
	[InlineData("Password is required", false)]
	public void DialogLoginSpec_NoPasswordPattern_MatchesTheMessageWithTheComma(string text, bool expected)
	{
		// Arrange
		DialogLoginSpec spec = CiscoPlatform.DialogLogin;

		// Act
		bool matched = Regex.IsMatch(text, spec.NoPasswordPattern!, RegexOptions.IgnoreCase, TimeSpan.FromSeconds(2));

		// Assert
		Assert.Equal(expected, matched);
	}

	/// <summary>
	/// Verifies that each platform of the family that logs in by dialog names the message of a device that has no login password, and that the default dialog names none.
	/// </summary>
	/// <param name="deviceType">The platform.</param>
	[Theory]
	[InlineData("cisco_ios")]
	[InlineData("cisco_nxos")]
	[InlineData("cisco_xr")]
	public void DialogLogin_OfAPlatformOfTheFamily_NamesTheMessageOfAMissingPassword(string deviceType)
	{
		// Arrange
		Assert.True(AllDrivers.Registry.TryGetPlatform(deviceType, out PlatformDescriptor? platform));

		// Act / Assert
		Assert.Equal(CiscoPlatform.NO_PASSWORD_PATTERN, platform.DialogLogin!.NoPasswordPattern);
		Assert.Null(new DialogLoginSpec().NoPasswordPattern);
	}
}
