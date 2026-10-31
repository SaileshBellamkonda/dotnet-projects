// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Tests that a negative commit wait is refused where the IOS XR commit options are given, before the commit line is written: afterwards it would fail the reply read as an unclassified error instead of an unknown commit outcome, and a caller could retry a commit
/// that may have happened.
/// </summary>
/// <remarks>
/// The options are internal to the package, so this test belongs to the test project of the package. It was part of the commit-wait tests of the core before the Cisco drivers moved out of it; the through-the-session rows for the device type stay there, because they use
/// the public session only.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoXrCommitTimeoutTests
{
	private static readonly TimeSpan _negative = TimeSpan.FromSeconds(-1);

	/// <summary>
	/// Verifies that the commit options of IOS-XR refuse a negative read timeout when it is set (also through a <c>with</c> expression),
	/// name the property, and keep zero (no limit) and the default of 120 seconds.
	/// </summary>
	[Fact]
	public void CommitOptions_ReadTimeout_WhenNegative_ThrowsNamingTheProperty()
	{
		// Act
		ArgumentOutOfRangeException xr = Assert.Throws<ArgumentOutOfRangeException>(() => new CiscoXrCommitOptions { ReadTimeout = _negative });
		ArgumentOutOfRangeException xrWith = Assert.Throws<ArgumentOutOfRangeException>(() => new CiscoXrCommitOptions() with { ReadTimeout = _negative });

		// Assert
		Assert.All([xr, xrWith], static exception => Assert.Equal("ReadTimeout", exception.ParamName));
		Assert.Equal(TimeSpan.FromSeconds(120), new CiscoXrCommitOptions().ReadTimeout);
		Assert.Equal(TimeSpan.Zero, new CiscoXrCommitOptions { ReadTimeout = TimeSpan.Zero }.ReadTimeout);
	}
}
