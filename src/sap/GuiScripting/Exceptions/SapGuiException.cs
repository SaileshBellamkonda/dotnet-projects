// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Exceptions;

/// <summary>
/// The base type of every error that the SAP GUI scripting library raises.
/// </summary>
/// <remarks>
/// <para>
/// Catching this type handles every failure that the library itself reports, including a late-bound COM call that fails. The derived types separate an unsupported SAP GUI
/// release (<see cref="UnsupportedSapGuiVersionException"/>), missing scripting (<see cref="SapGuiScriptingUnavailableException"/>), component lookups
/// (<see cref="SapGuiComponentNotFoundException"/>, <see cref="SapGuiComponentTypeMismatchException"/>), waits (<see cref="SapGuiTimeoutException"/>), status bar errors
/// (<see cref="SapGuiStatusMessageException"/>), and logon failures (<see cref="SapGuiLogonException"/>).
/// </para>
/// <para>
/// Messages name a category, a component ID, or a COM member; they never contain field values or logon data. A <see cref="System.Runtime.InteropServices.COMException"/> that
/// caused the failure is available as <see cref="Exception.InnerException"/>.
/// </para>
/// </remarks>
public class SapGuiException : InvalidOperationException
{
	/// <summary>Initializes a new instance of the <see cref="SapGuiException"/> class.</summary>
	public SapGuiException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SapGuiException"/> class.</summary>
	/// <param name="message">The error message.</param>
	public SapGuiException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SapGuiException"/> class.</summary>
	/// <param name="message">The error message.</param>
	/// <param name="innerException">The underlying exception.</param>
	public SapGuiException(string message, Exception innerException)
		: base(message, innerException)
	{
	}

	/// <summary>
	/// Gets the name of the COM member whose call failed.
	/// </summary>
	/// <value>The member name, or <see langword="null"/> when the failure is not tied to a COM member.</value>
	public string? MemberName { get; init; }

	/// <summary>
	/// Gets what the screen showed when the failure happened.
	/// </summary>
	/// <value>The capture, or <see langword="null"/> when <see cref="SapGuiScriptingOptions.FailureCapture"/> is not enabled or the failure is not tied to a session.</value>
	public SapGuiScreenCapture? ScreenCapture { get; internal set; }
}
