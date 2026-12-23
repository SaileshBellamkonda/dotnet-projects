// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Patch;

/// <summary>
/// The exception thrown when a JSON Patch is not valid, cannot be applied or exceeds a limit.
/// </summary>
public sealed class JsonPatchException : Exception
{
	/// <summary>
	/// Initializes a new instance of the <see cref="JsonPatchException"/> class.
	/// </summary>
	public JsonPatchException()
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="JsonPatchException"/> class with a message.
	/// </summary>
	/// <param name="message">What is wrong.</param>
	public JsonPatchException(string message)
		: base(message)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="JsonPatchException"/> class with a message and a cause.
	/// </summary>
	/// <param name="message">What is wrong.</param>
	/// <param name="innerException">The exception that caused this one.</param>
	public JsonPatchException(string message, Exception innerException)
		: base(message, innerException)
	{
	}

	/// <summary>
	/// Gets which operation failed.
	/// </summary>
	/// <value>The zero-based position in the patch, or -1 when the failure is not tied to one operation.</value>
	public int OperationIndex { get; init; } = -1;

	/// <summary>
	/// Gets the path of the operation that failed.
	/// </summary>
	/// <value>The <c>path</c> member as written, or <see langword="null"/> when it is not known.</value>
	public string? Path { get; init; }
}
