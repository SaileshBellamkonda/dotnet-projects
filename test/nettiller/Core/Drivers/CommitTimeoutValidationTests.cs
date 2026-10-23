// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests that a negative commit wait is refused where it is given, before the commit line is written: afterwards it would fail the reply read as an
/// unclassified error instead of an unknown commit outcome, and a caller could retry a commit that may have happened.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CommitTimeoutValidationTests
{
	private static readonly TimeSpan _negative = TimeSpan.FromSeconds(-1);

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	#region Commit options

	/// <summary>
	/// Verifies that a commit through the session with a negative wait fails before anything is written, on the platforms that build their commit
	/// options from it (IOS-XR, Junos, PAN-OS); the exception names the argument of the session (<c>commitTimeout</c>), as on the drivers that pass the wait on
	/// directly, and not the property of the options that the platform builds from it.
	/// </summary>
	[Fact]
	public async Task CommitAsync_OnPlatformsWithCommitOptions_WithANegativeWait_ThrowsBeforeWriting()
	{
		// Arrange
		XrScript xr = new();
		JunosScript junos = new();
		PanosScript panos = new();
		ScriptedDeviceTransport xrTransport = xr.Attach(_time);
		ScriptedDeviceTransport junosTransport = junos.Attach(_time);
		ScriptedDeviceTransport panosTransport = panos.Attach(_time);
		await using DeviceSession xrSession = await TestSessions.OpenAsync("cisco_xr", xrTransport, _time);
		await using DeviceSession junosSession = await TestSessions.OpenAsync("juniper_junos", junosTransport, _time);
		await using DeviceSession panosSession = await TestSessions.OpenAsync("paloalto_panos", panosTransport, _time);
		int xrWrites = xrTransport.Writes.Count;
		int junosWrites = junosTransport.Writes.Count;
		int panosWrites = panosTransport.Writes.Count;

		// Act
		ArgumentOutOfRangeException xrFailure = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => xrSession.CommitAsync(null, _negative, Ct));
		ArgumentOutOfRangeException junosFailure = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => junosSession.CommitAsync(null, _negative, Ct));
		ArgumentOutOfRangeException panosFailure = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => panosSession.CommitAsync(null, _negative, Ct));

		// Assert
		Assert.All([xrFailure, junosFailure, panosFailure], static exception => Assert.Equal("commitTimeout", exception.ParamName));
		Assert.Equal(xrWrites, xrTransport.Writes.Count);
		Assert.Equal(junosWrites, junosTransport.Writes.Count);
		Assert.Equal(panosWrites, panosTransport.Writes.Count);
		Assert.Empty(xr.Commits);
		Assert.Empty(junos.Commits);
		Assert.Empty(panos.Commits);
	}

	#endregion

	#region Drivers that pass the wait on directly

	/// <summary>
	/// Verifies that VyOS and Huawei VRPv8, which pass the wait straight to the commit dialog, refuse a negative wait at entry: before they enter
	/// configuration mode and before the commit line is written. The request that carries the wait refuses it by its own name.
	/// </summary>
	[Fact]
	public async Task CommitAsync_OnVyosAndHuaweiVrpv8_WithANegativeWait_ThrowsBeforeWriting()
	{
		// Arrange
		VyosScript vyos = new();
		HuaweiScript huawei = new(vrpv8: true);
		ScriptedDeviceTransport vyosTransport = vyos.Attach(_time);
		ScriptedDeviceTransport huaweiTransport = huawei.Attach(_time);
		await using DeviceSession vyosSession = await TestSessions.OpenAsync("vyos", vyosTransport, _time);
		await using DeviceSession huaweiSession = await TestSessions.OpenAsync("huawei_vrpv8", huaweiTransport, _time);
		int vyosWrites = vyosTransport.Writes.Count;
		int huaweiWrites = huaweiTransport.Writes.Count;

		// Act
		ArgumentOutOfRangeException request = Assert.Throws<ArgumentOutOfRangeException>(() => new CommitRequest { Timeout = _negative });
		ArgumentOutOfRangeException vyosFailure = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => vyosSession.CommitAsync(null, _negative, Ct));
		ArgumentOutOfRangeException huaweiFailure = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => huaweiSession.CommitAsync(null, _negative, Ct));

		// Assert
		Assert.Equal("Timeout", request.ParamName);
		Assert.Equal("commitTimeout", vyosFailure.ParamName);
		Assert.Equal("commitTimeout", huaweiFailure.ParamName);
		Assert.Equal(vyosWrites, vyosTransport.Writes.Count);
		Assert.Equal(huaweiWrites, huaweiTransport.Writes.Count);
		Assert.Empty(vyos.Commits);
		Assert.Empty(huawei.Commits);
	}

	#endregion

	#region Every commit driver

	/// <summary>
	/// Verifies that every commit driver reports the same <see cref="ArgumentOutOfRangeException.ParamName"/> for a negative wait, through the session as
	/// well as through the request of the commit, so a caller that inspects the name does not depend on the platform.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("cisco_xr")]
	[InlineData("juniper_junos")]
	[InlineData("paloalto_panos")]
	[InlineData("vyos")]
	[InlineData("huawei_vrpv8")]
	[InlineData("nokia_srl")]
	public async Task CommitAsync_OnEveryCommitDriver_WithANegativeWait_NamesTheCommitTimeoutArgument(string deviceType)
	{
		// Arrange
		ScriptedDeviceTransport transport = deviceType switch
		{
			"cisco_xr" => new XrScript().Attach(_time),
			"juniper_junos" => new JunosScript().Attach(_time),
			"paloalto_panos" => new PanosScript().Attach(_time),
			"vyos" => new VyosScript().Attach(_time),
			"nokia_srl" => new NokiaSrlScript().Attach(_time),
			_ => new HuaweiScript(vrpv8: true).Attach(_time),
		};
		await using DeviceSession session = await TestSessions.OpenAsync(deviceType, transport, _time);
		int writesBefore = transport.Writes.Count;

		// Act
		ArgumentOutOfRangeException viaRequest = Assert.Throws<ArgumentOutOfRangeException>(() => new CommitRequest { Comment = "note", Timeout = _negative });
		ArgumentOutOfRangeException viaSession = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => session.CommitAsync("note", _negative, Ct));

		// Assert
		Assert.Equal("Timeout", viaRequest.ParamName);
		Assert.Equal("commitTimeout", viaSession.ParamName);
		Assert.Equal(writesBefore, transport.Writes.Count);
	}

	#endregion
}
