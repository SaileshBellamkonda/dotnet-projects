// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf.Workflow;

/// <summary>
/// A configuration datastore of RFC 6241, as a step names it.
/// </summary>
public enum NetConfStepDatastore
{
	/// <summary>The configuration that the device runs.</summary>
	Running = 0,

	/// <summary>The configuration that is edited before it is committed (the <c>:candidate</c> capability).</summary>
	Candidate = 1,

	/// <summary>The configuration that the device loads when it starts (the <c>:startup</c> capability).</summary>
	Startup = 2,
}
