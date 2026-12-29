// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>What an edit does with a node that names no operation of its own.</summary>
/// <remarks>Specification: RFC 6241 section 7.2.</remarks>
public enum NetConfDefaultOperation
{
	/// <summary>The node is merged with the configuration.</summary>
	Merge = 0,

	/// <summary>The configuration is replaced by the node.</summary>
	Replace = 1,

	/// <summary>The node changes nothing unless it names an operation.</summary>
	None = 2,
}
