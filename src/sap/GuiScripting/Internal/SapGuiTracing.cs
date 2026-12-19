// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// The spans of the library.
/// </summary>
internal static class SapGuiTracing
{
	internal const string CONNECT = "sap.gui.connect";
	internal const string LOGON = "sap.gui.logon";
	internal const string TRANSACTION = "sap.gui.transaction";
	internal const string END_TRANSACTION = "sap.gui.end_transaction";
	internal const string COMMAND = "sap.gui.command";
	internal const string CREATE_SESSION = "sap.gui.create_session";

	internal const string SYSTEM_TAG = "sap.system";
	internal const string CLIENT_TAG = "sap.client";
	internal const string TRANSACTION_TAG = "sap.transaction";
	internal const string LOGON_STATUS_TAG = "sap.logon.status";
	internal const string SINGLE_SIGN_ON_TAG = "sap.logon.single_sign_on";
	internal const string VERSION_TAG = "sap.gui.version";

	internal static ActivitySource Source { get; } = new(SapGuiDiagnostics.ActivitySourceName);

	// Used as an exception filter: it marks the span and returns true, so that the caller rethrows.
	internal static bool Fail(Activity? activity, Exception exception)
	{
		activity?.SetStatus(ActivityStatusCode.Error, exception.GetType().Name);
		activity?.SetTag("error.type", exception.GetType().FullName);
		return true;
	}

	// Only the transaction code of a command is reported; the rest of a command can carry data.
	internal static string? TransactionOf(string command)
	{
		string text = command.Trim();
		if (!text.StartsWith("/n", StringComparison.OrdinalIgnoreCase) && !text.StartsWith("/o", StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}

		string code = text[2..].Trim();
		int end = code.IndexOfAny([' ', ';', '=']);
		code = end < 0 ? code : code[..end];
		return code.Length == 0 ? null : code.ToUpperInvariant();
	}
}
