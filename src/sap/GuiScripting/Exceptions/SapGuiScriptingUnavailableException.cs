// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Exceptions;

/// <summary>
/// The error raised when no scripting-enabled SAP GUI can be reached.
/// </summary>
/// <remarks>
/// <para>
/// Typical causes are that SAP Logon is not running, that scripting is disabled (the client option <c>Enable scripting</c>, or the server profile parameter
/// <c>sapgui/user_scripting</c>), or that the caller runs outside the interactive user's logon session, such as in a Windows service. The running object table is per logon session.
/// </para>
/// </remarks>
public class SapGuiScriptingUnavailableException : SapGuiException
{
	/// <summary>Initializes a new instance of the <see cref="SapGuiScriptingUnavailableException"/> class.</summary>
	public SapGuiScriptingUnavailableException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SapGuiScriptingUnavailableException"/> class.</summary>
	/// <param name="message">The error message.</param>
	public SapGuiScriptingUnavailableException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SapGuiScriptingUnavailableException"/> class.</summary>
	/// <param name="message">The error message.</param>
	/// <param name="innerException">The underlying exception.</param>
	public SapGuiScriptingUnavailableException(string message, Exception innerException)
		: base(message, innerException)
	{
	}
}
