// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Templates;

/// <summary>
/// The check that the verb that adds the default templates serves every platform that the vendor projects ship.
/// </summary>
internal static class DefaultTemplatesServing
{
	/// <summary>Finds the platforms that vendors ship and that no pack added by a verb serves.</summary>
	/// <param name="vendors">The folders of the vendor projects; a platform that a file lists and marks <c>no-templates</c> is not shipped.</param>
	/// <param name="verb">The verb, applied to a templates scope that collects the packs.</param>
	/// <returns>One message for each shipped platform that no added pack serves.</returns>
	internal static string[] Unserved(IReadOnlyList<VendorTemplates> vendors, Func<ITemplatesBuilder, ITemplatesBuilder> verb)
	{
		ArgumentNullException.ThrowIfNull(vendors);
		ArgumentNullException.ThrowIfNull(verb);

		CollectingTemplatesBuilder builder = new();
		_ = verb(builder);
		HashSet<string> served = [.. builder.Packs.SelectMany(static pack => pack.Platforms)];
		return
		[
			.. vendors.SelectMany(vendor => vendor.Platforms
				.Where(platform => !platform.NoTemplates && !served.Contains(platform.Name))
				.Select(platform => "vendor " + vendor.Name + " ships platform '" + platform.Name + "', which no pack added by the verb serves")),
		];
	}
}
