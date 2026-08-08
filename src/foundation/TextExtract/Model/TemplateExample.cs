// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Model;

/// <summary>
/// An embedded example of a template of format version 2 or later: an input and the records that the template must produce from it.
/// </summary>
/// <remarks>
/// <para>
/// An example is part of the compiled template and is immutable. It has no effect on an extraction and is run only by
/// <see cref="TextExtractTemplate.CheckExamples(ExtractOptions?, CancellationToken)"/>.
/// </para>
/// </remarks>
internal sealed class TemplateExample
{
	/// <summary>
	/// Initializes an example.
	/// </summary>
	/// <param name="name">The name of the example, as written; it need not be unique and may be empty.</param>
	/// <param name="line">The 1-based line of the <c>example</c> keyword.</param>
	/// <param name="column">The 1-based column of the <c>example</c> keyword.</param>
	/// <param name="input">The input text: the <c>input</c> lines in order, each followed by a line feed; empty when there is no line.</param>
	/// <param name="records">The expected records, in the order of the <c>expect</c> lines.</param>
	internal TemplateExample(string name, int line, int column, string input, ExpectedRecord[] records)
	{
		Name = name;
		Line = line;
		Column = column;
		Input = input;
		Records = records;
	}

	/// <summary>
	/// Gets the name of the example.
	/// </summary>
	internal string Name { get; }

	/// <summary>
	/// Gets the 1-based line of the <c>example</c> keyword.
	/// </summary>
	internal int Line { get; }

	/// <summary>
	/// Gets the 1-based column of the <c>example</c> keyword.
	/// </summary>
	internal int Column { get; }

	/// <summary>
	/// Gets the input text.
	/// </summary>
	internal string Input { get; }

	/// <summary>
	/// Gets the expected records in order.
	/// </summary>
	internal ExpectedRecord[] Records { get; }
}
