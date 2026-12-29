// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf.DTFx;

/// <summary>
/// A data model that the device announced in a capability.
/// </summary>
/// <param name="Name">The name of the module.</param>
/// <param name="Namespace">The namespace of the module, or <see langword="null"/>.</param>
/// <param name="Revision">The revision of the module, or <see langword="null"/>.</param>
public sealed record NetConfActivityModuleV1(string Name, string? Namespace = null, string? Revision = null)
{
	/// <summary>
	/// Returns a description without the texts, which the device sent.
	/// </summary>
	/// <returns>The description.</returns>
	public override string ToString() => $"NetConfActivityModuleV1 {{ NameLength = {Name?.Length ?? 0} }}";
}
