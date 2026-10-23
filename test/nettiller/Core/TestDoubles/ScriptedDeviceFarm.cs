// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Creates scripted devices on demand for a <see cref="FakeDeviceSessionFactory"/> and remembers them, so a test can
/// address a device by name and inspect what happened on it afterwards.
/// </summary>
/// <remarks>
/// Each connection to <c>cisco_ios</c> gets a new <see cref="CiscoIosScript"/> (unprivileged unless configured), each
/// connection to <c>frr</c> a new <see cref="FrrScript"/>, each connection to <c>vyos</c> or one of its aliases a new <see cref="VyosScript"/>, and every other connection a new <see cref="LinuxShellScript"/>. The scripts are recorded in connection order.
/// </remarks>
internal sealed class ScriptedDeviceFarm
{
	private readonly ManualTimeProvider _time;

	private readonly List<CiscoIosScript> _ciscoDevices = [];

	private readonly List<FrrScript> _frrDevices = [];

	private readonly List<VyosScript> _vyosDevices = [];

	private readonly List<LinuxShellScript> _linuxDevices = [];

	/// <summary>Initializes a new instance of the <see cref="ScriptedDeviceFarm"/> class.</summary>
	/// <param name="time">The fake clock shared with the client.</param>
	public ScriptedDeviceFarm(ManualTimeProvider time)
	{
		ArgumentNullException.ThrowIfNull(time);

		_time = time;
		Factory = new FakeDeviceSessionFactory(Create);
	}

	/// <summary>Gets the session factory that connects to the scripted devices.</summary>
	public FakeDeviceSessionFactory Factory { get; }

	/// <summary>Gets or sets whether new Cisco devices log in in privileged mode.</summary>
	public bool CiscoStartsPrivileged { get; set; }

	/// <summary>Gets or sets a hook that customizes every new Cisco device before its transport is attached.</summary>
	public Action<CiscoIosScript>? ConfigureCisco { get; set; }

	/// <summary>Gets or sets a hook that customizes every new FRR device before its transport is attached.</summary>
	public Action<FrrScript>? ConfigureFrr { get; set; }

	/// <summary>Gets or sets a hook that customizes every new VyOS device before its transport is attached.</summary>
	public Action<VyosScript>? ConfigureVyos { get; set; }

	/// <summary>Gets or sets a hook that customizes every new Linux device before its transport is attached.</summary>
	public Action<LinuxShellScript>? ConfigureLinux { get; set; }

	/// <summary>Gets the Cisco devices created so far.</summary>
	public IReadOnlyList<CiscoIosScript> CiscoDevices => _ciscoDevices;

	/// <summary>Gets the FRR devices created so far.</summary>
	public IReadOnlyList<FrrScript> FrrDevices => _frrDevices;

	/// <summary>Gets the VyOS devices created so far.</summary>
	public IReadOnlyList<VyosScript> VyosDevices => _vyosDevices;

	/// <summary>Gets the Linux devices created so far.</summary>
	public IReadOnlyList<LinuxShellScript> LinuxDevices => _linuxDevices;

	private ScriptedDeviceTransport Create(DeviceConnectionOptions options)
	{
		if (options.DeviceType.StartsWith("cisco_ios", StringComparison.OrdinalIgnoreCase) || options.DeviceType.EndsWith("_ios", StringComparison.OrdinalIgnoreCase))
		{
			CiscoIosScript cisco = new("router", startPrivileged: CiscoStartsPrivileged);
			ConfigureCisco?.Invoke(cisco);
			_ciscoDevices.Add(cisco);
			return cisco.Attach(_time);
		}

		if (string.Equals(options.DeviceType, "frr", StringComparison.OrdinalIgnoreCase))
		{
			FrrScript frr = new();
			ConfigureFrr?.Invoke(frr);
			_frrDevices.Add(frr);
			return frr.Attach(_time);
		}

		if (string.Equals(options.DeviceType, "vyos", StringComparison.OrdinalIgnoreCase) || string.Equals(options.DeviceType, "vyatta_vyos", StringComparison.OrdinalIgnoreCase) || string.Equals(options.DeviceType, "brocade_vyos", StringComparison.OrdinalIgnoreCase))
		{
			VyosScript vyos = new();
			ConfigureVyos?.Invoke(vyos);
			_vyosDevices.Add(vyos);
			return vyos.Attach(_time);
		}

		LinuxShellScript linux = new();
		ConfigureLinux?.Invoke(linux);
		_linuxDevices.Add(linux);
		return linux.Attach(_time);
	}
}
