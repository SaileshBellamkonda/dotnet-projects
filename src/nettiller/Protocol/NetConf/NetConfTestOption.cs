// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>Whether a device validates an edit before it applies it.</summary>
/// <remarks>Specification: RFC 6241 sections 7.2 and 8.6.</remarks>
public enum NetConfTestOption
{
	/// <summary>The edit is validated and, without errors, applied.</summary>
	TestThenSet = 0,

	/// <summary>The edit is applied without a validation first.</summary>
	Set = 1,

	/// <summary>The edit is validated only and changes nothing.</summary>
	TestOnly = 2,
}
