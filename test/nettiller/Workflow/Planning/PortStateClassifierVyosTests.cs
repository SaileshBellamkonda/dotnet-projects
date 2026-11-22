// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Planning;

/// <summary>
/// Unit tests for <see cref="PortStateClassifier"/> on the <c>vyos</c> profile, over the text a real VyOS 2026.03 printed for <c>show interfaces ethernet eth1</c> (see
/// <see cref="VyosInterfaceCaptures"/>).
/// </summary>
/// <remarks>
/// <see cref="PortStateClassifierTests"/> has VyOS rows with representative text. These rows are the captured text, so a change to the profile's patterns is checked against what the
/// device really prints: the kernel's <c>ip link</c> flag list, <c>NO-CARRIER</c> when the peer is gone, and no <c>UP</c> flag when an operator disabled the interface.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PortStateClassifierVyosTests
{
	private static PortPlatformProfile Profile(string deviceType)
	{
		PortPlatformProfile? profile = BuiltInPortProfiles.Resolve(deviceType);
		Assert.NotNull(profile);
		return profile;
	}

	/// <summary>
	/// Verifies the classification of every captured state: enabled with carrier is up, enabled without carrier (the peer went down) is operationally down, and no <c>UP</c> flag is
	/// administratively down.
	/// </summary>
	[Theory]
	[InlineData(VyosInterfaceCaptures.SHOW_INTERFACE_UP, PortState.Up)]
	[InlineData(VyosInterfaceCaptures.SHOW_INTERFACE_PEER_DOWN, PortState.OperDown)]
	[InlineData(VyosInterfaceCaptures.SHOW_INTERFACE_ADMIN_DOWN, PortState.AdminDown)]
	[InlineData(VyosInterfaceCaptures.SHOW_INTERFACE_UP_AFTER_DELETE_DISABLE, PortState.Up)]
	[InlineData(VyosInterfaceCaptures.SHOW_INTERFACE_PEER_DOWN_AFTER_DELETE_DISABLE, PortState.OperDown)]
	public void Classify_Vyos_ClassifiesEachCapturedState(string output, PortState expected)
	{
		// Act & Assert
		Assert.Equal(expected, PortStateClassifier.Classify(Profile("vyos"), output, false));
	}

	/// <summary>Verifies that the classification is the same for the <c>\r\n</c> line ends the device sends on the wire.</summary>
	[Theory]
	[InlineData(VyosInterfaceCaptures.SHOW_INTERFACE_UP, PortState.Up)]
	[InlineData(VyosInterfaceCaptures.SHOW_INTERFACE_PEER_DOWN, PortState.OperDown)]
	[InlineData(VyosInterfaceCaptures.SHOW_INTERFACE_ADMIN_DOWN, PortState.AdminDown)]
	public void Classify_Vyos_WithCrLfLineEnds_ClassifiesTheSame(string output, PortState expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(output);

		// Act & Assert
		Assert.Equal(expected, PortStateClassifier.Classify(Profile("vyos"), output.Replace("\n", "\r\n", StringComparison.Ordinal) + "\r\n", false));
	}

	/// <summary>Verifies that the aliases of the VyOS driver (<c>vyatta_vyos</c>, <c>brocade_vyos</c>) classify the captured text the same way.</summary>
	[Theory]
	[InlineData("vyatta_vyos")]
	[InlineData("brocade_vyos")]
	public void Classify_VyosAliases_ClassifyTheCapturedPeerDownAsOperDown(string deviceType)
	{
		// Act & Assert
		Assert.Equal(PortState.OperDown, PortStateClassifier.Classify(Profile(deviceType), VyosInterfaceCaptures.SHOW_INTERFACE_PEER_DOWN, false));
	}

	/// <summary>
	/// Pins what a real VyOS 2026.03 does for an interface it does not have: <c>show interfaces ethernet eth9</c> prints nothing at all, so the output is empty and the classifier answers
	/// <see cref="PortState.Unknown"/> (empty output is judged before any pattern), not <see cref="PortState.NotFound"/>. The profile's <c>does not exist</c> and <c>Cannot find device</c>
	/// patterns, written for the Linux <c>ip</c> wording, never fire on this platform; a port-down run against a missing VyOS interface therefore ends on an unknown state, not a not-found one.
	/// </summary>
	[Theory]
	[InlineData(VyosInterfaceCaptures.SHOW_INTERFACE_MISSING)]
	[InlineData("\r\n")]
	public void Classify_Vyos_MissingInterface_IsUnknownBecauseTheDevicePrintsNothing(string output)
	{
		// Act
		PortState state = PortStateClassifier.Classify(Profile("vyos"), output, false);

		// Assert
		Assert.Equal(PortState.Unknown, state);
		Assert.NotEqual(PortState.NotFound, state);
	}

	/// <summary>Verifies that incomplete output is never classified, even when it holds the captured text.</summary>
	[Fact]
	public void Classify_Vyos_IncompleteOutput_IsUnknown()
	{
		// Act & Assert
		Assert.Equal(PortState.Unknown, PortStateClassifier.Classify(Profile("vyos"), VyosInterfaceCaptures.SHOW_INTERFACE_UP, true));
	}
}
