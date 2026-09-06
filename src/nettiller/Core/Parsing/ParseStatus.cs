// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Parsing;

/// <summary>
/// The result category of a parse attempt.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="TemplateNotFound"/> is an expected result rather than an error: a command without a template returns raw output. The session treats
/// <see cref="TemplateNotFound"/>, <see cref="Failed"/>, and a <see cref="Parsed"/> outcome with no records alike: it reports a parse failure
/// (<see cref="CommandResult.ParseError"/>), or throws when <see cref="CommandOptions.ThrowOnParseError"/> is set.
/// </para>
/// <para>
/// <see cref="Empty"/> is a success without a row: the session gives an empty list of records, no <see cref="CommandResult.ParseError"/> and no exception, the structured chain gives an empty
/// array, and a workflow step or a Durable Task activity succeeds with no record. The callers that ask for the platforms of a device type one after the other still ask the next one after an
/// <see cref="Empty"/> answer, and report the first <see cref="Empty"/> answer when no platform gives records.
/// </para>
/// </remarks>
public enum ParseStatus
{
	/// <summary>The output was parsed.</summary>
	Parsed = 0,

	/// <summary>No template matched the platform and command.</summary>
	TemplateNotFound = 1,

	/// <summary>A template matched but parsing failed.</summary>
	Failed = 2,

	/// <summary>A template matched and ran over the output, and it found no row: the output holds nothing of what the template reads.</summary>
	/// <remarks>
	/// <para>
	/// A parser reports it only when it can tell that the template fits the output. The TextExtract parser reports it when the run succeeded without a record and at least one rule of the first
	/// template of the set matched a line that is not blank; an output without a line, an output that no rule of the first template matches and an output of which it matched only blank lines
	/// are <see cref="Failed"/>.
	/// </para>
	/// </remarks>
	Empty = 3,
}
