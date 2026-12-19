// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// The COM and SAP GUI error codes that the library reacts to.
/// </summary>
/// <remarks>
/// <para>
/// SAP GUI scripting errors arrive as a <see cref="COMException"/> whose <see cref="Exception.HResult"/> is the SAP error code itself (for example 619 when an ID is not
/// found), not a <c>DISP_E_EXCEPTION</c> HRESULT.
/// </para>
/// </remarks>
internal static class ComHResults
{
	/// <summary>The callee rejected the call (<c>RPC_E_CALL_REJECTED</c>).</summary>
	internal const int RPC_E_CALL_REJECTED = unchecked((int)0x80010001);

	/// <summary>The callee is busy and asks the caller to retry (<c>RPC_E_SERVERCALL_RETRYLATER</c>).</summary>
	internal const int RPC_E_SERVERCALL_RETRYLATER = unchecked((int)0x8001010A);

	/// <summary>SAP GUI error: scripting is disabled by the SAP server.</summary>
	internal const int SAP_SCRIPTING_DISABLED_BY_SERVER = 624;

	/// <summary>SAP GUI error: no component has the ID that was passed to <c>FindById</c>.</summary>
	internal const int SAP_ID_NOT_FOUND = 619;

	/// <summary>SAP GUI error: no component has the name that was passed to <c>FindByName</c> or <c>FindByLabel</c>.</summary>
	internal const int SAP_NAME_NOT_FOUND = 620;

	/// <summary>SAP GUI error: the method got an invalid argument, such as a row behind the last row of a table control.</summary>
	internal const int SAP_INVALID_ARGUMENT = 613;

	/// <summary>
	/// Determines whether an HRESULT means that the callee is busy and the call may be retried.
	/// </summary>
	/// <param name="hresult">The HRESULT to test.</param>
	/// <returns><see langword="true"/> for <c>RPC_E_CALL_REJECTED</c> and <c>RPC_E_SERVERCALL_RETRYLATER</c>; otherwise, <see langword="false"/>.</returns>
	internal static bool IsCallRejected(int hresult) => hresult is RPC_E_CALL_REJECTED or RPC_E_SERVERCALL_RETRYLATER;

	/// <summary>
	/// Determines whether a failed call failed because SAP GUI found no such component.
	/// </summary>
	/// <param name="exception">The exception raised by the dispatcher.</param>
	/// <returns><see langword="true"/> when SAP GUI reported error 619 or 620; otherwise, <see langword="false"/>.</returns>
	internal static bool IsComponentNotFound(SapGuiException exception) => exception.InnerException is COMException { HResult: SAP_ID_NOT_FOUND or SAP_NAME_NOT_FOUND };

	/// <summary>
	/// Determines whether a failed call failed because SAP GUI rejected an argument.
	/// </summary>
	/// <param name="exception">The exception raised by the dispatcher.</param>
	/// <returns><see langword="true"/> when SAP GUI reported error 613; otherwise, <see langword="false"/>.</returns>
	internal static bool IsInvalidArgument(SapGuiException exception) => exception.InnerException is COMException { HResult: SAP_INVALID_ARGUMENT };
}
