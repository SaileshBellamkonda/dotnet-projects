// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Ui;

/// <summary>The names under which the OpsRotaPlus screens register with a shell.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repository's UPPER_SNAKE_CASE convention for const fields.")]
public static class OpsRotaPlusUiModule
{
	/// <summary>The id of the module.</summary>
	public const string ID = "opsrotaplus";

	/// <summary>The name of the downstream API of the screens.</summary>
	public const string API_NAME = "opsrotaplus";

	/// <summary>The id of the navigation group.</summary>
	public const string NAV_GROUP_ID = "opsrotaplus";

	/// <summary>The style sheet of the screens.</summary>
	public const string STYLE_SHEET = "_content/GoldBull.OpsRotaPlus.Ui/opsrotaplus-ui.css";

	/// <summary>The configuration section that says where the API is.</summary>
	public const string API_SECTION = "OpsRotaPlusApi";

	/// <summary>The address of the on-call screen.</summary>
	public const string ON_CALL_PATH = "opsrotaplus";

	/// <summary>The address of the schedule.</summary>
	public const string SCHEDULE_PATH = "opsrotaplus/schedule";

	/// <summary>The address of the escalation levels.</summary>
	public const string ESCALATION_LEVELS_PATH = "opsrotaplus/escalation-levels";

	/// <summary>The address of the SLA targets.</summary>
	public const string SLA_TARGETS_PATH = "opsrotaplus/sla-targets";

	/// <summary>The address of the automation rules.</summary>
	public const string AUTOMATION_RULES_PATH = "opsrotaplus/automation-rules";

	/// <summary>The address of the users and groups.</summary>
	public const string PEOPLE_PATH = "opsrotaplus/people";

	/// <summary>The address of the calendar feeds.</summary>
	public const string CALENDAR_FEEDS_PATH = "opsrotaplus/calendar-feeds";

	/// <summary>The address of the alert list; one alert is below it.</summary>
	public const string ALERTS_PATH = "opsrotaplus/alerts";
}
