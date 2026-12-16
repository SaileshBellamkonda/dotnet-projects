// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>What one item of an events stream says.</summary>
public enum WorkflowLiveEventKind
{
	/// <summary>
	/// The reader has to read again: it may have missed any number of changes. Always the first item of a stream, and sent
	/// again whenever the server may have dropped a signal.
	/// </summary>
	Resync = 0,

	/// <summary>An instance changed; <see cref="WorkflowLiveEvent.InstanceId"/> says which.</summary>
	Change,
}
