// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow;

/// <summary>
/// Specifies how a line of a text field is compared with the value of an <see cref="TicketTextOp.ExcludeLines"/> or
/// <see cref="TicketTextOp.IncludeLines"/> step.
/// </summary>
/// <remarks>
/// <para>
/// The four literal modes compare the trimmed line with ordinal string comparison and need no regular-expression knowledge.
/// <see cref="Regex"/> matches the raw line with a linear-time regular expression. The members mirror the text-line match modes of
/// the JSON Logic library by name and order, so the contract does not depend on that library's enum; a test keeps the two in step.
/// </para>
/// </remarks>
public enum TicketLineMatchMode
{
	/// <summary>The pattern is a regular expression that is matched against the raw line.</summary>
	Regex = 0,

	/// <summary>The trimmed line starts with the pattern.</summary>
	StartsWith = 1,

	/// <summary>The trimmed line ends with the pattern.</summary>
	EndsWith = 2,

	/// <summary>The trimmed line contains the pattern.</summary>
	Contains = 3,

	/// <summary>The trimmed line is equal to the pattern.</summary>
	Equals = 4,
}
