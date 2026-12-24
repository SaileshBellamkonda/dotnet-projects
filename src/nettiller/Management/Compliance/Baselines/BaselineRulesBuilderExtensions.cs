// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.NetTiller.Management.Compliance.Baselines;

/// <summary>
/// Extension methods on the NetTiller builder that add the shipped hardening rules.
/// </summary>
public static class BaselineRulesBuilderExtensions
{
	/// <summary>Adds the rule pack of this package, with hardening rules for Cisco IOS and IOS XE, Arista EOS and VyOS.</summary>
	/// <param name="builder">The NetTiller builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Another rule pack with the id of this one is registered.</exception>
	/// <remarks>The rules are the wording of this project and follow no published benchmark. A call that follows the first changes nothing.</remarks>
	public static INetTillerBuilder AddBaselineRules(this INetTillerBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		using MemoryStream pack = new(Encoding.UTF8.GetBytes(BaselinePack.Json), writable: false);
		return builder.AddComplianceRulePack(pack);
	}
}
