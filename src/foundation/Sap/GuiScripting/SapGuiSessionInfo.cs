// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting;

/// <summary>
/// A snapshot of the system, user, and screen information of an SAP GUI session.
/// </summary>
/// <remarks>
/// <para>
/// The values are read when <see cref="ISapGuiSession.Info"/> is accessed and are not updated afterwards, because transaction, program, and screen number change after every
/// server round-trip. Read the property again to observe the current state.
/// </para>
/// </remarks>
public sealed record SapGuiSessionInfo
{
	/// <summary>
	/// Gets the system ID of the connected SAP system.
	/// </summary>
	/// <value>The system ID, for example <c>PRD</c>; empty before logon.</value>
	public required string SystemName { get; init; }

	/// <summary>
	/// Gets the client the user is logged on to.
	/// </summary>
	/// <value>The client number, for example <c>100</c>; empty before logon.</value>
	public required string Client { get; init; }

	/// <summary>
	/// Gets the logon user name.
	/// </summary>
	/// <value>The user name; empty before logon.</value>
	public required string User { get; init; }

	/// <summary>
	/// Gets the logon language.
	/// </summary>
	/// <value>The language key, for example <c>EN</c>; empty before logon.</value>
	public required string Language { get; init; }

	/// <summary>
	/// Gets the code of the active transaction.
	/// </summary>
	/// <value>The transaction code, or an empty string when none is active.</value>
	public required string Transaction { get; init; }

	/// <summary>
	/// Gets the name of the active ABAP program.
	/// </summary>
	/// <value>The program name, or an empty string when none is active.</value>
	public required string Program { get; init; }

	/// <summary>
	/// Gets the number of the current dynpro screen.
	/// </summary>
	/// <value>The screen number.</value>
	public required int ScreenNumber { get; init; }

	/// <summary>
	/// Gets the number of the session within its connection.
	/// </summary>
	/// <value>The session number, starting at 1.</value>
	public required int SessionNumber { get; init; }
}
