// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract;

/// <summary>
/// What an extraction did line by line: the state, the rules that fired, their captures and their actions.
/// </summary>
/// <remarks>
/// <para>
/// There is one entry for each examined line, in order; a line that no rule matched has an entry without rules. A line that
/// failed the run (an <c>abort</c> rule, a match timeout or the record limit) is present with the rules that had fired. A
/// line that was never examined (the input was too long, or the line itself was) has no entry, and neither has the
/// <c>emit</c> of the end-of-input handling. A failed run keeps its trace. A template set holds the entries of its templates
/// in template order, each with the template name as <see cref="ExtractTraceLine.Source"/>.
/// </para>
/// <para>
/// The trace holds device text (the captured values of the input); it must be handled like the input.
/// </para>
/// <para>
/// All lists are read-only for the caller.
/// </para>
/// </remarks>
/// <seealso cref="ExtractOptions.Trace"/>
/// <seealso cref="ExtractResult.Trace"/>
public sealed class ExtractTrace
{
	/// <summary>
	/// Initializes a trace.
	/// </summary>
	/// <param name="lines">The line entries; the list is kept as it is, so it must be read-only.</param>
	/// <param name="isTruncated">Whether a line was examined after the limit of entries was reached.</param>
	internal ExtractTrace(IReadOnlyList<ExtractTraceLine> lines, bool isTruncated)
	{
		Lines = lines;
		IsTruncated = isTruncated;
	}

	/// <summary>
	/// Gets the line entries in the order the lines were examined.
	/// </summary>
	/// <value>A read-only list; empty when no line was examined.</value>
	public IReadOnlyList<ExtractTraceLine> Lines { get; }

	/// <summary>
	/// Gets a value indicating whether entries are missing because <see cref="ExtractTraceOptions.MaxLines"/> was reached.
	/// </summary>
	/// <value><see langword="true"/> when a line was examined that has no entry.</value>
	public bool IsTruncated { get; }
}
