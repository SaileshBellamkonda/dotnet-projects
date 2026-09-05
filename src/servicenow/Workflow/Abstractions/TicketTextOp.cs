// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow;

/// <summary>
/// Specifies what a <see cref="TicketTextStepV1"/> does to the text it receives.
/// </summary>
/// <remarks>
/// <para>
/// The steps of a <see cref="TicketDerivedFieldV1"/> run in order, each on the output of the one before; the first receives the value
/// of the source field. A step that extracts a value without a match yields an empty value.
/// </para>
/// </remarks>
public enum TicketTextOp
{
	/// <summary>Removes the lines that match (<see cref="TicketTextStepV1.Mode"/> and <see cref="TicketTextStepV1.Pattern"/>).</summary>
	ExcludeLines = 0,

	/// <summary>Keeps only the lines that match (<see cref="TicketTextStepV1.Mode"/> and <see cref="TicketTextStepV1.Pattern"/>).</summary>
	IncludeLines = 1,

	/// <summary>Takes the first match of a regular expression, or one of its capture groups (<see cref="TicketTextStepV1.Group"/>).</summary>
	Extract = 2,

	/// <summary>Takes every match of a regular expression, or one of its capture groups, and joins them with <see cref="TicketTextStepV1.Separator"/>.</summary>
	ExtractAll = 3,

	/// <summary>Replaces every match of a regular expression with <see cref="TicketTextStepV1.Replacement"/>, where <c>$1</c> refers to a capture group.</summary>
	Replace = 4,

	/// <summary>Trims the text, collapses runs of white space, and folds the case, as <see cref="TicketTextStepV1.Options"/> says.</summary>
	Normalize = 5,
}
