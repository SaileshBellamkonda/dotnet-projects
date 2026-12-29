// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Xml.Linq;

using GoldBull.NetTiller.Core.Operations;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <content>The one-shot writes. Each has a session of its own, which the pool never sees, so no lock and no broken session can reach a later caller.</content>
internal sealed partial class NetConfClient
{
	// The bound of DeviceOperationSpec.PlannedText.
	private const int MAX_PLANNED_LENGTH = 4096;

	/// <inheritdoc/>
	public Task<NetConfResult> ApplyChangeAsync(DeviceTarget target, NetConfEditRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(target);
		ArgumentNullException.ThrowIfNull(request);
		NetConfEdit edit = NetConfEditBuilder.Prepare(request, Options.MaxMessageBytes);
		string? plan = request.DryRun ? Bounded(NetConfTransaction.Plan(request, Shown(edit, NetConfOperations.APPLY_CHANGE), confirmed: false)) : null;

		return WriteAsync(
			target,
			NetConfOperations.ApplyChange(request, edit, confirmTimeout: null, plan),
			(scope, session, token) => NetConfTransaction.RunAsync(session, request, edit, confirmed: null, scope.NoteWriteSent, scope.Logger, token),
			cancellationToken);
	}

	/// <summary>The body of an edit as a dry run shows it: through the redactor, or not at all.</summary>
	internal string Shown(NetConfEdit edit, string operation)
	{
		string body = string.Concat(edit.Elements.Select(static element => element.ToString(SaveOptions.DisableFormatting)));
		IPayloadRedactor redactor = services.GetServices<IPayloadRedactor>().FirstOrDefault(static candidate => candidate.Handles(NetConfOptions.PROTOCOL_KEY))
			?? (domain is null ? services.GetRequiredService<NameBasedPayloadRedactor>() : services.GetRequiredKeyedService<NameBasedPayloadRedactor>(domain));
		try
		{
			OperationPayload redacted = redactor.Redact(new(PayloadFormat.Xml, body), new(NetConfOptions.PROTOCOL_KEY, operation, IsRequest: true));
			return redacted.IsWithheld ? "(body withheld)" : redacted.Content;
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			// The exception is dropped: its message can quote the body.
			return "(body withheld)";
		}
	}

	internal static string Bounded(string plan) => plan.Length > MAX_PLANNED_LENGTH ? plan[..MAX_PLANNED_LENGTH] : plan;

	private async Task<NetConfResult> WriteAsync(
		DeviceTarget target, DeviceOperationSpec spec, Func<DeviceOperationScope, NetConfSession, CancellationToken, Task<NetConfResult>> work, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(target);
		DeviceOperationOutcome<NetConfResult> outcome = await Runner.RunAsync(
			CreateEndpointRequest(target),
			spec,
			async (scope, token) =>
			{
				using NetConfTranscriptRecorder.Recording recording = NetConfTranscriptRecorder.Use(scope);
				return await work(scope, scope.Connection<NetConfConnection>().Session, token).ConfigureAwait(false);
			},
			cancellationToken).ConfigureAwait(false);

		return outcome.Executed ? outcome.Value! : new() { PlannedText = outcome.PlannedText };
	}
}
