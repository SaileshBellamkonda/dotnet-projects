// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the dialog login part of a platform description: the defaults, what its patterns recognize, and the rules that the validator enforces.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DialogLoginSpecTests
{
	private static PlatformDescriptor WithDialogLogin(DialogLoginSpec? login) => GenericPlatform.Descriptor with { DialogLogin = login };

	private static string[] Paths(PlatformDescriptor descriptor) => [.. descriptor.Validate().Select(static violation => violation.Path)];

	/// <summary>
	/// Verifies that a login with every default validates on a platform that offers Telnet.
	/// </summary>
	[Fact]
	public void Validate_WithTheDefaultLogin_ReportsNothing()
	{
		// Arrange
		PlatformDescriptor descriptor = WithDialogLogin(new DialogLoginSpec());

		// Act
		IReadOnlyList<PlatformViolation> violations = descriptor.Validate();

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that a platform without a login description has none and still validates: a device reached raw exchanges nothing.
	/// </summary>
	[Fact]
	public void Validate_WithoutALogin_ReportsNothing()
	{
		// Arrange
		PlatformDescriptor descriptor = WithDialogLogin(login: null);

		// Act
		IReadOnlyList<PlatformViolation> violations = descriptor.Validate();

		// Assert
		Assert.Null(descriptor.DialogLogin);
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies what the default prompt for the user name recognizes at the end of a text, and what it leaves alone: a banner line, the echo of a user name, and a line that mentions the word and goes on.
	/// </summary>
	/// <param name="text">The text a device has printed so far.</param>
	/// <param name="expected">Whether the text ends in the prompt.</param>
	[Theory]
	[InlineData("Username: ", true)]
	[InlineData("\r\nUser Name:", true)]
	[InlineData("USER:", true)]
	[InlineData("lab-1 login: ", true)]
	[InlineData("*** Authorized access only ***\r\nAll activity is monitored.\r\n\r\nLogin:", true)]
	[InlineData("Last login: Fri Oct  9 10:00:00 2026 from 192.0.2.1\r\n", false)]
	[InlineData("Last login: Fri Oct  9 10:00:00 2026 from 192.0.2.1", false)]
	[InlineData("netops\r\n", false)]
	[InlineData("login", false)]
	[InlineData("Your username will expire in 3 days.\r\n", false)]
	public void UserNamePattern_Default_RecognizesOnlyAPromptAtTheEndOfTheText(string text, bool expected)
	{
		// Arrange
		Regex pattern = new(new DialogLoginSpec().UserNamePattern, RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));

		// Act
		bool matched = pattern.IsMatch(text);

		// Assert
		Assert.Equal(expected, matched);
	}

	/// <summary>
	/// Verifies what the default prompt for the password recognizes at the end of a text, and what it leaves alone: a notice that mentions the word, the echo of a user name that ends in it, and the message of
	/// a device that has no password.
	/// </summary>
	/// <param name="text">The text a device has printed so far.</param>
	/// <param name="expected">Whether the text ends in the prompt.</param>
	[Theory]
	[InlineData("Password: ", true)]
	[InlineData("netops\r\nPassword:", true)]
	[InlineData("PASSWORD: ", true)]
	[InlineData("Enter password:", true)]
	[InlineData("Password for netops@lab-1: ", true)]
	[InlineData("Your password will expire in 3 days.\r\n", false)]
	[InlineData("mypassword", false)]
	[InlineData("Password required, but none set\r\n", false)]
	public void PasswordPattern_Default_RecognizesOnlyAPromptAtTheEndOfTheText(string text, bool expected)
	{
		// Arrange
		Regex pattern = new(new DialogLoginSpec().PasswordPattern, RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));

		// Act
		bool matched = pattern.IsMatch(text);

		// Assert
		Assert.Equal(expected, matched);
	}

	/// <summary>
	/// Verifies that the default refusals recognize the texts of the devices the engine knows, in either letter case, and nothing in an ordinary prompt.
	/// </summary>
	/// <param name="text">The text a device printed.</param>
	/// <param name="expected">Whether one of the default refusal patterns matches.</param>
	[Theory]
	[InlineData("\r\nLogin incorrect\r\n", true)]
	[InlineData("% Login invalid", true)]
	[InlineData("% Authentication failed", true)]
	[InlineData("Error: Authentication fail", true)]
	[InlineData("% Access denied", true)]
	[InlineData("% Bad passwords", true)]
	[InlineData("LOGIN INCORRECT", true)]
	[InlineData("Username: ", false)]
	[InlineData("router>", false)]
	public void RefusalPatterns_Default_RecognizeTheTextsOfARefusal(string text, bool expected)
	{
		// Arrange
		DialogLoginSpec spec = new();

		// Act
		bool matched = spec.RefusalPatterns.Any(pattern => Regex.IsMatch(text, pattern, RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1)));

		// Assert
		Assert.Equal(expected, matched);
	}

	/// <summary>
	/// Verifies the defaults of the login: the user name and the password end with a lone carriage return, and the login has no question of its own.
	/// </summary>
	[Fact]
	public void Defaults_EndTheUserNameAndThePasswordWithACarriageReturn()
	{
		// Arrange
		DialogLoginSpec spec = new();

		// Act
		// Assert
		Assert.Equal("\r", spec.UserNameTerminator);
		Assert.Equal("\r", spec.PasswordTerminator);
		Assert.Null(spec.PromptPattern);
		Assert.Empty(spec.Questions);
		Assert.Null(spec.NoPasswordPattern);
	}

	/// <summary>
	/// Verifies that an expression of the login that is not anchored to the end of the text is refused, with a message that does not quote it.
	/// </summary>
	/// <param name="member">The member that holds the expression.</param>
	[Theory]
	[InlineData(nameof(DialogLoginSpec.UserNamePattern))]
	[InlineData(nameof(DialogLoginSpec.PasswordPattern))]
	[InlineData(nameof(DialogLoginSpec.PromptPattern))]
	public void Validate_WithAnExpressionThatIsNotAnchored_Reports(string member)
	{
		// Arrange
		const string UNANCHORED = "secret-marker";
		DialogLoginSpec spec = member switch
		{
			nameof(DialogLoginSpec.UserNamePattern) => new DialogLoginSpec { UserNamePattern = UNANCHORED },
			nameof(DialogLoginSpec.PasswordPattern) => new DialogLoginSpec { PasswordPattern = UNANCHORED },
			_ => new DialogLoginSpec { PromptPattern = UNANCHORED },
		};

		// Act
		IReadOnlyList<PlatformViolation> violations = WithDialogLogin(spec).Validate();

		// Assert
		PlatformViolation violation = Assert.Single(violations);
		Assert.Equal($"{nameof(PlatformDescriptor.DialogLogin)}.{member}", violation.Path);
		Assert.Contains("anchored", violation.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(UNANCHORED, violation.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an expression which is not a valid regular expression, or which matches the empty string, is reported.
	/// </summary>
	/// <param name="pattern">The expression.</param>
	[Theory]
	[InlineData("(unclosed\\z")]
	[InlineData("x*\\z")]
	[InlineData("")]
	public void Validate_WithAnExpressionThatCannotBeUsed_Reports(string pattern)
	{
		// Arrange
		PlatformDescriptor descriptor = WithDialogLogin(new DialogLoginSpec { UserNamePattern = pattern });

		// Act
		string[] paths = Paths(descriptor);

		// Assert
		Assert.Equal([$"{nameof(PlatformDescriptor.DialogLogin)}.{nameof(DialogLoginSpec.UserNamePattern)}"], paths);
	}

	/// <summary>
	/// Verifies that the refusals and the message of a device without a password are checked, and that a null entry is refused.
	/// </summary>
	[Fact]
	public void Validate_WithBadRefusals_ReportsEachOne()
	{
		// Arrange
		PlatformDescriptor descriptor = WithDialogLogin(new DialogLoginSpec { RefusalPatterns = ["fine", "(unclosed", null!], NoPasswordPattern = "(unclosed" });

		// Act
		string[] paths = Paths(descriptor);

		// Assert
		Assert.Equal(
			[
				$"{nameof(PlatformDescriptor.DialogLogin)}.{nameof(DialogLoginSpec.RefusalPatterns)}[1]",
				$"{nameof(PlatformDescriptor.DialogLogin)}.{nameof(DialogLoginSpec.RefusalPatterns)}[2]",
				$"{nameof(PlatformDescriptor.DialogLogin)}.{nameof(DialogLoginSpec.NoPasswordPattern)}",
			],
			paths);
	}

	/// <summary>
	/// Verifies that a login without any refusal and without the message of a device that has no password is valid: a platform may look for neither.
	/// </summary>
	[Fact]
	public void Validate_WithNoRefusalsAtAll_ReportsNothing()
	{
		// Arrange
		PlatformDescriptor descriptor = WithDialogLogin(new DialogLoginSpec { RefusalPatterns = [], NoPasswordPattern = null });

		// Act
		IReadOnlyList<PlatformViolation> violations = descriptor.Validate();

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that a line end must be made of carriage returns and line feeds, and that the Enter key of the platform is asked for with null.
	/// </summary>
	/// <param name="terminator">The line end.</param>
	/// <param name="valid">Whether it is accepted.</param>
	[Theory]
	[InlineData(null, true)]
	[InlineData("\r", true)]
	[InlineData("\r\n", true)]
	[InlineData("\n", true)]
	[InlineData("", false)]
	[InlineData("\t", false)]
	[InlineData("x\r", false)]
	public void Validate_WithALineEnd_AcceptsOnlyCarriageReturnsAndLineFeeds(string? terminator, bool valid)
	{
		// Arrange
		PlatformDescriptor users = WithDialogLogin(new DialogLoginSpec { UserNameTerminator = terminator });
		PlatformDescriptor passwords = WithDialogLogin(new DialogLoginSpec { PasswordTerminator = terminator });

		// Act
		string[] userPaths = Paths(users);
		string[] passwordPaths = Paths(passwords);

		// Assert
		Assert.Equal(valid ? 0 : 1, userPaths.Length);
		Assert.Equal(valid ? 0 : 1, passwordPaths.Length);
	}

	/// <summary>
	/// Verifies that the questions of the login are checked like the startup questions: an answer is required and the expression is anchored to the end of the text.
	/// </summary>
	[Fact]
	public void Validate_WithAQuestionThatIsNotAnchored_Reports()
	{
		// Arrange
		PlatformDescriptor descriptor = WithDialogLogin(new DialogLoginSpec { Questions = [new StartupQuestion { Pattern = "Show notice", Answer = "N" }] });

		// Act
		string[] paths = Paths(descriptor);

		// Assert
		Assert.Equal([$"{nameof(PlatformDescriptor.DialogLogin)}.{nameof(DialogLoginSpec.Questions)}[0].{nameof(StartupQuestion.Pattern)}"], paths);
	}

	/// <summary>
	/// Verifies that every problem of the login is reported at once and that no message quotes a value.
	/// </summary>
	[Fact]
	public void Validate_WithSeveralProblems_ReportsAllOfThemWithoutQuotingAnyValue()
	{
		// Arrange
		PlatformDescriptor descriptor = WithDialogLogin(new DialogLoginSpec { UserNamePattern = "quoted-one", PasswordPattern = "quoted-two", UserNameTerminator = "quoted-three" });

		// Act
		IReadOnlyList<PlatformViolation> violations = descriptor.Validate();

		// Assert
		Assert.Equal(3, violations.Count);
		Assert.All(violations, static violation => Assert.DoesNotContain("quoted", violation.Message, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a login description needs the in-band dialog login style: a platform that does not accept a login dialog in the session has nothing to log in to, and the violation says so in the fixed text.
	/// </summary>
	[Fact]
	public void Validate_WithALoginOnAPlatformThatDoesNotAcceptADialog_Reports()
	{
		// Arrange
		PlatformDescriptor descriptor = GenericPlatform.Descriptor with { AcceptedLogins = [TransportLoginStyle.TransportAuthenticated], DialogLogin = new DialogLoginSpec() };

		// Act
		IReadOnlyList<PlatformViolation> violations = descriptor.Validate();

		// Assert
		Assert.Equal([new PlatformViolation("DialogLogin", "A login dialog needs the in-band dialog login style.")], violations);
	}

	/// <summary>
	/// Verifies that a login description is valid on a platform that accepts a login dialog next to the login of the transport, in either order, and on one that accepts the dialog only.
	/// </summary>
	/// <param name="first">The first login style the platform accepts.</param>
	/// <param name="second">The second login style the platform accepts, or <see cref="TransportLoginStyle.Unspecified"/> for none.</param>
	[Theory]
	[InlineData(TransportLoginStyle.InBandDialog, TransportLoginStyle.Unspecified)]
	[InlineData(TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.InBandDialog)]
	[InlineData(TransportLoginStyle.InBandDialog, TransportLoginStyle.TransportAuthenticated)]
	public void Validate_WithALoginOnAPlatformThatAcceptsADialog_ReportsNothing(TransportLoginStyle first, TransportLoginStyle second)
	{
		// Arrange
		TransportLoginStyle[] styles = second == TransportLoginStyle.Unspecified ? [first] : [first, second];
		PlatformDescriptor descriptor = GenericPlatform.Descriptor with { AcceptedLogins = styles, DialogLogin = new DialogLoginSpec() };

		// Act
		IReadOnlyList<PlatformViolation> violations = descriptor.Validate();

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that the lists of the login are copied when they are assigned, so the list a creator keeps cannot change a description afterwards.
	/// </summary>
	[Fact]
	public void Lists_AreCopiedWhenAssigned()
	{
		// Arrange
		List<string> refusals = ["Access denied"];
		List<StartupQuestion> questions = [new StartupQuestion { Pattern = @"Show notice\?\s*\z", Answer = "N" }];
		DialogLoginSpec spec = new() { RefusalPatterns = refusals, Questions = questions };

		// Act
		refusals.Add("Added later");
		questions.Clear();

		// Assert
		Assert.Equal(["Access denied"], spec.RefusalPatterns);
		Assert.Single(spec.Questions);
	}
}
