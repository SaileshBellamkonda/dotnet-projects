// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Frr;

/// <summary>
/// FRRouting driver for the <c>vtysh</c> shell of the FRR routing suite: a Cisco-like CLI whose lines take effect at once.
/// </summary>
/// <remarks>
/// <para>
/// The platform is described by data (see <see cref="FrrPlatform"/>): the <c>#</c> prompt, a setup that waits for the first prompt behind the login banner, the <c>configure terminal</c> mode, the
/// rejection texts, <c>write memory</c>, and the command that reads the configuration. The class adds nothing to that description: it passes it to <see cref="DeviceDriver"/>.
/// </para>
/// <para>
/// Serves <c>frr</c>, over SSH only. <c>vtysh</c> has no enable mode and no commit model.
/// </para>
/// </remarks>
internal sealed class FrrDriver : DeviceDriver
{
	/// <summary>Initializes a new instance of the <see cref="FrrDriver"/> class.</summary>
	public FrrDriver()
		: base(FrrPlatform.Descriptor)
	{
	}
}
