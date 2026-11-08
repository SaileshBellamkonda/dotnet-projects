// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.DTFx;

/// <summary>
/// The host options of the governed kernel-backed PortDown rows: the work-item lock timeout and the read timeouts of <see cref="KernelPortDownFixture"/> and a deny list on the <c>linux</c> platform that holds one entry.
/// </summary>
internal static class GovernedKernelOptions
{
	private static readonly TimeSpan _lockTimeout = TimeSpan.FromMinutes(10);

	private static readonly TimeSpan _readTimeout = TimeSpan.FromSeconds(30);

	/// <summary>Builds the options of a host whose <c>linux</c> deny list holds one entry.</summary>
	/// <param name="deniedEntry">The entry of the list.</param>
	/// <returns>The options.</returns>
	internal static DtfxHostOptions For(string deniedEntry) => new()
	{
		WorkItemLockTimeout = _lockTimeout,
		ConfigureCore = static (_, core) =>
		{
			core.ReadTimeout = _readTimeout;
			core.ConfigReadTimeout = _readTimeout;
		},
		ConfigureServices = services => services.AddNetTiller(configure: null).ConfigureDrivers(drivers => drivers.AddDangerousCommandLists("linux", new DangerousCommandList { Commands = [deniedEntry] })),
	};
}
