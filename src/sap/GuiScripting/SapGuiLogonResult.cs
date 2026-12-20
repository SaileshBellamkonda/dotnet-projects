// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting;

/// <summary>
/// The result of a logon, which tells the caller what to do next.
/// </summary>
/// <remarks>
/// <para>
/// A logon that SAP refuses is a result, not an exception. Call <see cref="EnsureLoggedOn"/> where any refusal is an error. The result never contains a password.
/// </para>
/// </remarks>
public sealed class SapGuiLogonResult
{
	/// <summary>
	/// Gets the outcome of the logon.
	/// </summary>
	/// <value>The status.</value>
	public required SapGuiLogonStatus Status { get; init; }

	/// <summary>
	/// Gets the text that SAP showed about the logon.
	/// </summary>
	/// <value>The status bar or popup text in the logon language; empty when SAP showed none.</value>
	public string Message { get; init; } = string.Empty;

	/// <summary>
	/// Gets the status bar message after the logon.
	/// </summary>
	/// <value>The snapshot, or <see langword="null"/> when the status bar was not read.</value>
	public SapGuiStatusMessage? StatusMessage { get; init; }

	/// <summary>
	/// Gets whether the password was changed during the logon.
	/// </summary>
	/// <value><see langword="true"/> when SAP accepted <see cref="SapGuiLogonRequest.NewPassword"/>; the old password no longer works.</value>
	public bool PasswordChanged { get; init; }

	/// <summary>
	/// Gets the logged-on session.
	/// </summary>
	/// <value>The session when <see cref="Succeeded"/> is <see langword="true"/>; otherwise, <see langword="null"/>.</value>
	public ISapGuiSession? Session { get; init; }

	/// <summary>
	/// Gets what the screen showed when the logon was refused.
	/// </summary>
	/// <value>The capture, or <see langword="null"/> when the logon succeeded or <see cref="SapGuiScriptingOptions.FailureCapture"/> is not enabled.</value>
	public SapGuiScreenCapture? ScreenCapture { get; internal set; }

	/// <summary>
	/// Gets whether the user is logged on.
	/// </summary>
	/// <value><see langword="true"/> for <see cref="SapGuiLogonStatus.LoggedOn"/> and <see cref="SapGuiLogonStatus.LoggedOnPasswordNotChanged"/>.</value>
	[MemberNotNullWhen(true, nameof(Session))]
	public bool Succeeded => Status is SapGuiLogonStatus.LoggedOn or SapGuiLogonStatus.LoggedOnPasswordNotChanged;

	/// <summary>
	/// Gets the logged-on session, or raises an exception when the logon failed.
	/// </summary>
	/// <returns>The session.</returns>
	/// <exception cref="SapGuiLogonException">The logon failed; <see cref="SapGuiLogonException.Status"/> tells why.</exception>
	public ISapGuiSession EnsureLoggedOn() =>
		Succeeded && Session is not null
			? Session
			: throw new SapGuiLogonException($"Logon failed ({Status}). {Message}".TrimEnd()) { Status = Status, StatusMessage = StatusMessage, ScreenCapture = ScreenCapture };
}
