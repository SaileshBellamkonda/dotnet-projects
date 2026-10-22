// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow;

/// <summary>
/// Unit tests for <see cref="TicketResolutionTemplate"/>, the placeholder expander of the resolution values.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TicketResolutionTemplateTests
{
	private static TicketDuplicateResolveItemV1 Item(string primaryId = "INC001", string duplicateId = "INC007")
		=> new(new TicketRecordV1(duplicateId, "dup-record", "Storage"), new TicketRecordV1(primaryId, "pri-record", "Network"));

	#region Expand

	/// <summary>
	/// Verifies that every known placeholder is replaced with the matching value of the pair.
	/// </summary>
	[Fact]
	public void Expand_ReplacesEveryKnownPlaceholder()
	{
		// Act
		string result = TicketResolutionTemplate.Expand("{primary.id}|{primary.recordId}|{primary.group}|{duplicate.id}|{duplicate.group}", Item());

		// Assert
		Assert.Equal("INC001|pri-record|Network|INC007|Storage", result);
	}

	/// <summary>
	/// Verifies that placeholders are replaced inside running text and that a repeated placeholder is replaced each time.
	/// </summary>
	[Fact]
	public void Expand_WithPlaceholdersInText_ReplacesEachOccurrence()
	{
		// Act
		string result = TicketResolutionTemplate.Expand("Closed as duplicate of {primary.id} ({primary.group}); {primary.id} is the master.", Item());

		// Assert
		Assert.Equal("Closed as duplicate of INC001 (Network); INC001 is the master.", result);
	}

	/// <summary>
	/// Verifies that a template without placeholders, and an empty one, come back unchanged.
	/// </summary>
	/// <param name="template">The template.</param>
	[Theory]
	[InlineData("")]
	[InlineData("Closed by dedup.")]
	[InlineData("a [b] (c) $d %e")]
	public void Expand_WithoutPlaceholders_ReturnsTheTemplate(string template)
	{
		// Act
		string result = TicketResolutionTemplate.Expand(template, Item());

		// Assert
		Assert.Equal(template, result);
	}

	/// <summary>
	/// Verifies that doubled braces stand for literal braces and are not taken for placeholders.
	/// </summary>
	/// <param name="template">The template.</param>
	/// <param name="expected">The expected result.</param>
	[Theory]
	[InlineData("{{primary.id}}", "{primary.id}")]
	[InlineData("a}}b{{c", "a}b{c")]
	[InlineData("{{{primary.id}}}", "{INC001}")]
	[InlineData("{{}}", "{}")]
	public void Expand_WithDoubledBraces_ReturnsLiteralBraces(string template, string expected)
	{
		// Act
		string result = TicketResolutionTemplate.Expand(template, Item());

		// Assert
		Assert.Equal(expected, result);
	}

	/// <summary>
	/// Verifies that a substituted value is inserted as it is and is not expanded again, even when it looks like a placeholder or a brace.
	/// </summary>
	[Fact]
	public void Expand_DoesNotExpandSubstitutedValues()
	{
		// Arrange
		TicketDuplicateResolveItemV1 item = Item(primaryId: "{duplicate.id}", duplicateId: "}x{");

		// Act
		string result = TicketResolutionTemplate.Expand("{primary.id} / {duplicate.id}", item);

		// Assert
		Assert.Equal("{duplicate.id} / }x{", result);
	}

	/// <summary>
	/// Verifies that an unknown placeholder is an error and is never left in the text.
	/// </summary>
	/// <param name="template">The template with the unknown placeholder.</param>
	/// <param name="name">The unknown name.</param>
	[Theory]
	[InlineData("{primary.number}", "primary.number")]
	[InlineData("see {Primary.Id}", "Primary.Id")]
	[InlineData("{}", "")]
	[InlineData("x {duplicate.recordId} y", "duplicate.recordId")]
	public void Expand_WithAnUnknownPlaceholder_Throws(string template, string name)
	{
		// Act
		FormatException exception = Assert.Throws<FormatException>(() => TicketResolutionTemplate.Expand(template, Item()));

		// Assert
		Assert.Contains("unknown placeholder", exception.Message, StringComparison.Ordinal);
		Assert.Contains("'{" + name + "}'", exception.Message, StringComparison.Ordinal);
		Assert.Contains("primary.id", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an unpaired brace is an error.
	/// </summary>
	/// <param name="template">The template with the unpaired brace.</param>
	[Theory]
	[InlineData("oops {primary.id")]
	[InlineData("{")]
	[InlineData("oops } here")]
	[InlineData("}")]
	[InlineData("{{{")]
	public void Expand_WithAnUnpairedBrace_Throws(string template)
	{
		// Act and Assert
		Assert.Throws<FormatException>(() => TicketResolutionTemplate.Expand(template, Item()));
	}

	/// <summary>
	/// Verifies that a very long unknown name is shortened in the message, so the message stays bounded.
	/// </summary>
	[Fact]
	public void Expand_WithAVeryLongUnknownPlaceholder_ShortensTheNameInTheMessage()
	{
		// Arrange
		string template = "{" + new string('x', 5000) + "}";

		// Act
		FormatException exception = Assert.Throws<FormatException>(() => TicketResolutionTemplate.Expand(template, Item()));

		// Assert
		Assert.True(exception.Message.Length < 500, exception.Message.Length.ToString(CultureInfo.InvariantCulture));
		Assert.Contains("...", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the argument checks of <see cref="TicketResolutionTemplate.Expand"/>.
	/// </summary>
	[Fact]
	public void Expand_WithNullArguments_Throws()
	{
		// Act and Assert
		Assert.Throws<ArgumentNullException>(() => TicketResolutionTemplate.Expand(null!, Item()));
		Assert.Throws<ArgumentNullException>(() => TicketResolutionTemplate.Expand("x", null!));
	}

	#endregion

	#region Check

	/// <summary>
	/// Verifies that a valid template, with or without placeholders, passes the check.
	/// </summary>
	/// <param name="template">The template.</param>
	[Theory]
	[InlineData("")]
	[InlineData("plain")]
	[InlineData("{primary.id} {duplicate.id}")]
	[InlineData("{{literal}} {primary.group}")]
	public void Check_WithAValidTemplate_ReturnsNull(string template)
	{
		// Act
		string? error = TicketResolutionTemplate.Check(template);

		// Assert
		Assert.Null(error);
	}

	/// <summary>
	/// Verifies that an invalid template is reported with the same message that <see cref="TicketResolutionTemplate.Expand"/> throws, so a validator and the expander agree.
	/// </summary>
	/// <param name="template">The invalid template.</param>
	[Theory]
	[InlineData("{nope}")]
	[InlineData("{primary.id")]
	[InlineData("x } y")]
	public void Check_WithAnInvalidTemplate_ReturnsTheMessageExpandThrows(string template)
	{
		// Act
		string? error = TicketResolutionTemplate.Check(template);
		FormatException exception = Assert.Throws<FormatException>(() => TicketResolutionTemplate.Expand(template, Item()));

		// Assert
		Assert.NotNull(error);
		Assert.Equal(exception.Message, error);
	}

	/// <summary>
	/// Verifies that <see cref="TicketResolutionTemplate.Check"/> rejects a null template.
	/// </summary>
	[Fact]
	public void Check_WithNull_Throws()
	{
		// Act and Assert
		Assert.Throws<ArgumentNullException>(() => TicketResolutionTemplate.Check(null!));
	}

	#endregion

	#region ExpandAll

	/// <summary>
	/// Verifies that every value of a resolution is expanded, the field names are kept, and the input is left unchanged.
	/// </summary>
	[Fact]
	public void ExpandAll_ExpandsEveryValueAndKeepsTheFieldNames()
	{
		// Arrange
		TicketResolutionV1 resolution = new(new Dictionary<string, string>
		{
			["state"] = "7",
			["close_code"] = "Duplicate",
			["close_notes"] = "Duplicate of {primary.id}",
			["work_notes"] = "{duplicate.id} ({duplicate.group}) closed in favour of {primary.id} ({primary.group}, {primary.recordId}).",
		});

		// Act
		Dictionary<string, string> expanded = TicketResolutionTemplate.ExpandAll(resolution, Item());

		// Assert
		Assert.Equal(
			new Dictionary<string, string>
			{
				["state"] = "7",
				["close_code"] = "Duplicate",
				["close_notes"] = "Duplicate of INC001",
				["work_notes"] = "INC007 (Storage) closed in favour of INC001 (Network, pri-record).",
			},
			expanded);
		Assert.Equal("Duplicate of {primary.id}", resolution.Fields["close_notes"]);
	}

	/// <summary>
	/// Verifies that a bad value anywhere in the resolution makes the expansion fail rather than send a half-expanded ticket.
	/// </summary>
	[Fact]
	public void ExpandAll_WithABadValue_Throws()
	{
		// Arrange
		TicketResolutionV1 resolution = new(new Dictionary<string, string> { ["ok"] = "{primary.id}", ["bad"] = "{unknown}" });

		// Act and Assert
		Assert.Throws<FormatException>(() => TicketResolutionTemplate.ExpandAll(resolution, Item()));
	}

	/// <summary>
	/// Verifies the argument checks of <see cref="TicketResolutionTemplate.ExpandAll"/>.
	/// </summary>
	[Fact]
	public void ExpandAll_WithNullArguments_Throws()
	{
		// Act and Assert
		Assert.Throws<ArgumentNullException>(() => TicketResolutionTemplate.ExpandAll(null!, Item()));
		Assert.Throws<ArgumentNullException>(() => TicketResolutionTemplate.ExpandAll(new TicketResolutionV1([]), null!));
	}

	#endregion

	#region Known placeholders

	/// <summary>
	/// Verifies the exact set of placeholders, which the documentation lists, and that each one is accepted by the checker.
	/// </summary>
	[Fact]
	public void KnownPlaceholders_AreTheDocumentedFive_AndEachIsAccepted()
	{
		// Act
		string[] known = [.. TicketResolutionTemplate.KnownPlaceholders];

		// Assert
		Assert.Equal(["primary.id", "primary.recordId", "primary.group", "duplicate.id", "duplicate.group"], known);
		Assert.All(known, static name => Assert.Null(TicketResolutionTemplate.Check("{" + name + "}")));
	}

	#endregion
}
