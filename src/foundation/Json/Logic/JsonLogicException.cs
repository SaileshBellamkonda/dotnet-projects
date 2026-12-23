// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Json.Logic.Internal;

namespace GoldBull.Json.Logic;

/// <summary>
/// The exception thrown when a JSON Logic rule is not valid or cannot be evaluated.
/// </summary>
public sealed class JsonLogicException : Exception
{
	/// <summary>
	/// Initializes a new instance of the <see cref="JsonLogicException"/> class.
	/// </summary>
	public JsonLogicException()
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="JsonLogicException"/> class with a message.
	/// </summary>
	/// <param name="message">What is wrong.</param>
	public JsonLogicException(string message)
		: base(message)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="JsonLogicException"/> class with a message and a cause.
	/// </summary>
	/// <param name="message">What is wrong.</param>
	/// <param name="innerException">The exception that caused this one.</param>
	public JsonLogicException(string message, Exception innerException)
		: base(message, innerException)
	{
	}

	/// <summary>
	/// Gets the operator that failed.
	/// </summary>
	/// <value>The operator name, or <see langword="null"/> when no operator is concerned.</value>
	public string? Operator { get; init; }

	/// <summary>
	/// Gets where in the rule the failure is.
	/// </summary>
	/// <value>A JSON Pointer to the rule node, or <see langword="null"/> when it is not known.</value>
	public string? Path { get; init; }

	// What throw raised, which the last arm of try reads.
	internal LogicValue? Thrown { get; init; }

	// A limit of the engine was reached, which try does not handle.
	internal bool IsLimit { get; init; }
}
