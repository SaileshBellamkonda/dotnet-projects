// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Cisco IOS, IOS XE and IOS-based wireless controller driver.
/// </summary>
/// <remarks>
/// <para>
/// The platform is described by data (see the Cisco IOS platform description and the shared pieces of the Cisco family): user and privileged prompts, the terminal width and paging commands, <c>enable</c>
/// with its secret, <c>configure terminal</c> as one configuration mode, <c>write memory</c>, the rejections of a line, and the commands that
/// read the configuration. The class adds nothing to that description: it passes it to <see cref="DeviceDriver"/>.
/// </para>
/// <para>
/// Serves <c>cisco_ios</c>, <c>cisco_xe</c> and <c>cisco_ioswlc</c>, over SSH and Telnet. There is no commit model: configuration takes effect line by line.
/// </para>
/// </remarks>
internal sealed class CiscoIosDriver : DeviceDriver
{
	/// <summary>Initializes a new instance of the <see cref="CiscoIosDriver"/> class.</summary>
	public CiscoIosDriver()
		: base(CiscoIosPlatform.Descriptor)
	{
	}
}
