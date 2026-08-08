// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Exceptions;

/// <summary>
/// The error raised when a waiting helper does not see its condition within the allowed time.
/// </summary>
/// <remarks>
/// <para>
/// Waits poll SAP GUI, for example until the session is no longer busy or a component appears, bounded by
/// <see cref="SapGuiScriptingOptions.DefaultTimeout"/> or a per-call timeout. The message names the awaited condition and never contains screen content.
/// </para>
/// </remarks>
public class SapGuiTimeoutException : SapGuiException
{
	/// <summary>Initializes a new instance of the <see cref="SapGuiTimeoutException"/> class.</summary>
	public SapGuiTimeoutException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SapGuiTimeoutException"/> class.</summary>
	/// <param name="message">The error message.</param>
	public SapGuiTimeoutException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SapGuiTimeoutException"/> class.</summary>
	/// <param name="message">The error message.</param>
	/// <param name="innerException">The underlying exception.</param>
	public SapGuiTimeoutException(string message, Exception innerException)
		: base(message, innerException)
	{
	}

	/// <summary>
	/// Gets a description of the condition that was awaited.
	/// </summary>
	/// <value>The condition, for example <c>session not busy</c>; empty when the exception was created without one.</value>
	public string Condition { get; init; } = string.Empty;

	/// <summary>
	/// Gets the time that was waited.
	/// </summary>
	/// <value>The timeout that elapsed; <see cref="TimeSpan.Zero"/> when the exception was created without one.</value>
	public TimeSpan Timeout { get; init; }
}
