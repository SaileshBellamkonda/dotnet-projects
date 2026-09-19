// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Vyos;

/// <summary>
/// VyOS driver: a router with a private candidate configuration that is committed explicitly.
/// </summary>
/// <remarks>
/// <para>
/// The platform is described by data (see <see cref="VyosPlatform"/>): the two-line configuration prompt, the session setup, the commit with a double-quoted comment, the silent <c>save</c>,
/// and the <c>exit discard</c> that answers a refusal to leave the configuration mode with uncommitted lines, and the command that
/// reads the configuration. The class adds nothing to that description: it passes it to <see cref="DeviceDriver"/>.
/// </para>
/// <para>
/// Serves <c>vyos</c>, <c>vyatta_vyos</c> and <c>brocade_vyos</c>, over SSH only. VyOS has no enable mode.
/// </para>
/// </remarks>
internal sealed class VyosDriver : DeviceDriver
{
	/// <summary>Initializes a new instance of the <see cref="VyosDriver"/> class.</summary>
	public VyosDriver()
		: base(VyosPlatform.Descriptor)
	{
	}
}
