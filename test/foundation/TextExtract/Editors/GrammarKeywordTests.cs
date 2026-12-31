// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Reading;

namespace GoldBull.TextExtract.Editors;

/// <summary>
/// Keeps the TextMate grammar of the editors in step with the words that the reader recognizes: a keyword, a type word or a format
/// version added to the template or catalog language without a place in the grammar fails here.
/// </summary>
/// <remarks>
/// <para>
/// The words are taken from the constants of the reader's keyword table by reflection, so that a new constant is checked without a
/// change of this test. The grammar is parsed as JSON and only the regular expressions that it matches text with (<c>match</c>,
/// <c>begin</c> and <c>end</c>) are searched: a word in a scope name or a file type does not highlight anything. Escapes such as
/// <c>\s</c> are blanked first, and a word is found only when no letter, digit, underscore or hyphen stands next to it, so that
/// <c>reset</c> is not satisfied by <c>reset-all</c>.
/// </para>
/// <para>
/// The type words are those of every member of <see cref="FieldType"/> but <see cref="FieldType.Text"/>, as the reader names them.
/// The format versions have no table, so the readers are asked: a small number is supported when the reader of templates or of
/// catalogs does not refuse the header that carries it, and each supported header must be matched by a header expression of the
/// grammar.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class GrammarKeywordTests
{
	private const string GRAMMAR_KEY = "TextMateGrammarFile";

	private static readonly string[] _expressionProperties = ["match", "begin", "end"];

	/// <summary>The grammar is a JSON object of the scope of the language that names both file types.</summary>
	[Fact]
	public void Grammar_ParsesAsJsonWithItsScopeAndFileTypes()
	{
		// Arrange
		// Act
		using JsonDocument grammar = ReadGrammar();

		// Assert
		Assert.Equal(JsonValueKind.Object, grammar.RootElement.ValueKind);
		Assert.Equal("source.textextract", grammar.RootElement.GetProperty("scopeName").GetString());
		Assert.Equal(["textextract", "textextract-catalog"], grammar.RootElement.GetProperty("fileTypes").EnumerateArray().Select(static element => element.GetString()));
	}

	/// <summary>Every keyword of the reader stands in an expression of the grammar.</summary>
	[Fact]
	public void Grammar_NamesEveryKeywordOfTheReader()
	{
		// Arrange
		using JsonDocument grammar = ReadGrammar();
		List<string> expressions = [.. Expressions(grammar.RootElement).Select(static expression => Escapes().Replace(expression, " "))];

		// Act
		List<string> missing = [.. ReaderWords().Where(keyword => !expressions.Exists(expression => ContainsWord(expression, keyword)))];

		// Assert
		Assert.Empty(missing);
	}

	/// <summary>Every word that names the type of a field stands in an expression of the grammar.</summary>
	[Fact]
	public void Grammar_NamesEveryTypeWordOfTheReader()
	{
		// Arrange
		using JsonDocument grammar = ReadGrammar();
		List<string> expressions = [.. Expressions(grammar.RootElement).Select(static expression => Escapes().Replace(expression, " "))];
		string[] words = [.. Enum.GetValues<FieldType>().Where(static type => type != FieldType.Text).Select(FieldTypeWords.GetWord)];

		// Act
		List<string> missing = [.. words.Where(word => !expressions.Exists(expression => ContainsWord(expression, word)))];

		// Assert
		Assert.NotEmpty(words);
		Assert.DoesNotContain(string.Empty, words);
		Assert.Empty(missing);
	}

	/// <summary>A header with each format version that the reader of templates or of catalogs supports is matched by a header expression of the grammar.</summary>
	[Fact]
	public void Grammar_MatchesTheHeaderOfEverySupportedFormatVersion()
	{
		// Arrange
		using JsonDocument grammar = ReadGrammar();
		string[] headerExpressions =
		[
			.. grammar.RootElement.GetProperty("repository").GetProperty("header").GetProperty("patterns").EnumerateArray().Select(static pattern => pattern.GetProperty("match").GetString()!),
		];
		string[] templateHeaders =
		[
			.. CandidateHeaders("textextract").Where(static header => TextExtractTemplate.Parse(header + "\n").Diagnostics.All(static diagnostic => diagnostic.Code != DiagnosticCodes.TX0003)),
		];
		string[] catalogHeaders =
		[
			.. CandidateHeaders("catalog").Where(static header => TemplateCatalog.Parse(header + "\n").Diagnostics.All(static diagnostic => diagnostic.Code != DiagnosticCodes.TX2011)),
		];

		// Act
		List<string> missing =
		[
			.. templateHeaders.Concat(catalogHeaders).Where(header => !headerExpressions.Any(expression => Regex.IsMatch(header, expression, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2)))),
		];

		// Assert
		Assert.Contains("textextract 1", templateHeaders);
		Assert.Contains("textextract 2", templateHeaders);
		Assert.Contains("textextract 3", templateHeaders);
		Assert.DoesNotContain("textextract 0", templateHeaders);
		Assert.Contains("catalog 1", catalogHeaders);
		Assert.DoesNotContain("catalog 0", catalogHeaders);
		Assert.Empty(missing);
	}

	/// <summary>The keyword table has the words that the grammar is checked against: a change of its size is seen here, so that the reflection cannot pass on nothing.</summary>
	[Fact]
	public void KeywordTable_HasTheExpectedWords()
	{
		// Arrange
		// Act
		string[] words = [.. ReaderWords()];

		// Assert
		Assert.Equal(30, words.Length);
		Assert.Contains("textextract", words);
		Assert.Contains("fragment", words);
		Assert.Contains("default", words);
		Assert.Contains("fall-through", words);
		Assert.Contains("uses", words);
	}

	/// <summary>A reference to a fragment inside a pattern is matched by its own expression, which the patterns of the literals try before the operators.</summary>
	[Fact]
	public void Grammar_MatchesAFragmentReference()
	{
		// Arrange
		using JsonDocument grammar = ReadGrammar();
		JsonElement repository = grammar.RootElement.GetProperty("repository");
		string expression = repository.GetProperty("fragment-reference").GetProperty("match").GetString()!;
		string[] included =
		[
			.. repository.GetProperty("literals").GetProperty("patterns")[0].GetProperty("patterns").EnumerateArray().Select(static pattern => pattern.GetProperty("include").GetString()!),
		];

		// Act
		Match match = Regex.Match("{{@ip_4}}", expression, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));

		// Assert
		Assert.True(match.Success);
		Assert.Equal("ip_4", match.Groups[2].Value);
		Assert.False(Regex.IsMatch("{{ip}}", expression, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2)));
		Assert.Contains("#fragment-reference", included);
		Assert.True(Array.IndexOf(included, "#fragment-reference") < Array.IndexOf(included, "#regex-operator"));
	}

	/// <summary>The search tells a word apart from a longer word that holds it.</summary>
	/// <param name="expression">An expression of a grammar.</param>
	/// <param name="found">Whether the expression names <c>reset</c>.</param>
	[Theory]
	[InlineData("(reset)", true)]
	[InlineData("(emit|reset)", true)]
	[InlineData("(reset-all)", false)]
	[InlineData("(presets)", false)]
	public void ContainsWord_WordInsideALongerWord_IsNotTheWord(string expression, bool found)
	{
		// Arrange
		// Act
		bool result = ContainsWord(expression, "reset");

		// Assert
		Assert.Equal(found, result);
	}

	private static IEnumerable<string> ReaderWords() =>
		typeof(Keywords)
			.GetFields(BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
			.Where(static field => field.IsLiteral && field.FieldType == typeof(string))
			.Select(static field => (string)field.GetRawConstantValue()!)
			.Where(static word => !word.Contains(',', StringComparison.Ordinal));

	private static IEnumerable<string> CandidateHeaders(string keyword) =>
		Enumerable.Range(0, 100).Select(version => keyword + " " + version.ToString(CultureInfo.InvariantCulture));

	private static bool ContainsWord(string expression, string word) =>
		Regex.IsMatch(expression, "(?<![A-Za-z0-9_-])" + Regex.Escape(word) + "(?![A-Za-z0-9_-])", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));

	private static IEnumerable<string> Expressions(JsonElement element)
	{
		if (element.ValueKind == JsonValueKind.Object)
		{
			foreach (JsonProperty property in element.EnumerateObject())
			{
				if (property.Value.ValueKind == JsonValueKind.String && _expressionProperties.Contains(property.Name, StringComparer.Ordinal))
				{
					yield return property.Value.GetString()!;
				}

				foreach (string nested in Expressions(property.Value))
				{
					yield return nested;
				}
			}
		}
		else if (element.ValueKind == JsonValueKind.Array)
		{
			foreach (JsonElement item in element.EnumerateArray())
			{
				foreach (string nested in Expressions(item))
				{
					yield return nested;
				}
			}
		}
	}

	private static JsonDocument ReadGrammar()
	{
		foreach (AssemblyMetadataAttribute attribute in typeof(GrammarKeywordTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>())
		{
			if (string.Equals(attribute.Key, GRAMMAR_KEY, StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(attribute.Value))
			{
				return JsonDocument.Parse(File.ReadAllText(RepositoryPaths.Rebase(typeof(GrammarKeywordTests).Assembly, attribute.Value)));
			}
		}

		throw new InvalidOperationException("The test assembly declares no AssemblyMetadata attribute '" + GRAMMAR_KEY + "'.");
	}

	// A backslash and the character after it: in a grammar expression it never is a letter of a keyword.
	[GeneratedRegex(@"\\.", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex Escapes();
}
