// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Pointer;

/// <summary>
/// The exception thrown when a JSON Pointer is not valid or does not match a value in a document.
/// </summary>
public sealed class JsonPointerException : Exception
{
	/// <summary>
	/// Initializes a new instance of the <see cref="JsonPointerException"/> class.
	/// </summary>
	public JsonPointerException()
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="JsonPointerException"/> class with a message.
	/// </summary>
	/// <param name="message">What is wrong.</param>
	public JsonPointerException(string message)
		: base(message)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="JsonPointerException"/> class with a message and a cause.
	/// </summary>
	/// <param name="message">What is wrong.</param>
	/// <param name="innerException">The exception that caused this one.</param>
	public JsonPointerException(string message, Exception innerException)
		: base(message, innerException)
	{
	}

	/// <summary>
	/// Gets where in the pointer text a failure to parse is.
	/// </summary>
	/// <value>
	/// The zero-based position of the offending character, which for a bad escape is its <c>~</c>, or
	/// <see langword="null"/> when no single character is concerned or the failure is not one of parsing.
	/// </value>
	public int? Position { get; init; }
}
