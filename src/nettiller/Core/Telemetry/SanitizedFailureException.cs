// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// The stand-in <see cref="DeviceExceptionSanitizer.ForLog"/> returns for an exception that must not be printed as it is: its message is the one-line text of a <see cref="DeviceFailureDiagnostic"/>, and it keeps the
/// stack trace of the original, which names code and never data.
/// </summary>
[SuppressMessage("Design", "CA1064:Exceptions should be public", Justification = "The stand-in only ever travels to a logger; callers never catch or name it.")]
internal sealed class SanitizedFailureException : Exception
{
	private readonly string? _stackTrace;

	/// <summary>Initializes a new instance of the <see cref="SanitizedFailureException"/> class.</summary>
	public SanitizedFailureException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SanitizedFailureException"/> class.</summary>
	/// <param name="message">The message: the text of a <see cref="DeviceFailureDiagnostic"/>.</param>
	public SanitizedFailureException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SanitizedFailureException"/> class.</summary>
	/// <param name="message">The message: the text of a <see cref="DeviceFailureDiagnostic"/>.</param>
	/// <param name="innerException">The exception that caused this one. The sanitizer never sets it.</param>
	public SanitizedFailureException(string message, Exception innerException)
		: base(message, innerException)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SanitizedFailureException"/> class.</summary>
	/// <param name="message">The message: the text of a <see cref="DeviceFailureDiagnostic"/>.</param>
	/// <param name="stackTrace">The stack trace of the original exception, or <see langword="null"/> when it had none.</param>
	internal SanitizedFailureException(string message, string? stackTrace)
		: base(message)
	{
		_stackTrace = stackTrace;
	}

	/// <inheritdoc/>
	public override string? StackTrace => _stackTrace;
}
