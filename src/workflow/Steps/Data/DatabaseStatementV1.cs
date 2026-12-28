// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Data;

/// <summary>One statement of the <c>Database/Transaction</c> step.</summary>
/// <param name="Command">
/// The SQL text or the name of a stored procedure. It is trusted input: it runs with the rights of the configured connection, so never build it from the input of a
/// run. It must not commit or roll back, since the step does that for all statements together.
/// </param>
/// <param name="Parameters">The parameter values by name, bound as <see cref="DbParameter"/>s and never put into the text.</param>
/// <param name="CommandType">What <paramref name="Command"/> holds: SQL text or the name of a stored procedure.</param>
/// <param name="SkipRestIfNoRows">
/// Whether the statements after this one are left out when it changes no row. An insert of a business key with <c>ON CONFLICT DO NOTHING</c> as the first statement
/// makes the transaction safe to retry this way. The statement has to report a number of rows: one that reports none, such as a <c>SELECT</c>, fails the step.
/// </param>
public sealed record DatabaseStatementV1(
	string Command,
	Dictionary<string, object?>? Parameters = null,
	CommandType CommandType = CommandType.Text,
	bool SkipRestIfNoRows = false);
