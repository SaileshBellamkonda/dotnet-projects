// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Cisco NX-OS driver.
/// </summary>
/// <remarks>
/// <para>
/// The platform is described by data (see the Cisco NX-OS platform description and the shared pieces of the Cisco family): the prompts, the terminal width and paging commands, <c>enable</c> with its secret,
/// <c>configure terminal</c> as one configuration mode, <c>copy running-config startup-config</c>, the rejections of a line, the line endings of the terminal, and the commands that read the configuration. The class adds nothing to that
/// description: it passes it to <see cref="DeviceDriver"/>.
/// </para>
/// <para>
/// Serves <c>cisco_nxos</c>, over SSH and Telnet. There is no commit model: configuration takes effect line by line.
/// </para>
/// </remarks>
internal sealed class CiscoNxosDriver : DeviceDriver
{
	/// <summary>Initializes a new instance of the <see cref="CiscoNxosDriver"/> class.</summary>
	public CiscoNxosDriver()
		: base(CiscoNxosPlatform.Descriptor)
	{
	}
}
