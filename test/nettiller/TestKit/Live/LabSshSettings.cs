// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

namespace GoldBull.NetTiller.TestKit.Live;

/// <summary>
/// The SSH settings of a lab domain (host key policy and pins, jump host), kept next to the Core options of the domain they belong to.
/// </summary>
/// <remarks>
/// The Core options no longer carry SSH settings: they are options of the SSH package. The lab helpers still hand out <see cref="NetTillerOptions"/>, so the SSH
/// settings of such an options object live here, keyed by that object, and the <c>NetTillerWorkerHost</c> of the consuming project registers them with the SSH package of the domain.
/// </remarks>
internal static class LabSshSettings
{
	private static readonly ConditionalWeakTable<NetTillerOptions, SshOptions> _settings = [];

	/// <summary>Gets the SSH settings that belong to a set of Core options, creating the defaults on first use.</summary>
	/// <param name="options">The Core options of the domain.</param>
	/// <returns>The mutable SSH options of the domain.</returns>
	internal static SshOptions For(NetTillerOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);

		return _settings.GetValue(options, static _ => new SshOptions());
	}
}
