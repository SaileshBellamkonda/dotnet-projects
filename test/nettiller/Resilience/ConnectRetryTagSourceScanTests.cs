// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Resilience;

/// <summary>
/// A scan of the sources of <c>NetTiller.Resilience</c> for the places where an attribute is given a value: the key must be a constant of <see cref="NetTillerTelemetryNames"/> and the value must come from the one expression that
/// bounds it, so a free string has no path into a span. It repeats for this package the rows that the scan of the sources of NetTiller.Core holds for the retry event, which moved here with the emitter.
/// </summary>
/// <remarks>
/// The scan reads text, so it judges the shape of each call and not its data flow; the tests of the telemetry judge the values. Together they cover an attribute from both sides.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class ConnectRetryTagSourceScanTests
{
	private const string TELEMETRY_FILE = "ConnectRetryTelemetry.cs";

	private const string INSTRUMENTS_FILE = "ResilienceInstruments.cs";

	/// <summary>The value expression each key may be given, and the files that may give it.</summary>
	private static readonly Dictionary<string, (string Value, string[] Files)> _allowed = new(StringComparer.Ordinal)
	{
		["ATTRIBUTE_ERROR_TYPE"] = (@"^errorType$", [TELEMETRY_FILE]),
		["ATTRIBUTE_RETRY_ATTEMPT"] = (@"^retry\.Attempt$", [TELEMETRY_FILE]),
		["ATTRIBUTE_RETRY_DELAY_MS"] = (@"^retry\.Delay\.TotalMilliseconds$", [TELEMETRY_FILE]),

		// The one tag of the instruments of the guards is the outcome, with a value of the five constants of the catalogue, given in the catalogue only: no device, no device type and no state is a tag.
		["TAG_OUTCOME"] = (@"^OUTCOME_(?:OPENED|HALF_OPENED|CLOSED|REPLACED|UNTRACKED)$", [INSTRUMENTS_FILE]),
	};

	private static readonly Regex _keyUse = KeyUsePattern();

	private static readonly Regex _literalKey = LiteralKeyPattern();

	[GeneratedRegex(@"NetTillerTelemetryNames\.((?:TAG|ATTRIBUTE)_\w+)\s*,\s*", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 2000)]
	private static partial Regex KeyUsePattern();

	[GeneratedRegex(@"(SetTag|AddTag|new\s+KeyValuePair<string,\s*object\?>)\s*\(\s*""", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 2000)]
	private static partial Regex LiteralKeyPattern();

	private static IEnumerable<(string Relative, string Text)> Sources() => ResilienceSources.Of("Resilience");

	/// <summary>Reads the expression that starts at an index, up to the comma or the closing bracket that ends it.</summary>
	private static string ExpressionAt(string text, int start)
	{
		int depth = 0;
		bool inString = false;
		int index = start;
		for (; index < text.Length; index++)
		{
			char c = text[index];
			if (inString)
			{
				if (c == '\\')
				{
					index++;
				}
				else if (c == '"')
				{
					inString = false;
				}

				continue;
			}

			switch (c)
			{
				case '"':
					inString = true;
					break;
				case '(' or '[' or '{':
					depth++;
					break;
				case ')' or ']' or '}':
					if (depth == 0)
					{
						return text[start..index].Trim();
					}

					depth--;
					break;
				case ',' when depth == 0:
					return text[start..index].Trim();
			}
		}

		return text[start..index].Trim();
	}

	/// <summary>
	/// Verifies that the scan sees the call sites it is meant to judge: the three attributes of the retry event, in the file of the telemetry, and the five tags of the instruments of the guards, which are all outcome tags and all in the file of the catalogue.
	/// </summary>
	[Fact]
	public void Scan_FindsTheCallSitesOfThePackage()
	{
		// Arrange and Act
		List<(string Relative, string Key)> uses = [.. Sources().SelectMany(source => _keyUse.Matches(source.Text).Select(match => (source.Relative, match.Groups[1].Value)))];

		// Assert
		Assert.Equal(
			[
				(TELEMETRY_FILE, "ATTRIBUTE_ERROR_TYPE"),
				(TELEMETRY_FILE, "ATTRIBUTE_RETRY_ATTEMPT"),
				(TELEMETRY_FILE, "ATTRIBUTE_RETRY_DELAY_MS"),
				(INSTRUMENTS_FILE, "TAG_OUTCOME"),
				(INSTRUMENTS_FILE, "TAG_OUTCOME"),
				(INSTRUMENTS_FILE, "TAG_OUTCOME"),
				(INSTRUMENTS_FILE, "TAG_OUTCOME"),
				(INSTRUMENTS_FILE, "TAG_OUTCOME"),
			],
			uses.Order().ToArray());
	}

	/// <summary>
	/// Verifies that no tag or attribute is created with a key written as a literal: a key is always a constant of the telemetry names, so it is in the catalogue.
	/// </summary>
	[Fact]
	public void NoTagIsCreatedWithALiteralKey()
	{
		// Arrange and Act
		List<string> offenders = [.. Sources().Where(static source => _literalKey.IsMatch(source.Text)).Select(static source => source.Relative)];

		// Assert
		Assert.Empty(offenders);
	}

	/// <summary>
	/// Verifies that every value given to an attribute comes from the expression that bounds it, in the file that is meant to give it.
	/// </summary>
	[Fact]
	public void EveryAttributeValue_ComesFromTheExpressionThatBoundsIt()
	{
		// Arrange
		List<string> problems = [];

		// Act
		foreach ((string relative, string text) in Sources())
		{
			foreach (Match match in _keyUse.Matches(text))
			{
				string key = match.Groups[1].Value;
				string value = ExpressionAt(text, match.Index + match.Length);
				if (!_allowed.TryGetValue(key, out (string Value, string[] Files) rule))
				{
					problems.Add($"{relative}: the key '{key}' is used but is not in the allow-list of this test.");
				}
				else if (!rule.Files.Contains(relative, StringComparer.Ordinal))
				{
					problems.Add($"{relative}: the key '{key}' may only be given a value in {string.Join(", ", rule.Files)}.");
				}
				else if (!Regex.IsMatch(value, rule.Value, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2)))
				{
					problems.Add($"{relative}: the key '{key}' is given '{value}', which is not the bounded expression {rule.Value}.");
				}
			}
		}

		// Assert
		Assert.Empty(problems);
	}

	/// <summary>
	/// Verifies, as a control of the rule above, that a value that does not come from the bounded expression is found: the same scan, given a source that puts the message of a failure into the error type, reports it.
	/// </summary>
	[Fact]
	public void TheRule_FindsAValueThatIsNotTheBoundedExpression()
	{
		// Arrange
		const string source = "{ NetTillerTelemetryNames.ATTRIBUTE_ERROR_TYPE, retry.Failure.Message },";
		Match match = _keyUse.Matches(source).Single();

		// Act
		string value = ExpressionAt(source, match.Index + match.Length);

		// Assert
		Assert.Equal("retry.Failure.Message", value);
		Assert.False(Regex.IsMatch(value, _allowed["ATTRIBUTE_ERROR_TYPE"].Value, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2)));
	}

	/// <summary>
	/// Verifies that the outcome tag is given each of its five values exactly once, with the constant that names the value, in the file of the catalogue and nowhere else: the guards tag with the outcome only, and a value cannot be added without this list changing.
	/// </summary>
	[Fact]
	public void TheOutcomeTag_IsGivenEachOfTheFiveValuesOnce_AndOnlyInTheCatalogue()
	{
		// Arrange and Act
		List<(string Relative, string Value)> values =
		[
			.. Sources().SelectMany(source => _keyUse.Matches(source.Text)
				.Where(static match => match.Groups[1].Value == "TAG_OUTCOME")
				.Select(match => (source.Relative, ExpressionAt(source.Text, match.Index + match.Length)))),
		];

		// Assert
		Assert.Equal(
			[
				(INSTRUMENTS_FILE, "OUTCOME_CLOSED"),
				(INSTRUMENTS_FILE, "OUTCOME_HALF_OPENED"),
				(INSTRUMENTS_FILE, "OUTCOME_OPENED"),
				(INSTRUMENTS_FILE, "OUTCOME_REPLACED"),
				(INSTRUMENTS_FILE, "OUTCOME_UNTRACKED"),
			],
			values.Order().ToArray());
	}

	/// <summary>
	/// Verifies, as a control of the rule for the outcome tag, that a value that is a state, a device or a free text is not the bounded expression: the same pattern refuses each of them, and accepts each of the five constants.
	/// </summary>
	[Fact]
	public void TheRule_RefusesAStateOrADeviceAsTheOutcome_AndAcceptsTheFiveConstants()
	{
		// Arrange
		string pattern = _allowed["TAG_OUTCOME"].Value;
		string[] refused = ["circuit.State", "attempt.Operation.Identity", "\"opened\"", "OUTCOME_ERROR", "outcome", "OUTCOME_OPENED + identity"];
		string[] accepted = ["OUTCOME_OPENED", "OUTCOME_HALF_OPENED", "OUTCOME_CLOSED", "OUTCOME_REPLACED", "OUTCOME_UNTRACKED"];

		// Act and Assert
		Assert.All(refused, value => Assert.False(Regex.IsMatch(value, pattern, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2)), value));
		Assert.All(accepted, value => Assert.True(Regex.IsMatch(value, pattern, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2)), value));
		Assert.Equal(INSTRUMENTS_FILE, Assert.Single(_allowed["TAG_OUTCOME"].Files));
	}

	/// <summary>
	/// Verifies, by reading the sources, that the keys that the package gives a value to are exactly the three attributes of the retry event and the outcome tag: the device type is no tag of any instrument of the package, and no other key is used.
	/// </summary>
	[Fact]
	public void TheKeysUsedByThePackage_AreTheFourOfTheRetryEventAndTheOutcome_AndNeverTheDeviceType()
	{
		// Arrange and Act
		string[] keys = [.. Sources().SelectMany(static source => _keyUse.Matches(source.Text).Select(static match => match.Groups[1].Value)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(["ATTRIBUTE_ERROR_TYPE", "ATTRIBUTE_RETRY_ATTEMPT", "ATTRIBUTE_RETRY_DELAY_MS", "TAG_OUTCOME"], keys);
		Assert.DoesNotContain("TAG_DEVICE_TYPE", keys);
	}
}
