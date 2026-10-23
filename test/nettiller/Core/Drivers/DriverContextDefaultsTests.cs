// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of what a driver context from outside the engine inherits: the members the base class implements for a session-less context, which the engine's own context overrides.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DriverContextDefaultsTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static FakeDriverContext Context() => new(new PlatformDescriptor { Name = "acme_os" });

	/// <summary>
	/// Verifies the answers of a context that knows nothing about a session: the prompt block is the current prompt, the echo is verified, the shell state is known, the prompt is not current,
	/// the reads do not settle, and there is no user name and no enable secret.
	/// </summary>
	[Fact]
	public void Defaults_OfAContextWithoutASession_AreTheDocumentedAnswers()
	{
		// Arrange
		FakeDriverContext context = Context();

		// Assert
		Assert.Equal(context.CurrentPrompt, context.PromptBlock);
		Assert.True(context.VerifiesEcho);
		Assert.True(context.ShellStateKnown);
		Assert.False(context.PromptIsCurrent);
		Assert.Equal(TimeSpan.Zero, context.ReadSettle);
		Assert.Null(context.Username);
		Assert.False(context.HasPrivilegedModeSecret);
	}

	/// <summary>
	/// Verifies that an expression is compiled once per pattern and options and then shared, and that the options are honoured.
	/// </summary>
	[Fact]
	public void Pattern_WithTheSamePatternAndOptions_SharesOneExpression()
	{
		// Arrange
		DriverContext context = Context();

		// Act
		Regex first = context.Pattern("ab+", RegexOptions.None);
		Regex second = context.Pattern("ab+", RegexOptions.None);
		Regex ignoringCase = context.Pattern("ab+", RegexOptions.IgnoreCase);

		// Assert
		Assert.Same(first, second);
		Assert.NotSame(first, ignoringCase);
		Assert.Matches(first, "xabbb");
		Assert.DoesNotMatch(first, "XABBB");
		Assert.Matches(ignoringCase, "XABBB");
	}

	/// <summary>
	/// Verifies that a context that holds no secret returns a text as it is and a missing text as the empty text.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="expected">The text that goes into an exception.</param>
	[Theory]
	[InlineData(null, "")]
	[InlineData("", "")]
	[InlineData("show running-config", "show running-config")]
	public void Scrub_OnAContextWithoutSecrets_ReturnsTheTextOrTheEmptyText(string? text, string expected)
	{
		// Arrange
		DriverContext context = Context();

		// Act
		string scrubbed = context.Scrub(text);

		// Assert
		Assert.Equal(expected, scrubbed);
	}

	/// <summary>
	/// Verifies that a secret typed with a terminator is typed as the context types it without one, because a context without a session has no terminator to apply.
	/// </summary>
	[Fact]
	public async Task WriteSecretAsync_WithATerminator_TypesTheSecretByName()
	{
		// Arrange
		FakeDriverContext context = Context();

		// Act
		await context.WriteSecretAsync(DriverSecret.Password, "\r", Ct);

		// Assert
		Assert.Equal(["secret:Password"], context.Actions);
	}
}
