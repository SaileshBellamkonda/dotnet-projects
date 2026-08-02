// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.JmesPath;

/// <summary>
/// The exception thrown when a JMESPath expression cannot be parsed or evaluated.
/// </summary>
public sealed class JmesPathException : Exception
{
	/// <summary>
	/// Initializes a new instance of the <see cref="JmesPathException"/> class.
	/// </summary>
	public JmesPathException()
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="JmesPathException"/> class with a message.
	/// </summary>
	/// <param name="message">What is wrong.</param>
	public JmesPathException(string message)
		: base(message)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="JmesPathException"/> class with a message and a cause.
	/// </summary>
	/// <param name="message">What is wrong.</param>
	/// <param name="innerException">The exception that caused this one.</param>
	public JmesPathException(string message, Exception innerException)
		: base(message, innerException)
	{
	}

	/// <summary>
	/// Gets why the expression failed.
	/// </summary>
	/// <value>The kind of failure.</value>
	public JmesPathErrorType ErrorType { get; init; }

	/// <summary>
	/// Gets where in the expression a failure to parse is.
	/// </summary>
	/// <value>The zero-based character position, or <see langword="null"/> when it is not known.</value>
	public int? Position { get; init; }
}
