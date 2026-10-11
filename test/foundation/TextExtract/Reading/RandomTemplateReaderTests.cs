// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Conformance;
using GoldBull.TextExtract.Shared;

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// Seeded random tests of the reader. Mutants of sample templates and of templates of the bundle (dropped, swapped, repeated and
/// truncated lines, inserted and replaced random characters) never make reading throw, give diagnostics sorted by line, column
/// and code, and give a template exactly when no diagnostic is an error. The seed is fixed, so every run produces the same
/// mutants and a failure names one that can be produced again.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "Seeded pseudo-random data makes the mutants reproducible; nothing here is security related.")]
public sealed class RandomTemplateReaderTests(ConformanceBundle bundle) : IClassFixture<ConformanceBundle>
{
	private const int SEED = 5_021;
	private const int MUTANTS = 2_400;
	private const int STRICT_MUTANTS = 400;
	private const int BUNDLE_STRIDE = 5;
	private const int TWICE_EVERY = 16;
	private const int EXTRACT_BUNDLE_EVERY = 10;
	private const int SHOWN_FAILURES = 3;

	// Characters that matter to the lexer and to a pattern, a control character, a lone surrogate, a byte-order mark and letters outside ASCII.
	private const string ALPHABET = "`{}()[]|*+?.\\^$\"', \t#:!<>=-_azAZ09\u00E9\u0000\u0001\uD800\uFEFF\r";

	private const string VERSION_ONE_SAMPLE =
		"textextract 1\n"
		+ "# neighbors\n"
		+ "field LOCAL_INTF `\\S+` required\n"
		+ "field CHASSIS_ID `[0-9a-f.]+`\n"
		+ "field PORT_DESC `.*`\n"
		+ "field ADDRESSES `[0-9a-f:.]+` collect placeholder \"none\"\n"
		+ "field TOTAL `\\d+` backfill\n"
		+ "at-end discard\n"
		+ "state Start\n"
		+ "  match `Capability codes:`\n"
		+ "  match `Local interface:\\s+{{LOCAL_INTF}}` then goto Neighbor\n"
		+ "state Neighbor\n"
		+ "  match `Chassis id:\\s+{{CHASSIS_ID}}`\n"
		+ "  match `Port description:\\s+{{PORT_DESC}}` then fall-through\n"
		+ "  match `\\s+IPv?6?:\\s+{{ADDRESSES}}`\n"
		+ "  match `-{5,}` then emit\n"
		+ "  match `Total entries displayed:\\s+{{TOTAL}}` then emit, goto Footer\n"
		+ "state Footer\n"
		+ "  match `.` then abort \"unexpected text after the entry count\"\n";

	private const string VERSION_TWO_SAMPLE =
		"textextract 2\n"
		+ "field IFACE `\\S+` key\n"
		+ "field MTU `\\d+` as int\n"
		+ "field UP `true|false` as bool\n"
		+ "field ADDR `[0-9.]+` as ipv4\n"
		+ "field MAC `\\S+` as mac\n"
		+ "state Start\n"
		+ "  match `{{IFACE}}\\s+{{MTU}}\\s+{{UP}}\\s+{{ADDR}}\\s+{{MAC}}` then emit\n"
		+ "  match `\\s*$`\n"
		+ "  match `.` then abort \"unknown line\"\n"
		+ "example \"one\"\n"
		+ "  input `Gi0/1 1500 true 192.0.2.1 aa:bb:cc:dd:ee:ff`\n"
		+ "  expect IFACE \"Gi0/1\", MTU 1500, UP true, ADDR \"192.0.2.1\", MAC \"aa:bb:cc:dd:ee:ff\"\n";

	// Reads by default, and is rejected for both reasons by the strict options.
	private const string STRICT_SAMPLE =
		"textextract 1\n"
		+ "field A `\\S+`\n"
		+ "field B `\\d+`\n"
		+ "state Start\n"
		+ "  match `{{A}}(?=\\s)\\s+{{B}}` then emit\n"
		+ "  match `(x+)+{{B}}`\n";

	private static readonly string[] FRAGMENTS = ["{{", "}}", "(?=", "(?<", "(a+)+", "{1000}", "match `", "state ", "then goto ", "textextract 2"];

	private static readonly string[] SAMPLES =
	[
		VERSION_ONE_SAMPLE,
		VERSION_TWO_SAMPLE,
		STRICT_SAMPLE,
		TemplateTexts.KEYED_ID_NAME,
		TemplateTexts.KEYED_ID_IP_ABORTING,
	];

	/// <summary>The unmutated sources read, so that the mutants start from valid templates.</summary>
	[Fact]
	public void Parse_UnmutatedSources_Succeed()
	{
		// Arrange
		string[] sources = [.. SAMPLES, .. CuratedSources()];

		// Act
		string[] failed = [.. sources.Where(static source => !TextExtractTemplate.Parse(source).Succeeded)];

		// Assert
		Assert.True(sources.Length > SAMPLES.Length, "The bundle gave no template.");
		Assert.Empty(failed);
	}

	/// <summary>Reading a mutant with the default options never throws and keeps the contract of the result.</summary>
	[Fact]
	public void Parse_RandomMutants_NeverThrowAndKeepTheContractOfTheResult()
	{
		// Arrange
		CancellationToken token = TestContext.Current.CancellationToken;
		TemplateOptions options = TemplateOptions.Default with { MatchTimeout = TimeSpan.FromMilliseconds(50) };
		string[] curated = CuratedSources();
		Random random = new(SEED);
		List<string> failures = [];
		HashSet<string> errorCodes = new(StringComparer.Ordinal);
		int read = 0;
		int refused = 0;

		// Act
		for (int index = 0; index < MUTANTS; index++)
		{
			token.ThrowIfCancellationRequested();
			bool isSample = index % 2 == 0;
			string mutant = Mutate(Source(index, curated), random);
			TemplateParseResult? result = Read(mutant, options, index, failures);
			if (result is null)
			{
				continue;
			}

			errorCodes.UnionWith(result.Diagnostics.Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).Select(static diagnostic => diagnostic.Code));
			if (index % TWICE_EVERY == 0 && !result.Diagnostics.SequenceEqual(TextExtractTemplate.Parse(mutant, options).Diagnostics))
			{
				failures.Add(Describe("a second reading gives other diagnostics", index, mutant));
			}

			if (result.Template is not { } template)
			{
				refused++;
				continue;
			}

			read++;

			// A mutant that reads is run once over lines of its own text, under the short match timeout: extracting never throws for them.
			if (isSample || read % EXTRACT_BUNDLE_EVERY == 0)
			{
				Extract(template, mutant, index, failures, token);
			}
		}

		// Assert
		Assert.True(failures.Count == 0, failures.Count.ToString(CultureInfo.InvariantCulture) + " mutants failed: " + string.Join("\n", failures.Take(SHOWN_FAILURES)));
		Assert.True(read > 100, "Too few mutants read: " + read.ToString(CultureInfo.InvariantCulture));
		Assert.True(refused > 100, "Too few mutants were refused: " + refused.ToString(CultureInfo.InvariantCulture));
		Assert.True(errorCodes.Count >= 10, "Too few kinds of errors: " + string.Join(", ", errorCodes.Order(StringComparer.Ordinal)));
	}

	/// <summary>Reading a mutant with both strict options, which builds every screen, never throws, keeps the contract of the result and admits only templates whose every rule has a screen.</summary>
	[Fact]
	public void Parse_RandomMutantsWithTheStrictOptions_NeverThrowAndKeepTheContractOfTheResult()
	{
		// Arrange
		CancellationToken token = TestContext.Current.CancellationToken;
		TemplateOptions options = TemplateOptions.Default with { MatchTimeout = TimeSpan.FromMilliseconds(50), RequireScreens = true, RejectBacktrackingRisk = true };
		string[] curated = CuratedSources();
		Random random = new(SEED);
		List<string> failures = [];
		HashSet<string> errorCodes = new(StringComparer.Ordinal);
		int read = 0;

		// Act
		for (int index = 0; index < STRICT_MUTANTS; index++)
		{
			token.ThrowIfCancellationRequested();
			string mutant = Mutate(Source(index, curated), random);
			TemplateParseResult? result = Read(mutant, options, index, failures);
			if (result is null)
			{
				continue;
			}

			errorCodes.UnionWith(result.Diagnostics.Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).Select(static diagnostic => diagnostic.Code));
			if (result.Template is not { } template)
			{
				continue;
			}

			read++;
			if (template.States.SelectMany(static state => state.Rules).Any(static rule => rule.GetScreen() is null))
			{
				failures.Add(Describe("an admitted template has a rule without a screen", index, mutant));
			}
		}

		// Assert
		Assert.True(failures.Count == 0, failures.Count.ToString(CultureInfo.InvariantCulture) + " mutants failed: " + string.Join("\n", failures.Take(SHOWN_FAILURES)));
		Assert.True(read > 0, "No mutant passed the strict options.");
		Assert.Contains(DiagnosticCodes.TX0311, errorCodes);
		Assert.Contains(DiagnosticCodes.TX0312, errorCodes);
	}

	// Half of the mutants come from the samples, half from the curated templates of the bundle.
	private static string Source(int index, string[] curated)
	{
		int half = index / 2;
		return index % 2 == 0 ? SAMPLES[half % SAMPLES.Length] : curated[half % curated.Length];
	}

	private static TemplateParseResult? Read(string mutant, TemplateOptions options, int index, List<string> failures)
	{
		TemplateParseResult? result = null;
		Exception? thrown = Record.Exception(() => result = TextExtractTemplate.Parse(mutant, options));
		if (thrown is not null || result is null)
		{
			failures.Add(Describe("reading threw " + thrown, index, mutant));
			return null;
		}

		string? problem = FindProblem(result);
		if (problem is not null)
		{
			failures.Add(Describe(problem, index, mutant));
		}

		return result;
	}

	private static string? FindProblem(TemplateParseResult result)
	{
		bool hasError = result.Diagnostics.Any(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
		if (result.Succeeded == hasError)
		{
			return "Succeeded does not agree with the errors";
		}

		if ((result.Template is null) != hasError)
		{
			return "a template is given with an error, or none without one";
		}

		for (int i = 1; i < result.Diagnostics.Count; i++)
		{
			Diagnostic before = result.Diagnostics[i - 1];
			Diagnostic after = result.Diagnostics[i];
			int order = before.Line.CompareTo(after.Line);
			order = order != 0 ? order : before.Column.CompareTo(after.Column);
			order = order != 0 ? order : string.CompareOrdinal(before.Code, after.Code);
			if (order > 0)
			{
				return "the diagnostics are not sorted";
			}
		}

		return result.Diagnostics.All(static diagnostic => DiagnosticCodes.GetName(diagnostic.Code) is not null) ? null : "a diagnostic has an unknown code";
	}

	private static void Extract(TextExtractTemplate template, string mutant, int index, List<string> failures, CancellationToken cancellationToken)
	{
		string[] lines = mutant.Split('\n');
		string input = string.Join('\n', "Local interface: Gi0/1", "Gi0/1 1500", lines[lines.Length / 2], lines[^1], string.Empty);
		Exception? thrown = Record.Exception(() => template.Extract(input, cancellationToken: cancellationToken));
		if (thrown is not null)
		{
			failures.Add(Describe("extracting threw " + thrown, index, mutant));
		}
	}

	private static string Describe(string problem, int index, string mutant)
	{
		return "mutant " + index.ToString(CultureInfo.InvariantCulture) + " of seed " + SEED.ToString(CultureInfo.InvariantCulture) + ": " + problem + ":\n" + mutant;
	}

	private static string Mutate(string source, Random random)
	{
		List<string> lines = [.. source.Split('\n')];
		int operations = random.Next(1, 4);
		for (int operation = 0; operation < operations; operation++)
		{
			int at = random.Next(lines.Count);
			switch (random.Next(6))
			{
				case 0:
					if (lines.Count > 1)
					{
						lines.RemoveAt(at);
					}

					break;
				case 1:
					int other = random.Next(lines.Count);
					(lines[at], lines[other]) = (lines[other], lines[at]);
					break;
				case 2:
					lines[at] = lines[at][..random.Next(lines[at].Length + 1)];
					break;
				case 3:
					string text = random.Next(2) == 0 ? FRAGMENTS[random.Next(FRAGMENTS.Length)] : new string(ALPHABET[random.Next(ALPHABET.Length)], 1);
					lines[at] = lines[at].Insert(random.Next(lines[at].Length + 1), text);
					break;
				case 4:
					if (lines[at].Length > 0)
					{
						char[] characters = lines[at].ToCharArray();
						characters[random.Next(characters.Length)] = ALPHABET[random.Next(ALPHABET.Length)];
						lines[at] = new string(characters);
					}

					break;
				default:
					lines.Insert(random.Next(lines.Count + 1), lines[at]);
					break;
			}
		}

		return string.Join('\n', lines);
	}

	// Every fifth template of the bundle, in the ordinal order of the names.
	private string[] CuratedSources()
	{
		IReadOnlyList<BundledTemplate> templates = BundledTemplates.Enumerate(bundle);
		return [.. templates.Where(static (_, position) => position % BUNDLE_STRIDE == 0).Select(static template => template.Text)];
	}
}
