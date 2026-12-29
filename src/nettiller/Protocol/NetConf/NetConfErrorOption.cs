// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>What a device does when a part of an edit fails.</summary>
/// <remarks>Specification: RFC 6241 sections 7.2 and 8.5.</remarks>
public enum NetConfErrorOption
{
	/// <summary>The edit stops at the first error. What was applied stays.</summary>
	StopOnError = 0,

	/// <summary>The edit goes on after an error. What was applied stays.</summary>
	ContinueOnError = 1,

	/// <summary>The target is restored. It needs the <c>:rollback-on-error</c> capability.</summary>
	RollbackOnError = 2,
}
