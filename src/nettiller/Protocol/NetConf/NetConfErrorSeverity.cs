// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>The severity of an <c>rpc-error</c>.</summary>
/// <remarks>Specification: RFC 6241 section 4.3.</remarks>
public enum NetConfErrorSeverity
{
	/// <summary>The operation failed. A severity that is missing or unknown is read as this one.</summary>
	Error = 0,

	/// <summary>The device carried the operation out and has a remark.</summary>
	Warning = 1,
}
