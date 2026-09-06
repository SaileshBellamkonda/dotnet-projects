// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <content>The audit of a request that a command policy refused, which is refused before the pipeline and so never meets the audit filter.</content>
internal sealed partial class NetTillerClient
{
	/// <summary>Ends a call that a command policy refused: writes its <see cref="AuditOutcome.Denied"/> event, then fails with the refusal.</summary>
	/// <typeparam name="T">The result that the call would have returned.</typeparam>
	/// <param name="context">The context of the call, on which the policy noted the reason code of its refusal.</param>
	/// <param name="denial">The refusal, which the caller gets unchanged.</param>
	/// <returns>A task that never returns a result: it faults with <paramref name="denial"/> once the event has been written. A client with no audit sink writes nothing, and the task faults at once.</returns>
	/// <remarks>
	/// The event is written by the audit filter of the client, through the path that skips the pipeline, so it carries the numbering, the actor and the failure mode of the domain like every other event. A sink that fails never
	/// changes the refusal: the audit filter logs the failure and drops the event, in either mode.
	/// </remarks>
	private async Task<T> RefuseAsync<T>(DeviceOperationContext context, DeviceUnsupportedException denial)
	{
		if (_audit is not null)
		{
			await _audit.RecordDeniedAsync(context).ConfigureAwait(false);
		}

		throw denial;
	}
}
