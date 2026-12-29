// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.NetTiller.Management.Compliance.Baselines;

/// <summary>
/// Every rule pack that the package ships, loaded by the loader itself, so that a pack is tested even when nothing registers it.
/// </summary>
internal static class ShippedPacks
{
	public static IReadOnlyList<ComplianceRulePack> Load()
	{
		using MemoryStream stream = new(Encoding.UTF8.GetBytes(BaselinePack.Json), writable: false);
		return [ComplianceRulePackLoader.Load(stream)];
	}
}
