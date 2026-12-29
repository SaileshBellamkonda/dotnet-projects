// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Lumeo;

using Microsoft.AspNetCore.Components;

namespace GoldBull.Workflow.Ui.Components;

/// <summary>
/// The words the schedule screens share.
/// </summary>
internal static class ScheduleText
{
	/// <summary>What a screen says on a hub that offers no schedules.</summary>
	public const string FEATURE_OFF = "This task hub does not offer schedules.";

	/// <summary>Says when a schedule runs.</summary>
	/// <param name="definition">The definition of the schedule.</param>
	/// <returns>The cron expression with its time zone, or the interval.</returns>
	public static string Timing(WorkflowScheduleDefinitionModel definition)
		=> definition.Cron is { } cron
			? $"Cron {cron} ({definition.TimeZoneId})"
			: string.Create(CultureInfo.InvariantCulture, $"Every {definition.Interval}");

	/// <summary>Shows whether a schedule is paused, in an icon and words so that it does not rest on colour.</summary>
	/// <param name="paused">Whether the schedule is paused.</param>
	/// <returns>The fragment.</returns>
	public static RenderFragment State(bool paused) => builder =>
	{
		builder.OpenElement(0, "span");
		builder.AddAttribute(1, "class", "wf-lock");
		builder.OpenComponent<Icon>(2);
		builder.AddComponentParameter(3, nameof(Icon.Svg), UiIcons.Find(paused ? UiIcons.PAUSED : UiIcons.ACTIVE));
		builder.AddComponentParameter(4, nameof(Icon.Size), Lumeo.Size.Sm);
		builder.CloseComponent();
		builder.AddContent(5, paused ? "Paused" : "Active");
		builder.CloseElement();
	};
}
