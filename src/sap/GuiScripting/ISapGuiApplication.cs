// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting;

/// <summary>
/// The SAP GUI scripting application: the root of the connection and session hierarchy.
/// </summary>
/// <remarks>
/// <para>
/// The wrapper owns the COM objects behind it and releases them on <see cref="IDisposable.Dispose"/>. Connections and sessions that it hands out are released with it, so
/// disposing them earlier is optional and idempotent. The object is thread-affine; see <see cref="ISapGuiConnector.Connect"/>.
/// </para>
/// <para>
/// Each read of <see cref="Connections"/> returns wrappers for the connections that exist at that moment.
/// </para>
/// </remarks>
/// <seealso cref="ISapGuiConnection"/>
public interface ISapGuiApplication : IDisposable
{
	/// <summary>
	/// Gets the release of the attached SAP GUI.
	/// </summary>
	/// <value>The release, derived from the version that SAP GUI reports.</value>
	SapGuiVersion Version { get; }

	/// <summary>
	/// Gets the optional features that the attached release offers.
	/// </summary>
	/// <value>The capability set for <see cref="Version"/>.</value>
	ISapGuiCapabilities Capabilities { get; }

	/// <summary>
	/// Gets the open connections.
	/// </summary>
	/// <value>The connections in the order SAP GUI lists them; empty when none is open.</value>
	IReadOnlyList<ISapGuiConnection> Connections { get; }

	/// <summary>
	/// Gets the topmost session.
	/// </summary>
	/// <value>The session that has the focus, or <see langword="null"/> when no session is open.</value>
	ISapGuiSession? ActiveSession { get; }

	/// <summary>
	/// Finds the first session, across all connections, whose information satisfies a predicate.
	/// </summary>
	/// <param name="predicate">The test to apply to the <see cref="ISapGuiSession.Info"/> of each session.</param>
	/// <returns>The first matching session, or <see langword="null"/> when none matches. The caller may dispose it; otherwise it is released with the application.</returns>
	/// <remarks>
	/// <para>
	/// Sessions that fail the predicate are released before the search continues. A typical predicate selects a system and client, for example
	/// <c>info =&gt; info.SystemName == "PRD" &amp;&amp; info.Client == "100"</c>.
	/// </para>
	/// </remarks>
	ISapGuiSession? FindSession(Func<SapGuiSessionInfo, bool> predicate);

	/// <summary>
	/// Opens a connection to the SAP system that an SAP Logon entry describes.
	/// </summary>
	/// <param name="logonEntry">The text of the SAP Logon entry.</param>
	/// <returns>The new connection.</returns>
	/// <remarks>
	/// <para>
	/// The call waits until the connection is established. When SAP GUI cannot open it, the call raises a <see cref="SapGuiLogonException"/> that carries the connection error
	/// text. The library never launches <c>saplogon.exe</c>; SAP Logon must already be running.
	/// </para>
	/// </remarks>
	ISapGuiConnection OpenConnection(string logonEntry);

	/// <summary>
	/// Opens a connection to an SAP system that has no SAP Logon entry.
	/// </summary>
	/// <param name="connectionString">
	/// The SAP connection string, for example <c>/H/sap.example.com/S/3200</c> for the application server with instance number 00, or
	/// <c>/M/msg.example.com/S/3600/G/PUBLIC</c> for a logon group of a message server.
	/// </param>
	/// <returns>The new connection, at the logon screen.</returns>
	/// <remarks>
	/// <para>
	/// The call waits until the connection is established and does not add an entry to SAP Logon. When SAP GUI cannot open it, the call raises a
	/// <see cref="SapGuiLogonException"/> that carries the connection error text. SAP Logon must already be running.
	/// </para>
	/// </remarks>
	ISapGuiConnection OpenConnectionByConnectionString(string connectionString);

	/// <summary>
	/// Opens a connection through an SAP Logon entry and logs on.
	/// </summary>
	/// <param name="logonEntry">The text of the SAP Logon entry.</param>
	/// <param name="request">The credentials and options.</param>
	/// <returns>What happened. A logged-on session is released with the application; <see cref="ISapGuiSession.Logoff"/> ends it.</returns>
	/// <remarks>
	/// <para>
	/// The logon is done as <see cref="ISapGuiSession.Logon"/> describes, in a new connection, so each call can log on a different user. When SAP refuses the logon, the
	/// connection is closed again. A connection that cannot be opened raises a <see cref="SapGuiLogonException"/>.
	/// </para>
	/// </remarks>
	SapGuiLogonResult Logon(string logonEntry, SapGuiLogonRequest request);

	/// <summary>
	/// Opens a connection from an SAP connection string and logs on.
	/// </summary>
	/// <param name="connectionString">The SAP connection string; see <see cref="OpenConnectionByConnectionString"/>.</param>
	/// <param name="request">The credentials and options.</param>
	/// <returns>What happened. A logged-on session is released with the application; <see cref="ISapGuiSession.Logoff"/> ends it.</returns>
	/// <remarks>
	/// <para>
	/// The logon is done as <see cref="ISapGuiSession.Logon"/> describes, in a new connection, so each call can log on a different user. When SAP refuses the logon, the
	/// connection is closed again. A connection that cannot be opened raises a <see cref="SapGuiLogonException"/>.
	/// </para>
	/// </remarks>
	SapGuiLogonResult LogonByConnectionString(string connectionString, SapGuiLogonRequest request);

	/// <summary>
	/// Opens a connection through an SAP Logon entry that uses single sign-on, and waits for SAP to sign the user on.
	/// </summary>
	/// <param name="logonEntry">The text of the SAP Logon entry.</param>
	/// <param name="multipleLogon">How to answer the dialog that SAP shows when the user is already logged on.</param>
	/// <returns>What happened; <see cref="SapGuiLogonStatus.SingleSignOnNotPerformed"/> when SAP asks for credentials instead.</returns>
	/// <remarks>
	/// <para>
	/// Single sign-on (SNC or a logon ticket) is configured in SAP Logon and on the server; the library sends no credentials. A refused connection is closed again.
	/// </para>
	/// </remarks>
	SapGuiLogonResult LogonWithSingleSignOn(string logonEntry, SapGuiMultipleLogonAction multipleLogon = SapGuiMultipleLogonAction.Fail);

	/// <summary>
	/// Opens a connection from an SAP connection string that uses single sign-on, and waits for SAP to sign the user on.
	/// </summary>
	/// <param name="connectionString">The SAP connection string, with its SNC parameters.</param>
	/// <param name="multipleLogon">How to answer the dialog that SAP shows when the user is already logged on.</param>
	/// <returns>What happened; <see cref="SapGuiLogonStatus.SingleSignOnNotPerformed"/> when SAP asks for credentials instead.</returns>
	SapGuiLogonResult LogonWithSingleSignOnByConnectionString(string connectionString, SapGuiMultipleLogonAction multipleLogon = SapGuiMultipleLogonAction.Fail);
}
