// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Testing.Internal;

/// <summary>
/// One member access on a control, in the session and window through which it was found.
/// </summary>
/// <param name="Session">The session.</param>
/// <param name="Screen">The window that holds the control.</param>
/// <param name="FullId">The component ID with its window, for example <c>wnd[0]/usr/btnGO</c>.</param>
/// <param name="Member">The member name.</param>
/// <param name="Args">The arguments.</param>
internal sealed record MockElementCall(MockSession Session, SapGuiMockScreen Screen, string FullId, string Member, object?[] Args)
{
	internal string TextArgument(int index) => MockComObject.Text(Args[index]);

	internal int NumberArgument(int index) => MockComObject.Number(Args[index]);

	internal void RoundTrip(SapGuiMockAction action, bool hasDefault = false) => Session.Perform(action, Screen, hasDefault);

	internal void Input(string value) => Session.Record(SapGuiMockAction.Input(FullId, value));

	internal SapGuiException Unsupported() => new($"The SAP GUI mock does not have '{Member}' on '{FullId}'.") { MemberName = Member };

	// SAP GUI answers an index or a name that does not exist with error 613.
	[System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "CA2201:Do not raise reserved exception types", Justification = "The library recognizes error 613 by this inner exception.")]
	internal SapGuiException InvalidArgument(string detail) =>
		new($"'{Member}' on '{FullId}': {detail}", new COMException(detail, 613)) { MemberName = Member };
}
