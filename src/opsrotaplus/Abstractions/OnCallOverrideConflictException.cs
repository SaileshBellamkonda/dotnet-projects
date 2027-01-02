// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>The exception that is thrown when a new override does not fit the ones that are in force.</summary>
public sealed class OnCallOverrideConflictException : InvalidOperationException
{
	/// <summary>Initializes a new instance of the <see cref="OnCallOverrideConflictException"/> class for an overlap.</summary>
	public OnCallOverrideConflictException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="OnCallOverrideConflictException"/> class for an overlap.</summary>
	/// <param name="message">The message that describes the error.</param>
	public OnCallOverrideConflictException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="OnCallOverrideConflictException"/> class for an overlap.</summary>
	/// <param name="message">The message that describes the error.</param>
	/// <param name="innerException">The cause.</param>
	public OnCallOverrideConflictException(string message, Exception innerException)
		: base(message, innerException)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="OnCallOverrideConflictException"/> class.</summary>
	/// <param name="conflict">Why the override was refused.</param>
	/// <param name="message">The message that describes the error.</param>
	/// <param name="innerException">The cause, or <see langword="null"/>.</param>
	public OnCallOverrideConflictException(OnCallOverrideConflict conflict, string message, Exception? innerException = null)
		: base(message, innerException)
	{
		Conflict = conflict;
	}

	/// <summary>Gets why the override was refused.</summary>
	/// <value>The kind of conflict.</value>
	public OnCallOverrideConflict Conflict { get; }
}
