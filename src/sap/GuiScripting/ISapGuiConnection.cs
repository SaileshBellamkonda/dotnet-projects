// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting;

/// <summary>
/// A connection from SAP GUI to one SAP system.
/// </summary>
/// <remarks>
/// <para>
/// A connection groups the sessions (windows) that share one logon to a system. The wrapper releases the COM objects behind it on <see cref="IDisposable.Dispose"/>, and the
/// sessions it handed out with it.
/// </para>
/// </remarks>
/// <seealso cref="ISapGuiApplication.Connections"/>
public interface ISapGuiConnection : IDisposable
{
	/// <summary>
	/// Gets the description of the connection.
	/// </summary>
	/// <value>The SAP Logon entry text or connection description.</value>
	string Description { get; }

	/// <summary>
	/// Gets a value indicating whether the SAP server has disabled scripting for this connection.
	/// </summary>
	/// <value><see langword="true"/> when the server profile parameter <c>sapgui/user_scripting</c> prevents scripting; otherwise, <see langword="false"/>.</value>
	/// <remarks>
	/// Server-side disablement is reported per connection: reading <see cref="Sessions"/> of such a connection raises a <see cref="SapGuiScriptingUnavailableException"/>.
	/// </remarks>
	bool IsScriptingDisabledByServer { get; }

	/// <summary>
	/// Gets the sessions of the connection.
	/// </summary>
	/// <value>The sessions in the order SAP GUI lists them; empty when none is open.</value>
	IReadOnlyList<ISapGuiSession> Sessions { get; }

	/// <summary>
	/// Closes the connection and every session of it, which logs off.
	/// </summary>
	/// <remarks>
	/// <para>
	/// SAP GUI asks for no confirmation and unsaved data is lost. The connection and its sessions must not be used afterwards.
	/// </para>
	/// </remarks>
	void Close();
}
