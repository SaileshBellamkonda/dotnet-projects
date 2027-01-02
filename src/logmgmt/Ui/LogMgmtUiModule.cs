// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Ui;

/// <summary>The names under which the log screens are known to a host.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
public static class LogMgmtUiModule
{
	/// <summary>The identifier of the module, which its permission provider repeats.</summary>
	public const string ID = "logmgmt";

	/// <summary>The name of the log API as a downstream API of the user interface.</summary>
	public const string API_NAME = "logmgmt";

	/// <summary>The navigation group of the screens.</summary>
	public const string NAV_GROUP_ID = "logmgmt";

	/// <summary>The style sheet of the screens; a host with a document of its own links it.</summary>
	public const string STYLE_SHEET = "_content/GoldBull.LogMgmt.Ui/logmgmt-ui.css";
}
