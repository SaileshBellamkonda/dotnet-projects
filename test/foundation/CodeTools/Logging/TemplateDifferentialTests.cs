// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text;

namespace GoldBull.CodeTools.Logging;

/// <summary>
/// Tests that read a template the way the framework does: the same text and arguments go through <c>Microsoft.Extensions.Logging</c>
/// and through <see cref="MessageTemplate"/>, and the property names, the rendered message and the recorded
/// <c>{OriginalFormat}</c> must agree. The framework formats with the invariant culture, so that is the culture used here.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TemplateDifferentialTests
{
	private static readonly (string Template, object?[] Arguments)[] _cases =
	[
		("Plain message.", []),
		("Hello {Name}.", ["World"]),
		("{A}{B}", [1, "two"]),
		("Escaped {{braces}} around {Name}", ["x"]),
		("{{{Name}}}", ["x"]),
		("Only {{ and }} here.", []),
		("Aligned [{Name,8}] [{Name,-8}]", ["ab", "cd"]),
		("Hex [{Value,8:X}]", [255]),
		("Padded {Id:D5} of {Total:N0}", [42, 1234567]),
		("{Amount:N2} on {Date:d}", [1234.5m, new DateTime(2024, 3, 9, 14, 30, 5, DateTimeKind.Unspecified)]),
		("At {Time:HH:mm:ss} exactly", [new DateTime(2024, 3, 9, 14, 30, 5, DateTimeKind.Unspecified)]),
		("Percent {Ratio:P1}", [0.256]),
		("{@Payload} and {$Text}", ["p", "t"]),
		("{First} {Second} {First}", ["a", "b", "c"]),
		("Bool {Flag} guid {Id}", [true, Guid.Parse("00112233-4455-6677-8899-aabbccddeeff")]),
		("Trailing {Value}", [3]),
		("{Value} leading", [3]),
	];

	/// <summary>
	/// Gets the templates and the arguments they are logged with: plain text, escaped braces, alignment, formats (also ones that contain a
	/// colon), the same name twice, and the <c>@</c> and <c>$</c> prefixes.
	/// </summary>
	public static TheoryData<string, object?[]> Cases => ToData(_cases);

	/// <summary>
	/// Gets the templates whose message the framework renders by its rules, which excludes the one case it does not: a message logged
	/// without arguments is returned as written, so the doubled braces of <c>{{</c> stay doubled. The generated code unescapes them
	/// (see <see cref="TryParse_EscapedBracesWithoutArguments_AreUnescaped"/>).
	/// </summary>
	public static TheoryData<string, object?[]> RenderCases => ToData(_cases.Where(item => item.Arguments.Length > 0 || !item.Template.Contains("{{", StringComparison.Ordinal)));

	/// <summary>
	/// The placeholders of a template, in order and with their prefixes, are the property names the framework records.
	/// </summary>
	/// <param name="template">The template text.</param>
	/// <param name="arguments">The arguments to log it with.</param>
	[Theory]
	[MemberData(nameof(Cases))]
	public void TryParse_Template_NamesTheSamePropertiesAsTheFramework(string template, object?[] arguments)
	{
		// Arrange
		CapturedLog framework = LogWithTheFramework(template, arguments);

		// Act
		MessageTemplate parsed = Parse(template);

		// Assert
		string[] expected = [.. framework.Properties.Where(pair => pair.Key != "{OriginalFormat}").Select(pair => pair.Key)];
		Assert.Equal(expected, parsed.Holes.Select(hole => hole.Prefix + hole.Name));
	}

	/// <summary>
	/// A message rendered from the parsed segments, with the invariant culture, is the text the framework renders.
	/// </summary>
	/// <param name="template">The template text.</param>
	/// <param name="arguments">The arguments to log it with.</param>
	[Theory]
	[MemberData(nameof(RenderCases))]
	public void TryParse_Template_RendersTheSameMessageAsTheFramework(string template, object?[] arguments)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(arguments);
		CapturedLog framework = LogWithTheFramework(template, arguments);
		MessageTemplate parsed = Parse(template);

		// Act
		string rendered = Render(parsed, arguments);

		// Assert
		Assert.Equal(framework.Message, rendered);
	}

	/// <summary>
	/// Writing a parsed template back gives the text the framework records as <c>{OriginalFormat}</c>, which is the text that went in.
	/// </summary>
	/// <param name="template">The template text.</param>
	/// <param name="arguments">The arguments to log it with.</param>
	[Theory]
	[MemberData(nameof(Cases))]
	public void ToOriginalFormat_Template_GivesTheTextTheFrameworkRecords(string template, object?[] arguments)
	{
		// Arrange
		CapturedLog framework = LogWithTheFramework(template, arguments);
		MessageTemplate parsed = Parse(template);

		// Act
		string written = parsed.ToOriginalFormat(static name => name);

		// Assert
		Assert.Equal(framework.OriginalFormat, written);
		Assert.Equal(template, written);
	}

	/// <summary>
	/// Doubled braces are one brace in the message even when the message has no arguments. The framework returns such a message as it
	/// was written, <c>{{</c> and all, which is an inconsistency the generated code does not copy: the same text renders the same way
	/// with and without arguments.
	/// </summary>
	[Fact]
	public void TryParse_EscapedBracesWithoutArguments_AreUnescaped()
	{
		// Arrange
		MessageTemplate parsed = Parse("Only {{ and }} here.");

		// Act
		string rendered = Render(parsed, []);

		// Assert
		Assert.Equal("Only { and } here.", rendered);
	}

	private static TheoryData<string, object?[]> ToData(IEnumerable<(string Template, object?[] Arguments)> items)
	{
		TheoryData<string, object?[]> data = [];

		foreach ((string template, object?[] arguments) in items)
		{
			data.Add(template, arguments);
		}

		return data;
	}

	private static CapturedLog LogWithTheFramework(string template, object?[] arguments)
	{
		CapturingLogger logger = new();

#pragma warning disable CA2254 // Template should be a static expression: the point of this test is to feed the framework arbitrary templates.
#pragma warning disable CA1848 // Use the LoggerMessage delegates: same reason.
		logger.LogInformation(template, arguments);
#pragma warning restore CA1848
#pragma warning restore CA2254

		return logger.OnlyEntry;
	}

	private static MessageTemplate Parse(string template)
	{
		bool parsed = MessageTemplate.TryParse(template, out MessageTemplate result, out string error);
		Assert.True(parsed, error);

		return result;
	}

	/// <summary>
	/// Renders the segments like the generated code does, one placeholder after the other taking the next argument: a literal is copied,
	/// a placeholder is formatted with its alignment and format.
	/// </summary>
	private static string Render(MessageTemplate template, object?[] arguments)
	{
		StringBuilder builder = new();
		int next = 0;

		foreach (TemplateSegment segment in template.Segments)
		{
			if (segment.Literal is not null)
			{
				builder.Append(segment.Literal);
				continue;
			}

			TemplateHole hole = segment.Hole!;
			string composite = "{0" + (hole.Alignment is int alignment ? "," + alignment.ToString(CultureInfo.InvariantCulture) : string.Empty) + (hole.Format is not null ? ":" + hole.Format : string.Empty) + "}";

			builder.Append(string.Format(CultureInfo.InvariantCulture, composite, arguments[next++]));
		}

		return builder.ToString();
	}
}
