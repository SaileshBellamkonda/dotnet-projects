// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Execution.Testing;

/// <summary>
/// Represents one failed test, capped in size and with secrets redacted.
/// </summary>
/// <param name="Name">The name of the test.</param>
/// <param name="Message">The failure message, on one line.</param>
/// <param name="StackTrace">The first lines of the stack trace, or <see langword="null"/> when the report has none.</param>
public sealed record TestFailure(string Name, string Message, string? StackTrace)
{
	/// <summary>Gets the class and method of the test.</summary>
	/// <value>The full name, or <see langword="null"/> when the report does not give it.</value>
	public string? Method { get; init; }
}
