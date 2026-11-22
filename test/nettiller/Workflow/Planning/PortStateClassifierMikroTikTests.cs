// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Planning;

/// <summary>
/// Unit tests for <see cref="PortStateClassifier"/> on the <c>mikrotik_routeros</c> profile, over the text a real RouterOS 7.23.8 printed for the read of one interface
/// (<c>/interface print terse without-paging where name=&lt;name&gt;</c>, see <see cref="MikroTikInterfaceCaptures"/>).
/// </summary>
/// <remarks>
/// <para>
/// The read prints one line whose flags carry the state: <c>R</c> is running, <c>X</c> is disabled, and an interface that is enabled and not running (an EoIP tunnel whose peer does not answer) has no flag. For an
/// interface the device does not have, the read prints nothing and raises no error. The classifier gets the output of one read and no interface name, which is why the status command names the interface itself.
/// </para>
/// <para>
/// Gap in the model (recorded, not worked around): the classifier returns <see cref="PortState.Unknown"/> for empty or white-space output before any pattern of the profile runs, which is the rule that keeps an
/// empty reply from reading as a link that is down (pinned for another platform in <c>PortStateClassifierTests</c>). The contract of this platform is the opposite for the one reply that a read of a missing
/// interface produces: empty output is <see cref="PortState.NotFound"/>. A pattern cannot express it (it never runs on empty output), so the tests below cannot go green by data alone: the engine needs a way for a
/// profile to say that an empty reply means that the interface is not there, and output that was cut at the limit stays <see cref="PortState.Unknown"/> whatever the profile says.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PortStateClassifierMikroTikTests
{
	private static PortPlatformProfile Profile(string deviceType)
	{
		PortPlatformProfile? profile = BuiltInPortProfiles.Resolve(deviceType);
		Assert.NotNull(profile);
		return profile;
	}

	/// <summary>
	/// Verifies the classification of every captured state: running (also a physical port, and after the interface was enabled again) is up, <c>X</c> is administratively down, no flag is operationally down (the peer
	/// went away, the port stays enabled), and the empty reply for an interface the device does not have is not found.
	/// </summary>
	[Theory]
	[InlineData(MikroTikInterfaceCaptures.RUNNING, PortState.Up)]
	[InlineData(MikroTikInterfaceCaptures.RUNNING_PHYSICAL, PortState.Up)]
	[InlineData(MikroTikInterfaceCaptures.RUNNING_AFTER_ENABLE, PortState.Up)]
	[InlineData(MikroTikInterfaceCaptures.DISABLED, PortState.AdminDown)]
	[InlineData(MikroTikInterfaceCaptures.NOT_RUNNING, PortState.OperDown)]
	[InlineData(MikroTikInterfaceCaptures.NO_SUCH_INTERFACE, PortState.NotFound)]
	public void Classify_MikroTik_ClassifiesEachCapturedState(string output, PortState expected)
	{
		// Act & Assert
		Assert.Equal(expected, PortStateClassifier.Classify(Profile("mikrotik_routeros"), output, false));
	}

	/// <summary>Verifies that the classification is the same for the <c>\r\n</c> line ends the device sends on the wire (for the empty reply, the blank line alone).</summary>
	[Theory]
	[InlineData(MikroTikInterfaceCaptures.RUNNING, PortState.Up)]
	[InlineData(MikroTikInterfaceCaptures.DISABLED, PortState.AdminDown)]
	[InlineData(MikroTikInterfaceCaptures.NOT_RUNNING, PortState.OperDown)]
	[InlineData(MikroTikInterfaceCaptures.NO_SUCH_INTERFACE, PortState.NotFound)]
	public void Classify_MikroTik_WithCrLfLineEnds_ClassifiesTheSame(string output, PortState expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(output);

		// Act & Assert
		Assert.Equal(expected, PortStateClassifier.Classify(Profile("mikrotik_routeros"), output + "\r\n", false));
	}

	/// <summary>Verifies that the key and another letter case resolve to the same profile and classify the captured states alike.</summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("mikrotik_routeros")]
	[InlineData("MIKROTIK_ROUTEROS")]
	public void Classify_MikroTikKeys_ClassifyTheCapturedDisabledLineAsAdminDown(string deviceType)
	{
		// Act & Assert
		Assert.Equal(PortState.AdminDown, PortStateClassifier.Classify(Profile(deviceType), MikroTikInterfaceCaptures.DISABLED, false));
		Assert.Equal(PortState.Up, PortStateClassifier.Classify(Profile(deviceType), MikroTikInterfaceCaptures.RUNNING, false));
	}

	/// <summary>
	/// Verifies the empty reply of a read of an interface the device does not have: with nothing but line ends in it, the interface is not found, and not unknown and not down. See the remarks of the class for why no
	/// pattern can say it.
	/// </summary>
	/// <param name="output">The output.</param>
	[Theory]
	[InlineData("")]
	[InlineData("  \n")]
	[InlineData("\r\n")]
	[InlineData("\r\n\r\n")]
	public void Classify_MikroTik_EmptyReply_IsNotFound(string output)
	{
		// Act & Assert
		Assert.Equal(PortState.NotFound, PortStateClassifier.Classify(Profile("mikrotik_routeros"), output, false));
	}

	/// <summary>
	/// Verifies that output cut at the limit is never judged, whatever it holds, the empty reply included: a line that was cut may have lost its flags, and an empty output that was cut is not an interface that is not there.
	/// </summary>
	[Theory]
	[InlineData(MikroTikInterfaceCaptures.RUNNING, true)]
	[InlineData(MikroTikInterfaceCaptures.DISABLED, true)]
	[InlineData(MikroTikInterfaceCaptures.NOT_RUNNING, true)]
	[InlineData(MikroTikInterfaceCaptures.NO_SUCH_INTERFACE, true)]
	public void Classify_MikroTik_OutputCutAtTheLimit_IsUnknown(string output, bool incomplete)
	{
		// Arrange
		PortPlatformProfile profile = Profile("mikrotik_routeros");

		// Act & Assert
		Assert.Equal(PortState.Unknown, PortStateClassifier.Classify(profile, output, incomplete));
	}

	/// <summary>
	/// Verifies that text which says that one interface is running and that another is not is <see cref="PortState.Unknown"/>: it contradicts itself, so neither reading is safe to act on. The text is constructed
	/// from two captured lines.
	/// </summary>
	[Fact]
	public void Classify_MikroTik_ALineThatSaysUpAndOneThatSaysDown_IsUnknown()
	{
		// Arrange
		PortPlatformProfile profile = Profile("mikrotik_routeros");

		// Act
		PortState state = PortStateClassifier.Classify(profile, MikroTikInterfaceCaptures.RUNNING + "\n" + MikroTikInterfaceCaptures.NOT_RUNNING, false);

		// Assert
		Assert.Equal(PortState.Unknown, state);
	}
}
