// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Tests of the description of Cisco IOS that lists the setup dialog as anchored questions.
/// </summary>
/// <remarks>
/// The dialog was never seen on a real device here: the test proves what the description lists, not that a router asks these words. The tests that open a session on a scripted router are in the test project of the core.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoIosSetupDialogDescriptorTests
{
	/// <summary>
	/// Verifies that the two questions of the description are anchored to the end of the text and answer no and the Enter key, and that the description validates.
	/// </summary>
	[Fact]
	public void Descriptor_ListsTheSetupDialogAsAnchoredQuestions()
	{
		// Arrange
		PlatformDescriptor ios = CiscoIosPlatform.Descriptor;

		// Act
		IReadOnlyList<PlatformViolation> violations = ios.Validate();

		// Assert
		Assert.Empty(violations);
		Assert.Equal(["no", string.Empty], ios.Prompt.StartupQuestions.Select(static question => question.Answer));
		Assert.All(ios.Prompt.StartupQuestions, static question => Assert.EndsWith("\\z", question.Pattern, StringComparison.Ordinal));
	}
}
