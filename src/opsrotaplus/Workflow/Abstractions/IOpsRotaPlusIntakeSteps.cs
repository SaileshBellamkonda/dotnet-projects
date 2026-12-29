// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// The steps of the workflow that turns a delivery of a monitoring system into alerts.
/// </summary>
public interface IOpsRotaPlusIntakeSteps
{
	/// <summary>Reads a delivery in the format of its source and routes it.</summary>
	/// <param name="request">The delivery.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the alerts of the delivery.</returns>
	[Step(Name = "OpsRotaPlus/ParseAlert", Version = "V1", Label = "Read an alert delivery",
		Description = "Reads a delivery of a monitoring system and routes it to assignment groups.", ConnectionsMarked = true)]
	Task<ParseAlertResultV1> ParseAlertAsync(ParseAlertRequestV1 request, CancellationToken cancellationToken = default);

	/// <summary>Opens, updates or resolves the alerts of a delivery. Running it again changes nothing more.</summary>
	/// <param name="request">The alerts of the delivery.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns what changed.</returns>
	[Step(Name = "OpsRotaPlus/ApplyAlert", Version = "V1", Label = "Apply an alert delivery",
		Description = "Opens, updates or resolves the alerts of a delivery.", ConnectionsMarked = true)]
	Task<ApplyAlertResultV1> ApplyAlertAsync(ApplyAlertRequestV1 request, CancellationToken cancellationToken = default);

	/// <summary>Opens an alert for the people who operate the intake about a delivery that was not applied.</summary>
	/// <param name="request">The hook and the reason.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that completes when the failure is reported, or logged when no assignment group is configured for it.</returns>
	[Step(Name = "OpsRotaPlus/ReportIntakeFailure", Version = "V1", Label = "Report a delivery that was not applied",
		Description = "Opens an alert about a delivery that was not applied.", ConnectionsMarked = true)]
	Task ReportIntakeFailureAsync(ReportIntakeFailureRequestV1 request, CancellationToken cancellationToken = default);
}
