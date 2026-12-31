// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Export;

/// <summary>A batch that a receiver did not accept. Its message holds no header value and nothing the receiver sent.</summary>
public sealed class LogExportException : Exception
{
	/// <summary>Initializes the exception.</summary>
	public LogExportException()
	{
	}

	/// <summary>Initializes the exception with a message.</summary>
	/// <param name="message">Why the batch failed.</param>
	public LogExportException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes the exception with a message and its cause.</summary>
	/// <param name="message">Why the batch failed.</param>
	/// <param name="innerException">The cause.</param>
	public LogExportException(string message, Exception innerException)
		: base(message, innerException)
	{
	}
}
