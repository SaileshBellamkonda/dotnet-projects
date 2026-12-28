// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf.DTFx;

/// <summary>
/// The <c>default-operation</c> of an edit (RFC 6241 section 7.2).
/// </summary>
public enum NetConfActivityDefaultOperation
{
	/// <summary>Merge the data into the datastore.</summary>
	Merge = 0,

	/// <summary>Replace the whole datastore with the data.</summary>
	Replace = 1,

	/// <summary>Change nothing but what carries an <c>operation</c> attribute.</summary>
	None = 2,
}
