// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow;

/// <summary>
/// Describes one text step of a <see cref="TicketDerivedFieldV1"/>.
/// </summary>
/// <param name="Op">What the step does.</param>
/// <remarks>
/// <para>
/// Which of the other members a step uses depends on <see cref="Op"/>:
/// </para>
/// <list type="table">
///   <listheader><term>Op</term><description>Members used</description></listheader>
///   <item><term><see cref="TicketTextOp.ExcludeLines"/>, <see cref="TicketTextOp.IncludeLines"/></term><description><see cref="Mode"/> (required), <see cref="Pattern"/> (required), <see cref="Options"/></description></item>
///   <item><term><see cref="TicketTextOp.Extract"/>, <see cref="TicketTextOp.ExtractAll"/></term><description><see cref="Pattern"/> (required), <see cref="Group"/>, <see cref="Options"/>, and for <see cref="TicketTextOp.ExtractAll"/> <see cref="Separator"/></description></item>
///   <item><term><see cref="TicketTextOp.Replace"/></term><description><see cref="Pattern"/> (required), <see cref="Replacement"/> (required), <see cref="Options"/></description></item>
///   <item><term><see cref="TicketTextOp.Normalize"/></term><description><see cref="Options"/></description></item>
/// </list>
/// <para>
/// A step does not need regular-expression knowledge to exclude or include lines: choose a literal <see cref="Mode"/>. Regular
/// expressions run on a linear-time engine, so lookarounds and backreferences are not supported.
/// </para>
/// </remarks>
public record TicketTextStepV1(TicketTextOp Op)
{
	/// <summary>
	/// Gets or sets how a line is compared with <see cref="Pattern"/>.
	/// </summary>
	/// <value>
	/// A <see cref="TicketLineMatchMode"/>. Required for <see cref="TicketTextOp.ExcludeLines"/> and <see cref="TicketTextOp.IncludeLines"/>, which have no
	/// hidden default so that literal text is never taken for a regular expression by accident; rejected for every other op.
	/// </value>
	public TicketLineMatchMode? Mode { get; init; }

	/// <summary>
	/// Gets or sets the regular expression, or, in a literal <see cref="Mode"/>, the text to look for.
	/// </summary>
	/// <value>A non-empty string, or <see langword="null"/> for <see cref="TicketTextOp.Normalize"/>.</value>
	public string? Pattern { get; init; }

	/// <summary>
	/// Gets or sets the text that replaces every match of <see cref="TicketTextOp.Replace"/>.
	/// </summary>
	/// <value>A string in which <c>$1</c> refers to a capture group, or <see langword="null"/> for the other ops.</value>
	public string? Replacement { get; init; }

	/// <summary>
	/// Gets or sets the capture group that <see cref="TicketTextOp.Extract"/> and <see cref="TicketTextOp.ExtractAll"/> take.
	/// </summary>
	/// <value>A group number, or <see langword="null"/> for group 1 when the pattern has capture groups and group 0 (the whole match) when it has none.</value>
	public int? Group { get; init; }

	/// <summary>
	/// Gets or sets the options of the step.
	/// </summary>
	/// <value>
	/// In <see cref="TicketLineMatchMode.Regex"/> mode, and for the extract and replace ops, the names of <see cref="System.Text.RegularExpressions.RegexOptions"/>
	/// separated by commas; the default is case-insensitive. In a literal mode, <c>Ordinal</c> (case-sensitive) or <c>OrdinalIgnoreCase</c> (the default).
	/// For <see cref="TicketTextOp.Normalize"/>, a comma-separated subset of <c>Trim</c>, <c>CollapseWhitespace</c> and <c>IgnoreCase</c> naming the
	/// normalizations to apply, or <c>None</c> to apply none; <see langword="null"/> applies all three.
	/// </value>
	public string? Options { get; init; }

	/// <summary>
	/// Gets or sets the text that <see cref="TicketTextOp.ExtractAll"/> puts between the matches it joins.
	/// </summary>
	/// <value>A string. Defaults to a line feed.</value>
	public string Separator { get; init; } = "\n";
}
