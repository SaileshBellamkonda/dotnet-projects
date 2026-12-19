// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the operation runner is experimental; NetTiller.Core implements it

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>What the runner checks before anything is claimed or connected.</summary>
internal sealed partial class DeviceOperationRunner
{
	/// <summary>The beginning of the message for a spec that breaks a rule.</summary>
	internal const string INVALID_SPEC_MESSAGE = "The operation spec is not valid: ";

	private static void Validate(DeviceOperationSpec spec)
	{
		IReadOnlyList<string> problems = spec.Validate();
		if (problems.Count > 0)
		{
			throw new ArgumentException(INVALID_SPEC_MESSAGE + string.Join(" ", problems), nameof(spec));
		}
	}

	// The command policies and the approval path are asked now. The write gate is asked when the pipeline admits the operation, before the first approval hook, once, with every intent. A dry run is judged too, as that of a configuration send is.
	private async ValueTask GovernAsync(DeviceOperationContext context, DeviceOperationSpec spec)
	{
		// The policies judge what is written; an operation that writes nothing is judged on its summary.
		string[] texts = spec.Writes.Count > 0 ? [.. spec.Writes.Select(static intent => intent.Text)] : [spec.Summary!];
		DeviceUnsupportedException? denial = CommandPolicyEnforcer.Check(_commandPolicies, context, texts) ?? CommandPolicyEnforcer.CheckApprovalPath(context, _approvalAvailable);
		if (denial is not null)
		{
			if (_audit is not null)
			{
				await _audit.RecordDeniedAsync(context).ConfigureAwait(false);
			}

			throw denial;
		}

		if (_writeGate is { } gate && spec.Writes.Count > 0)
		{
			GatedWrite[] writes = [.. spec.Writes.Select(static intent => new GatedWrite { Kind = intent.Kind, Text = intent.Text, Commit = intent.Commit })];
			context.RequireAdmission(token => SessionWriteGates.AdmitAsync(context, gate, writes, token));
		}
	}
}
