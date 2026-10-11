// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Shared;
using static GoldBull.TextExtract.Shared.CatalogParsing;
using static GoldBull.TextExtract.Shared.ListContract;
using static GoldBull.TextExtract.Shared.TemplateTexts;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Contracts;

/// <summary>
/// Tests that every list the API exposes (<c>FieldNames</c>, <c>Items</c>, <c>Fields</c>, <c>KeyFieldNames</c>, <c>StateNames</c>,
/// <c>Templates</c>, <c>Entries</c>, <c>TemplateNames</c>, <c>Diagnostics</c>, <c>Records</c>) is read-only for the caller and stays so
/// (section 8.1 of the TextExtract specification): an immutable array or a read-only wrapper, never a mutable list or an array handed out through the interface.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
public sealed class ReadOnlyExposureTests
{
	private const string RICH = """
		textextract 1

		field ID    `\d+`  key
		field NAME  `\S+`  carry
		field TAGS  `\S+`  collect placeholder "-"
		field SPARE `\S+`

		at-end discard

		state Start
				match `host\s+{{ID}}\s+{{NAME}}` then emit
				match `tag\s+{{TAGS}}`
		state Second
				match `x` then goto Start
		""";

	private static readonly Diagnostic SAMPLE = new("TX0000", DiagnosticSeverity.Info, "sample", 0, 0);

	/// <summary>The lists of a template are read-only: the fields, the field names, the key field names and the state names.</summary>
	[Fact]
	public void Template_Lists_AreReadOnly()
	{
		// Arrange
		TextExtractTemplate template = Compile(RICH);
		FieldDefinition field = template.Fields[0];

		// Act & Assert
		AssertReadOnlyList(template.Fields, field);
		AssertReadOnlyList(template.FieldNames, "other");
		AssertReadOnlyList(template.KeyFieldNames, "other");
		AssertReadOnlyList(template.StateNames, "other");
		Assert.Equal(["ID", "NAME", "TAGS", "SPARE"], template.FieldNames.ToArray());
		Assert.Equal(["ID"], template.KeyFieldNames.ToArray());
		Assert.Equal(["Start", "Second"], template.StateNames.ToArray());
	}

	/// <summary>The lists of a parse result and of an extraction result are read-only, for a success and for a failure.</summary>
	[Fact]
	public void Results_Lists_AreReadOnly()
	{
		// Arrange
		TemplateParseResult parsed = TextExtractTemplate.Parse(RICH.Replace("\r\n", "\n", StringComparison.Ordinal));
		TemplateParseResult failed = TextExtractTemplate.Parse("textextract 4\n");
		TextExtractTemplate template = parsed.Template!;
		ExtractResult success = template.Extract("host 1 a\ntag t\nhost 2 b\n");
		ExtractResult failure = Compile("textextract 1\nfield A `x`\nstate S\n  match `{{A}}` then abort\n").Extract("x\n");

		// Act & Assert
		AssertReadOnlyList(parsed.Diagnostics, SAMPLE);
		AssertReadOnlyList(failed.Diagnostics, SAMPLE);
		AssertReadOnlyList(success.FieldNames, "other");
		AssertReadOnlyList(success.Records, success.Records[0]);
		AssertReadOnlyList(success.Diagnostics, SAMPLE);
		AssertReadOnlyList(failure.FieldNames, "other");
		AssertReadOnlyList(failure.Records, success.Records[0]);
		AssertReadOnlyList(failure.Diagnostics, SAMPLE);
	}

	/// <summary>The lines of a trace, the rules of a line and the captures of a rule are read-only, for a template and for a set, a failed run included.</summary>
	[Fact]
	public void Trace_Lists_AreReadOnly()
	{
		// Arrange
		ExtractOptions options = ExtractOptions.Default with { Trace = ExtractTraceOptions.Default };
		ExtractResult single = Compile(RICH).Extract("host 1 a\nnoise\n", options);
		TemplateSet set = TemplateSet.Create("hosts", [Compile(HOSTS), Compile(ADDRESSES)], ["hosts", "addresses"]).Set!;
		ExtractResult joined = set.Extract(Fence(HOSTS_AND_ADDRESSES_TEXT), options);
		ExtractResult failed = Compile("textextract 1\nfield A `x`\nstate S\n  match `{{A}}` then abort\n").Extract("x\n", options);

		// Act & Assert
		foreach (ExtractResult result in (ExtractResult[])[single, joined, failed])
		{
			ExtractTrace trace = result.Trace!;
			ExtractTraceLine line = trace.Lines.First(static candidate => candidate.Rules.Count > 0);
			ExtractTraceRule rule = line.Rules[0];
			AssertReadOnlyList(trace.Lines, line);
			AssertReadOnlyList(line.Rules, rule);
			AssertReadOnlyList(rule.Captures, new ExtractTraceCapture("other", null));
		}

		ExtractTraceLine unmatched = single.Trace!.Lines[1];
		Assert.Empty(unmatched.Rules);
		AssertReadOnlyList(unmatched.Rules, single.Trace.Lines[0].Rules[0]);
	}

	/// <summary>The lists of the drift signals are read-only, for a set and for a template, empty ones included.</summary>
	[Fact]
	public void Drift_Lists_AreReadOnly()
	{
		// Arrange
		ExtractOptions options = ExtractOptions.Default with { Drift = ExtractDriftOptions.Default };
		TemplateSet set = TemplateSet.Create("hosts", [Compile(HOSTS), Compile(ADDRESSES)], ["hosts", "addresses"]).Set!;
		ExtractResult joined = set.Extract(Fence(HOSTS_AND_ADDRESSES_TEXT), options);
		ExtractResult single = Compile(RICH).Extract("noise\n", options);

		// Act & Assert
		Assert.NotEmpty(joined.Drift!.DroppedJoinRecords);
		Assert.NotEmpty(single.Drift!.UnmatchedLines);
		Assert.Empty(single.Drift.DroppedJoinRecords);
		AssertReadOnlyList(joined.Drift.UnmatchedLines, new UnmatchedLine("other", 1));
		AssertReadOnlyList(joined.Drift.DroppedJoinRecords, new DroppedJoinRecord("other", 1));
		AssertReadOnlyList(single.Drift.UnmatchedLines, new UnmatchedLine("other", 1));
		AssertReadOnlyList(single.Drift.DroppedJoinRecords, new DroppedJoinRecord("other", 1));
	}

	/// <summary>The names of a record and the items of a list value are read-only.</summary>
	[Fact]
	public void RecordAndValue_Lists_AreReadOnly()
	{
		// Arrange
		ExtractResult result = Compile(RICH).Extract("tag t1\ntag t2\nhost 1 a\n");
		ExtractRecord record = result.Records[0];
		FieldValue list = record["TAGS"];

		// Act & Assert
		Assert.True(list.IsList);
		AssertReadOnlyList(record.FieldNames, "other");
		AssertReadOnlyList(list.Items, "other");
		AssertReadOnlyList(FieldValue.FromItems(["a", "b"]).Items, "other");
		AssertReadOnlyList(FieldValue.FromText("x").Items, "other");
		AssertReadOnlyList(default(FieldValue).Items, "other");
		Assert.Equal(["t1", "t2"], list.Items.ToArray());
	}

	/// <summary>A caller that changes the list it gave to <c>FromItems</c> changes nothing in the value.</summary>
	[Fact]
	public void FieldValue_ListGivenByTheCaller_IsCopied()
	{
		// Arrange
		List<string> items = ["a", "b"];
		FieldValue value = FieldValue.FromItems(items);

		// Act
		items.Add("c");
		items[0] = "changed";

		// Assert
		Assert.Equal(["a", "b"], value.Items.ToArray());
	}

	/// <summary>The lists of a template set, of its result and of its extraction results are read-only.</summary>
	[Fact]
	public void Set_Lists_AreReadOnly()
	{
		// Arrange
		TemplateSetResult created = TemplateSet.Create("hosts", [Compile(HOSTS), Compile(ADDRESSES)], ["hosts", "addresses"]);
		TemplateSetResult duplicate = TemplateSet.Create("dup", [Compile(HOSTS), Compile(HOSTS)], ["a", "b"]);
		TemplateSetResult refused = TemplateSet.Create("x", []);
		TemplateSet set = created.Set!;
		ExtractResult result = set.Extract(Fence(HOSTS_AND_ADDRESSES_TEXT));
		ExtractResult failed = set.Extract("a" + new string('x', 70_000) + "\n", With(ExtractLimits.Default with { MaxLineChars = 5 }));

		// Act & Assert
		AssertReadOnlyList(set.Templates, set.Templates[0]);
		AssertReadOnlyList(set.FieldNames, "other");
		AssertReadOnlyList(((IExtractor)set).FieldNames, "other");
		AssertReadOnlyList(created.Diagnostics, SAMPLE);
		AssertReadOnlyList(duplicate.Diagnostics, SAMPLE);
		AssertReadOnlyList(refused.Diagnostics, SAMPLE);
		AssertReadOnlyList(result.FieldNames, "other");
		AssertReadOnlyList(result.Records, result.Records[0]);
		AssertReadOnlyList(result.Diagnostics, SAMPLE);
		AssertReadOnlyList(failed.Diagnostics, SAMPLE);
		AssertReadOnlyList(failed.Records, result.Records[0]);
		Assert.Equal(2, set.Templates.Count);
	}

	/// <summary>The columns of a template and of a set are read-only: of one template, of several that add columns and of several that add none.</summary>
	[Fact]
	public void Columns_Lists_AreReadOnly()
	{
		// Arrange
		ColumnDefinition sample = new("other", FieldType.Text, false, false, false, 0);
		TextExtractTemplate template = Compile(RICH);
		TemplateSet one = TemplateSet.Create("one", [Compile(HOSTS)]).Set!;
		TemplateSet joined = TemplateSet.Create("hosts", [Compile(HOSTS), Compile(ADDRESSES)], ["hosts", "addresses"]).Set!;
		TemplateSet adding = TemplateSet.Create("same", [Compile(HOSTS), Compile(HOSTS)], ["a", "b"]).Set!;

		// Act & Assert
		AssertReadOnlyList(template.Columns, sample);
		AssertReadOnlyList(one.Columns, sample);
		AssertReadOnlyList(joined.Columns, sample);
		AssertReadOnlyList(adding.Columns, sample);
		Assert.Equal(["ID", "NAME", "TAGS", "SPARE"], template.Columns.Select(static column => column.Name).ToArray());
		Assert.Equal(["ID", "NAME", "IP"], joined.Columns.Select(static column => column.Name).ToArray());
		Assert.Equal(["ID", "NAME"], adding.Columns.Select(static column => column.Name).ToArray());
	}

	/// <summary>The lists of a catalog, of its entries and of its parse results are read-only.</summary>
	[Fact]
	public void Catalog_Lists_AreReadOnly()
	{
		// Arrange
		CatalogParseResult parsed = Parse("catalog 1\nentry `a` `b` uses t, u\nentry `c` `d` uses v");
		CatalogParseResult failed = Parse("catalog 2");
		TemplateCatalog catalog = parsed.Catalog!;

		// Act & Assert
		AssertReadOnlyList(catalog.Entries, catalog.Entries[0]);
		AssertReadOnlyList(catalog.Entries[0].TemplateNames, "other");
		AssertReadOnlyList(catalog.Entries[1].TemplateNames, "other");
		AssertReadOnlyList(parsed.Diagnostics, SAMPLE);
		AssertReadOnlyList(failed.Diagnostics, SAMPLE);
		Assert.Equal(["t", "u"], catalog.Entries[0].TemplateNames.ToArray());
		Assert.Equal(2, catalog.Entries.Count);
	}

	/// <summary>The diagnostics of a lookup and of <c>GetTemplate</c> are read-only, for a success and for a failure.</summary>
	[Fact]
	public void Library_Lists_AreReadOnly()
	{
		// Arrange
		RecordingSource source = new RecordingSource()
			.Add("good", HOSTS)
			.Add("good2", HOSTS)
			.Add("broken", "textextract 1\nfield A `x`\n");
		TemplateLibrary library = source.CreateLibrary("catalog 1\nentry `p` `ok` uses good, good2\nentry `p` `bad` uses broken, missing");

		// Act
		LibraryLookup ok = library.Find("p", "ok")!;
		LibraryLookup bad = library.Find("p", "bad")!;
		TemplateParseResult template = library.GetTemplate("good");
		TemplateParseResult missing = library.GetTemplate("missing");

		// Assert
		Assert.NotEmpty(ok.Diagnostics);
		Assert.NotEmpty(bad.Diagnostics);
		AssertReadOnlyList(ok.Diagnostics, SAMPLE);
		AssertReadOnlyList(bad.Diagnostics, SAMPLE);
		AssertReadOnlyList(template.Diagnostics, SAMPLE);
		AssertReadOnlyList(missing.Diagnostics, SAMPLE);
		AssertReadOnlyList(library.Catalog.Entries, library.Catalog.Entries[0]);
		AssertReadOnlyList(ok.Entry.TemplateNames, "other");
		AssertReadOnlyList(ok.Set!.Templates, ok.Set.Templates[0]);
		AssertReadOnlyList(ok.Set.FieldNames, "other");
	}

	/// <summary>The diagnostics of a <see cref="TemplateException"/> are read-only, and a list the caller gave is copied.</summary>
	[Fact]
	public void TemplateException_Diagnostics_AreReadOnlyAndCopied()
	{
		// Arrange
		List<Diagnostic> given = [new Diagnostic("TX0002", DiagnosticSeverity.Error, "first error", 1, 1)];
		TemplateException exception = new(given);

		// Act
		given.Add(SAMPLE);
		given.Clear();

		// Assert
		AssertReadOnlyList(exception.Diagnostics, SAMPLE);
		Assert.Single(exception.Diagnostics);
		AssertReadOnlyList(new TemplateException().Diagnostics, SAMPLE);
		AssertReadOnlyList(new TemplateException("message").Diagnostics, SAMPLE);
		AssertReadOnlyList(new TemplateException("message", new InvalidOperationException()).Diagnostics, SAMPLE);
	}

	/// <summary>A list read twice from the same object has the same content, and a change attempted through a cast fails and leaves it so.</summary>
	[Fact]
	public void Lists_ReadTwice_HaveTheSameContent()
	{
		// Arrange
		TemplateSet set = TemplateSet.Create("hosts", [Compile(HOSTS), Compile(ADDRESSES)], ["hosts", "addresses"]).Set!;
		TemplateCatalog catalog = ParseValid("catalog 1\nentry `a` `b` uses t, u");

		// Act
		if (set.FieldNames is IList<string> names)
		{
			Assert.Throws<NotSupportedException>(() => names.Add("x"));
		}

		if (catalog.Entries[0].TemplateNames is IList<string> templateNames)
		{
			Assert.Throws<NotSupportedException>(() => templateNames[0] = "changed");
		}

		// Assert
		Assert.Equal(["ID", "NAME", "IP"], set.FieldNames.ToArray());
		Assert.Equal(set.FieldNames.ToArray(), set.FieldNames.ToArray());
		Assert.Equal(["t", "u"], catalog.Entries[0].TemplateNames.ToArray());
	}
}
