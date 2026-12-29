// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Rest.Model;

/// <summary>The exception thrown when a connector definition is refused.</summary>
/// <remarks>The message names the operation and the member, and never repeats a value of the document.</remarks>
public sealed class RestConnectorDefinitionException : Exception
{
	/// <summary>Initializes a new instance of the <see cref="RestConnectorDefinitionException"/> class.</summary>
	public RestConnectorDefinitionException()
		: base("The connector definition is refused.")
	{
	}

	/// <summary>Initializes a new instance of the <see cref="RestConnectorDefinitionException"/> class with a message.</summary>
	/// <param name="message">The message that describes the refusal.</param>
	public RestConnectorDefinitionException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="RestConnectorDefinitionException"/> class with a message and a cause.</summary>
	/// <param name="message">The message that describes the refusal.</param>
	/// <param name="innerException">The exception that caused this one.</param>
	public RestConnectorDefinitionException(string message, Exception innerException)
		: base(message, innerException)
	{
	}

	internal RestConnectorDefinitionException(string? operation, string? member, string problem)
		: base(Describe(operation, member, problem))
	{
		Operation = operation;
		Member = member;
	}

	/// <summary>Gets the operation that is refused.</summary>
	/// <value>The name of the operation, or <see langword="null"/> when the refusal is not about one.</value>
	public string? Operation { get; }

	/// <summary>Gets the member that is refused.</summary>
	/// <value>The member, such as <c>query.limit</c>, or <see langword="null"/> when the refusal is about the whole document.</value>
	public string? Member { get; }

	private static string Describe(string? operation, string? member, string problem) => (operation, member) switch
	{
		(null, null) => $"The connector definition is refused: {problem}",
		(null, _) => $"The member '{member}' of the connector definition is refused: {problem}",
		(_, null) => $"The operation '{operation}' of the connector definition is refused: {problem}",
		_ => $"The member '{member}' of the operation '{operation}' is refused: {problem}",
	};
}
