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
}
