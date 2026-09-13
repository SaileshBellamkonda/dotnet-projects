// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Arista;

/// <summary>
/// Arista EOS driver.
/// </summary>
/// <remarks>
/// <para>
/// The platform is described by data (see the Arista EOS platform description and the pieces of a Cisco-style command line in <see cref="ClassicCliPieces"/>): the prompts, the width and paging commands with the messages they print, <c>enable</c> with its
/// secret, <c>configure terminal</c> or a named configuration session as the configuration mode, <c>copy running-config startup-config</c>, the rejections of a line, and the commands that read the configuration. The class adds nothing to that
/// description: it passes it to <see cref="DeviceDriver"/>.
/// </para>
/// <para>
/// Serves <c>arista_eos</c>, over SSH and Telnet. There is no commit model of the driver: a configuration session that a send leaves pending is not committed or aborted on the caller's behalf. A caller who wants
/// the lines applied puts a <c>commit</c> line (or <c>commit timer hh:mm:ss</c>) last in the lines, and one who wants them discarded an <c>abort</c> line; either ends the session, so nothing is left pending.
/// </para>
/// </remarks>
internal sealed class AristaDriver : DeviceDriver
{
	/// <summary>Initializes a new instance of the <see cref="AristaDriver"/> class.</summary>
	public AristaDriver()
		: base(AristaPlatform.Descriptor)
	{
	}
}
