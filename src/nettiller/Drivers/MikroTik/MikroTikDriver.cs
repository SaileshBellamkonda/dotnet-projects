// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.MikroTik;

/// <summary>
/// MikroTik RouterOS 7 driver: a router with no enable mode, no configuration mode, no commit and nothing to save, whose commands take effect when Enter is pressed.
/// </summary>
/// <remarks>
/// <para>
/// The platform is described by data (see the RouterOS platform description): the one-line prompt with the identity of the router and the Safe Mode marker, the size of the terminal that the login name asks for, the
/// pager and the question of a missing argument that the session answers, and the command that reads the configuration (<c>/export</c>). The class adds what the description cannot say: because the description has no
/// configuration mode, it cannot scope a rejection pattern to a configuration line, so the driver supplies the pattern, as the FortiOS driver does.
/// </para>
/// <para>
/// Serves <c>mikrotik_routeros</c>, over SSH only; there is no alias. RouterOS reports no code for a rejected command: the reply is a plain line of text (<c>bad command name</c>,
/// <c>no such item</c>, <c>failure:</c>, <c>not enough permissions (9)</c>), which <see cref="DefaultErrorPattern"/> recognizes. Always use absolute paths in generated commands (<c>/interface disable ether1</c>). Changes apply at once, so a send that fails
/// part-way leaves the lines before the rejected one on the device.
/// </para>
/// </remarks>
internal sealed class MikroTikDriver : DeviceDriver
{
	/// <summary>Initializes a new instance of the <see cref="MikroTikDriver"/> class.</summary>
	public MikroTikDriver()
		: base(MikroTikPlatform.Descriptor)
	{
	}

	/// <inheritdoc/>
	/// <remarks>
	/// One of the texts that RouterOS 7.23.8 printed for a command it rejected, at the start of a line: <c>bad command name</c>, <c>bad parameter</c>, <c>no such item</c>, <c>expected end of command</c>,
	/// <c>Script Error:</c>, <c>failure:</c>, <c>input does not match any value of</c> or <c>invalid value for argument</c>; or <c>not enough permissions (9)</c>, which a recorded 7.26rc1 session printed for a write the account
	/// has no right to. The output of a command that worked never starts a line with one of them.
	/// </remarks>
	public override string DefaultErrorPattern => MikroTikPlatform.REJECTION_PATTERN;
}
