// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Model;

namespace GoldBull.Lode.Reading;

/// <summary>
/// Reads one Lode document from its UTF-8 bytes.
/// </summary>
/// <remarks>
/// <para>
/// The reader does not turn the document into a string first. It enforces every limit before it allocates for the value
/// that breaches it, and it returns no data when it reports an error.
/// </para>
/// <para>
/// The reader reads data and evaluates nothing: a construct of the full profile is <c>GBLD0301</c>, also when the profile
/// of the options is <see cref="LodeProfile.Full"/>. The <c>GoldBull.Lode.Expressions</c> package evaluates such documents.
/// </para>
/// </remarks>
public ref struct Utf8LodeReader
{
	private readonly ReadOnlySpan<byte> _utf8;
	private readonly LodeReaderOptions _options;

	/// <summary>Initializes a reader of a document.</summary>
	/// <param name="utf8">The bytes of the document.</param>
	/// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
	public Utf8LodeReader(ReadOnlySpan<byte> utf8, LodeReaderOptions? options = null)
	{
		_utf8 = utf8;
		_options = options ?? new LodeReaderOptions();
	}

	/// <summary>Gets a value indicating whether <see cref="TagPositions"/> is filled.</summary>
	/// <value>Set for a conversion that reports a tag where it stands.</value>
	internal bool RecordTags { get; init; }

	/// <summary>Gets where each tagged value of the last read stands.</summary>
	/// <value>By reference; empty unless <see cref="RecordTags"/> is set.</value>
	internal Dictionary<LodeNode, TextPosition> TagPositions { get; } = new(ReferenceEqualityComparer.Instance);

	/// <summary>Gets the table that receives where values and keys stand.</summary>
	/// <value>Set for typed reading; <see langword="null"/> when the positions are not wanted.</value>
	internal SourcePositions? Positions { get; init; }

	/// <summary>Gets what reads the constructs of the full profile.</summary>
	/// <value>Set by an evaluator; <see langword="null"/> reads those constructs as errors.</value>
	internal FullProfileSyntax? Syntax { get; init; }

	/// <summary>Gets the most values that the document may hold, when fewer than the limit of the options.</summary>
	/// <value><see langword="null"/> for the limit alone.</value>
	internal int? NodeBudget { get; init; }

	/// <summary>Gets the number of values that the last read made.</summary>
	/// <value>Set by <see cref="ReadDocument"/>.</value>
	internal int Nodes { get; private set; }

	/// <summary>Gets the language version of the document.</summary>
	/// <value>The value of <c>%lode</c>, or 1.0 without one. Set by <see cref="ReadDocument"/>.</value>
	public Version? Version { get; private set; }

	/// <summary>Gets the profile the document says it was written for.</summary>
	/// <value>The value of <c>%profile</c>, or <see cref="LodeProfile.Data"/> without one. Set by <see cref="ReadDocument"/>.</value>
	public LodeProfile Profile { get; private set; }

	/// <summary>Gets the schema that the document names.</summary>
	/// <value>The reference of <c>%schema</c>, or <see langword="null"/>. The reader never loads it.</value>
	public string? SchemaReference { get; private set; }

	/// <summary>Gets the pin of the schema that the document names.</summary>
	/// <value>The 64 hexadecimal digits after <c>sha256:</c>, or <see langword="null"/>.</value>
	public string? SchemaPin { get; private set; }

	/// <summary>Gets where the reference of <c>%schema</c> stands.</summary>
	/// <value>Its first character, when there is one.</value>
	internal TextPosition SchemaReferenceAt { get; private set; }

	/// <summary>Reads the whole document.</summary>
	/// <returns>The data and the diagnostics.</returns>
	public LodeReadResult ReadDocument()
	{
		LodeLimits limits = _options.Limits ?? new LodeLimits();
		DiagnosticBag diagnostics = new(limits.MaxDiagnostics, _options.SourceName);
		if (_utf8.Length > limits.MaxDocumentBytes)
		{
			string largest = DiagnosticFactory.Text(limits.MaxDocumentBytes);
			diagnostics.Add(DiagnosticFactory.Create(DiagnosticCodes.GBLD0010, 0, 0, -1, string.Empty, _options.SourceName, largest));
			return new LodeReadResult(null, diagnostics.ToList());
		}

		Parser parser = new(_utf8, _options, limits, diagnostics, Syntax) { TagPositions = RecordTags ? TagPositions : null, Positions = Positions, NodeBudget = NodeBudget };
		LodeNode? document = parser.Parse();
		Nodes = parser.Nodes;
		Version = parser.Version;
		Profile = parser.Profile;
		SchemaReference = parser.SchemaReference;
		SchemaPin = parser.SchemaPin;
		SchemaReferenceAt = parser.SchemaReferenceAt;
		return new LodeReadResult(document, diagnostics.ToList());
	}
}
