// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the edges of the description types: names and lists that arrive as <see langword="null"/>, a read request that holds a <see langword="null"/> pattern, the rules between the configuration
/// mode and the rest of a platform, and the expression the error patterns are combined into.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DescriptorEdgeCaseTests
{
	private static ErrorPattern Error(string pattern, RegexOptions options, ErrorScope scope = ErrorScope.ConfigLine) => new()
	{
		Pattern = pattern,
		Options = options,
		Scope = scope,
		Origin = PatternOrigin.Capture,
		Source = "a capture",
	};

	#region Names and lists

	/// <summary>
	/// Verifies that a name that arrives as <see langword="null"/> becomes the empty name (which the validation then refuses) instead of failing at the assignment.
	/// </summary>
	[Fact]
	public void Name_WhenNull_BecomesTheEmptyName()
	{
		// Act
		PlatformDescriptor descriptor = new() { Name = null! };

		// Assert
		Assert.Equal(string.Empty, descriptor.Name);
		Assert.Contains(descriptor.Validate(), static violation => violation.Path == "Name");
	}

	/// <summary>
	/// Verifies that a <see langword="null"/> entry of the aliases and of the template fallbacks becomes the empty text (which the validation then refuses), and that the entries around it are trimmed.
	/// </summary>
	[Fact]
	public void AliasesAndFallbacks_WithANullEntry_KeepTheEntryAsEmptyText()
	{
		// Act
		PlatformDescriptor descriptor = new() { Name = "acme_os", Aliases = [null!, " acme "], TemplateFallbackPlatforms = [" acme_fallback ", null!] };

		// Assert
		Assert.Equal([string.Empty, "acme"], descriptor.Aliases);
		Assert.Equal(["acme_fallback", string.Empty], descriptor.TemplateFallbackPlatforms);
		Assert.Contains(descriptor.Validate(), static violation => violation.Path == "Aliases[0]");
		Assert.Contains(descriptor.Validate(), static violation => violation.Path == "TemplateFallbackPlatforms[1]");
	}

	#endregion

	#region Read requests

	/// <summary>
	/// Verifies that a pattern list that arrives as <see langword="null"/> is the empty list.
	/// </summary>
	[Fact]
	public void Patterns_WhenNull_AreEmpty()
	{
		// Act
		DriverRead read = new() { Patterns = null! };

		// Assert
		Assert.Empty(read.Patterns);
	}

	/// <summary>
	/// Verifies that a <see langword="null"/> entry of the pattern list is reported at its index, in the fixed sentence, and that the other entries are not.
	/// </summary>
	[Fact]
	public void Validate_WithANullPattern_ReportsItAtItsIndex()
	{
		// Arrange
		DriverRead read = new() { Patterns = [new ReadPattern { Pattern = "done" }, null!] };

		// Act
		IReadOnlyList<string> problems = read.Validate();

		// Assert
		Assert.Contains("Patterns[1]: must not be null.", problems);
		Assert.DoesNotContain(problems, static problem => problem.StartsWith("Patterns[0]", StringComparison.Ordinal));
	}

	#endregion

	#region Rules between the parts

	/// <summary>
	/// Verifies that a configuration mode which is the privileged mode is refused without an enable step, and accepted with one.
	/// </summary>
	[Fact]
	public void Validate_WithAPrivilegedConfigurationModeAndNoEnableStep_ReportsTheMissingStep()
	{
		// Arrange
		PlatformDescriptor without = new() { Name = "acme_os", Config = new ConfigSpec { IsEnableMode = true }, Commit = new CommitSpec { Model = CommitModel.Immediate } };
		PlatformDescriptor with = without with { Enable = new EnableSpec { Command = "enable", SecretPattern = "^Password:", ExitCommand = "disable" }, Prompt = new PromptSpec { Modes = [new ModeRule { Mode = PlatformMode.Enable, Pattern = "#" }] } };

		// Act
		IReadOnlyList<PlatformViolation> missing = without.Validate();
		IReadOnlyList<PlatformViolation> present = with.Validate();

		// Assert
		Assert.Contains(missing, static violation => violation.Path == "Config" && violation.Message == "A configuration mode that is the privileged mode needs an enable step.");
		Assert.DoesNotContain(present, static violation => violation.Path == "Config");
	}

	/// <summary>
	/// Verifies that a candidate configuration mode is refused with a commit model that is not the candidate model, and accepted with it.
	/// </summary>
	[Fact]
	public void Validate_WithACandidateConfigurationModeAndAnImmediateCommit_ReportsTheMismatch()
	{
		// Arrange
		PlatformDescriptor immediate = new()
		{
			Name = "acme_os",
			Prompt = new PromptSpec { Modes = [new ModeRule { Mode = PlatformMode.Candidate, Pattern = @"\(cand\)#" }] },
			Config = new ConfigSpec { TargetMode = PlatformMode.Candidate, EnterCommand = "configure", ExitCommand = "exit" },
			Commit = new CommitSpec { Model = CommitModel.Immediate },
		};
		PlatformDescriptor candidate = immediate with { Commit = new CommitSpec { Model = CommitModel.Candidate, Lifetime = CandidateLifetime.Session, Command = "commit", EmptyReplyIsSuccess = true } };

		// Act
		IReadOnlyList<PlatformViolation> mismatch = immediate.Validate();
		IReadOnlyList<PlatformViolation> match = candidate.Validate();

		// Assert
		Assert.Contains(mismatch, static violation => violation.Path == "Config" && violation.Message == "A candidate configuration mode needs the candidate commit model.");
		Assert.Empty(match);
	}

	#endregion

	#region Error expression

	/// <summary>
	/// Verifies that the patterns of one scope are combined into one alternation in which each pattern keeps its own options through an inline group, whatever the options are, and that the patterns of
	/// other scopes are left out.
	/// </summary>
	[Fact]
	public void Combine_WithPatternsOfEveryOption_KeepsEachPatternsOwnOptions()
	{
		// Arrange
		PlatformDescriptor descriptor = new()
		{
			Name = "acme_os",
			ErrorPatterns =
			[
				Error("a", RegexOptions.IgnoreCase | RegexOptions.Multiline),
				Error("b", RegexOptions.Singleline),
				Error("c", RegexOptions.IgnorePatternWhitespace),
				Error("d", RegexOptions.ExplicitCapture),
				Error("e", RegexOptions.None),
				Error("f", RegexOptions.IgnoreCase, ErrorScope.Commit),
			],
		};

		// Act
		string lines = DescriptorErrors.Combine(descriptor, ErrorScope.ConfigLine);
		string commit = DescriptorErrors.Combine(descriptor, ErrorScope.Commit);
		string save = DescriptorErrors.Combine(descriptor, ErrorScope.Save);

		// Assert
		Assert.Equal("(?im:a)|(?s:b)|(?x:c)|(?n:d)|(?:e)", lines);
		Assert.Equal("(?i:f)", commit);
		Assert.Equal(string.Empty, save);
	}

	#endregion
}
