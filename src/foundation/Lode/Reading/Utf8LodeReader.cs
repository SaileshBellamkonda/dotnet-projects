// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Reading;

/// <summary>
/// Reads one Lode document from its UTF-8 bytes.
/// </summary>
/// <remarks>
/// <para>
/// The reader does not turn the document into a string first. It enforces every limit before it allocates for the value
/// that breaches it, and it returns no data when it reports an error.
/// </para>
/// </remarks>
public ref struct Utf8LodeReader
{
	/// <summary>Initializes a reader of a document.</summary>
	/// <param name="utf8">The bytes of the document.</param>
	/// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
	public Utf8LodeReader(ReadOnlySpan<byte> utf8, LodeReaderOptions? options = null)
	{
		throw new NotImplementedException();
	}

	/// <summary>Gets the language version of the document.</summary>
	/// <value>The value of <c>%lode</c>, or 1.0 without one. Set by <see cref="ReadDocument"/>.</value>
	public Version? Version { get; }

	/// <summary>Gets the profile the document says it was written for.</summary>
	/// <value>The value of <c>%profile</c>, or <see cref="LodeProfile.Data"/> without one. Set by <see cref="ReadDocument"/>.</value>
	public LodeProfile Profile { get; }

	/// <summary>Gets the schema that the document names.</summary>
	/// <value>The reference of <c>%schema</c>, or <see langword="null"/>. The reader never loads it.</value>
	public string? SchemaReference { get; }

	/// <summary>Gets the pin of the schema that the document names.</summary>
	/// <value>The 64 hexadecimal digits after <c>sha256:</c>, or <see langword="null"/>.</value>
	public string? SchemaPin { get; }

	/// <summary>Reads the whole document.</summary>
	/// <returns>The data and the diagnostics.</returns>
	public LodeReadResult ReadDocument()
		=> throw new NotImplementedException();
}
