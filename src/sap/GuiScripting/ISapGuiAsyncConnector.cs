// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting;

/// <summary>
/// Opens <see cref="ISapGuiAsyncSession"/> instances, so that asynchronous code needs no dispatcher of its own.
/// </summary>
/// <remarks>
/// <para>
/// Registered by <see cref="SapGuiScriptingServiceCollectionExtensions.AddSapGuiScripting"/>. It uses <see cref="ISapGuiConnector"/> and <see cref="ISapGuiStaDispatcher"/>.
/// </para>
/// </remarks>
public interface ISapGuiAsyncConnector
{
	/// <summary>
	/// Attaches to a session that is already open.
	/// </summary>
	/// <param name="predicate">Which session to take, or <see langword="null"/> for the active one.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the session, or <see langword="null"/> when there is none.</returns>
	Task<ISapGuiAsyncSession?> AttachAsync(Func<SapGuiSessionInfo, bool>? predicate = null, CancellationToken cancellationToken = default);

	/// <summary>
	/// Opens a connection through an SAP Logon entry and logs on, as <see cref="ISapGuiApplication.Logon"/> does.
	/// </summary>
	/// <param name="logonEntry">The text of the SAP Logon entry.</param>
	/// <param name="request">The credentials and options.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns what happened.</returns>
	Task<SapGuiAsyncLogonResult> LogonAsync(string logonEntry, SapGuiLogonRequest request, CancellationToken cancellationToken = default);

	/// <summary>
	/// Opens a connection from an SAP connection string and logs on.
	/// </summary>
	/// <param name="connectionString">The SAP connection string.</param>
	/// <param name="request">The credentials and options.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns what happened.</returns>
	Task<SapGuiAsyncLogonResult> LogonByConnectionStringAsync(string connectionString, SapGuiLogonRequest request, CancellationToken cancellationToken = default);

	/// <summary>
	/// Opens a connection through an SAP Logon entry that uses single sign-on.
	/// </summary>
	/// <param name="logonEntry">The text of the SAP Logon entry.</param>
	/// <param name="multipleLogon">How to answer the multiple-logon dialog.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns what happened.</returns>
	Task<SapGuiAsyncLogonResult> LogonWithSingleSignOnAsync(string logonEntry, SapGuiMultipleLogonAction multipleLogon = SapGuiMultipleLogonAction.Fail, CancellationToken cancellationToken = default);

	/// <summary>
	/// Opens a connection from an SAP connection string that uses single sign-on.
	/// </summary>
	/// <param name="connectionString">The SAP connection string, with its SNC parameters.</param>
	/// <param name="multipleLogon">How to answer the multiple-logon dialog.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns what happened.</returns>
	Task<SapGuiAsyncLogonResult> LogonWithSingleSignOnByConnectionStringAsync(string connectionString, SapGuiMultipleLogonAction multipleLogon = SapGuiMultipleLogonAction.Fail, CancellationToken cancellationToken = default);
}
