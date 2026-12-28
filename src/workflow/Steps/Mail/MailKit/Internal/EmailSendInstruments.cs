// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Mail.Internal;

/// <summary>The instruments that count the sends of one step version, under the names the <c>SmtpClient</c> sender uses.</summary>
internal sealed class EmailSendInstruments
{
	private readonly Meter _meter;

	/// <summary>Initializes a new instance of the <see cref="EmailSendInstruments"/> class.</summary>
	/// <param name="meterFactory">The factory of the host, or <see langword="null"/> for the meter of the workflow infrastructure.</param>
	/// <param name="version">The step version, which is the version of the meter.</param>
	public EmailSendInstruments(IMeterFactory? meterFactory, string version)
	{
		_meter = meterFactory?.Create(WorkflowInfrastructureMeter.Instance.Name, version) ?? WorkflowInfrastructureMeter.Instance;
		Runs = _meter.CreateCounter<long>("step.send_email.runs");
		Failures = _meter.CreateCounter<long>("step.send_email.failures");
		Active = _meter.CreateUpDownCounter<long>("step.send_email.active");
	}

	/// <summary>Gets the counter of the attempts, failed ones included.</summary>
	public Counter<long> Runs { get; }

	/// <summary>Gets the counter of the attempts that failed. A cancellation of the step is not one.</summary>
	public Counter<long> Failures { get; }

	/// <summary>Gets the counter of the sends in progress.</summary>
	public UpDownCounter<long> Active { get; }
}
