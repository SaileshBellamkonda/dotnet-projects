// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Contracts;

public sealed partial class PlatformDescriptorExtensionTests
{
	#region Validation

	/// <summary>
	/// Verifies that a descriptor whose extensions are valid reports nothing for them.
	/// </summary>
	[Fact]
	public void Validate_WithValidExtensions_ReportsNothing()
	{
		// Arrange
		PlatformDescriptor descriptor = Of(Map(new StubExtension("port-state"), new StubExtension("contoso.change-window"), new StubExtension("a_b")));

		// Act & Assert
		Assert.Empty(descriptor.Validate());
	}

	/// <summary>
	/// Verifies the grammar of a key: a lower-case letter, then at most 63 lower-case letters, digits, dots, hyphens and underscores.
	/// </summary>
	[Theory]
	[InlineData("a", true)]
	[InlineData("port-state", true)]
	[InlineData("contoso.change-window", true)]
	[InlineData("a_b.c-d9", true)]
	[InlineData("", false)]
	[InlineData(" ", false)]
	[InlineData("Port-State", false)]
	[InlineData("pOrt", false)]
	[InlineData("9a", false)]
	[InlineData("-a", false)]
	[InlineData(".a", false)]
	[InlineData("_a", false)]
	[InlineData("a b", false)]
	[InlineData(" a", false)]
	[InlineData("a ", false)]
	[InlineData("a/b", false)]
	[InlineData("a\n", false)]
	[InlineData("éa", false)]
	[InlineData("aé", false)]
	[InlineData(null, false)]
	public void IsExtensionKey_FollowsTheGrammar(string? key, bool valid)
	{
		// Act & Assert
		Assert.Equal(valid, DescriptorChecks.IsExtensionKey(key));
	}

	/// <summary>
	/// Verifies that a key of 64 characters is valid and a key of 65 is not.
	/// </summary>
	[Fact]
	public void IsExtensionKey_AtTheLengthLimit_IsValidAndOneBeyondIsNot()
	{
		// Act & Assert
		Assert.True(DescriptorChecks.IsExtensionKey(new string('a', 64)));
		Assert.False(DescriptorChecks.IsExtensionKey(new string('a', 65)));
	}

	/// <summary>
	/// Verifies that a key that is not valid is reported by its position and that the message does not quote it.
	/// </summary>
	[Fact]
	public void Validate_WithAKeyThatIsNotValid_ReportsItByPositionWithoutQuotingIt()
	{
		// Arrange
		const string KEY = "Quoted-Marker-5d2c";
		PlatformDescriptor descriptor = Of(Map(new StubExtension(KEY)));

		// Act
		IReadOnlyList<PlatformViolation> violations = descriptor.Validate();

		// Assert
		PlatformViolation violation = Assert.Single(violations);
		Assert.Equal(new PlatformViolation("Extensions[0]", KEY_MESSAGE), violation);
		Assert.DoesNotContain("Marker-5d2c", violation.ToString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the keys are judged in ordinal order, where upper case sorts before lower case, so the position of an entry does not depend on the order the dictionary enumerates in.
	/// </summary>
	[Fact]
	public void Validate_WithSeveralKeys_NumbersThemInOrdinalOrder()
	{
		// Arrange
		PlatformDescriptor descriptor = Of(Map(new StubExtension("a-ok"), new StubExtension("Bad"), new StubExtension("Alpha"), new StubExtension("zeta-ok"), new StubExtension("9bad")));

		// Act
		IReadOnlyList<PlatformViolation> violations = ExtensionViolations(descriptor);

		// Assert
		Assert.Equal(["Extensions[0]", "Extensions[1]", "Extensions[2]"], violations.Select(static violation => violation.Path));
		Assert.All(violations, static violation => Assert.Equal(KEY_MESSAGE, violation.Message));
	}

	/// <summary>
	/// Verifies that the value of a key that is not valid is not validated, because its path would quote the key.
	/// </summary>
	[Fact]
	public void Validate_WithAKeyThatIsNotValid_DoesNotValidateItsValue()
	{
		// Arrange
		Dictionary<string, IPlatformExtension> map = new(StringComparer.Ordinal)
		{
			["Bad-Key"] = new StubExtension("Bad-Key") { Problems = ["Member"] },
			["Worse-Key"] = null!,
			["Other-Key"] = new StubExtension("other-key"),
		};

		// Act
		IReadOnlyList<PlatformViolation> violations = ExtensionViolations(Of(map));

		// Assert
		Assert.Equal(["Extensions[0]", "Extensions[1]", "Extensions[2]"], violations.Select(static violation => violation.Path));
		Assert.All(violations, static violation => Assert.Equal(KEY_MESSAGE, violation.Message));
	}

	/// <summary>
	/// Verifies that a null value is reported at the path of its key.
	/// </summary>
	[Fact]
	public void Validate_WithANullValue_ReportsItAtTheKey()
	{
		// Arrange
		Dictionary<string, IPlatformExtension> map = new(StringComparer.Ordinal) { ["acme.empty"] = null! };

		// Act
		IReadOnlyList<PlatformViolation> violations = ExtensionViolations(Of(map));

		// Assert
		Assert.Equal(new PlatformViolation("Extensions[acme.empty]", NULL_MESSAGE), Assert.Single(violations));
	}

	/// <summary>
	/// Verifies that a value that reports another key than the one it is held under is reported at the path of the dictionary key, and that its own problems are still reported.
	/// </summary>
	[Fact]
	public void Validate_WithAValueOfAnotherKey_ReportsTheMismatchAndTheProblemsOfTheValue()
	{
		// Arrange
		Dictionary<string, IPlatformExtension> map = new(StringComparer.Ordinal) { ["acme.held"] = new StubExtension("acme.reported") { Problems = ["Member[0]"] } };

		// Act
		IReadOnlyList<PlatformViolation> violations = ExtensionViolations(Of(map));

		// Assert
		Assert.Equal(
			[new PlatformViolation("Extensions[acme.held]", MISMATCH_MESSAGE), new PlatformViolation("Extensions[acme.held].Member[0]", "The stub is broken.")],
			violations);
	}

	/// <summary>
	/// Verifies that a value that reports no key at all is a mismatch, and that nothing throws.
	/// </summary>
	[Fact]
	public void Validate_WithAValueWithoutAKey_ReportsAMismatch()
	{
		// Arrange
		Dictionary<string, IPlatformExtension> map = new(StringComparer.Ordinal) { ["acme.held"] = new StubExtension(null!) };

		// Act
		IReadOnlyList<PlatformViolation> violations = ExtensionViolations(Of(map));

		// Assert
		Assert.Equal(new PlatformViolation("Extensions[acme.held]", MISMATCH_MESSAGE), Assert.Single(violations));
	}

	/// <summary>
	/// Verifies that the problems of a value are reported under the path of its key, so a bad member reads as a path into the extension.
	/// </summary>
	[Fact]
	public void Validate_WithAValueThatIsNotValid_ReportsItsProblemsUnderTheKey()
	{
		// Arrange
		PlatformDescriptor descriptor = Of(Map(new StubExtension("port-state") { Problems = ["DiagnosticCommands[0]", "StatusCommand"] }, new StubExtension("acme.fine")));

		// Act
		IReadOnlyList<PlatformViolation> violations = ExtensionViolations(descriptor);

		// Assert
		Assert.Equal(["Extensions[port-state].DiagnosticCommands[0]", "Extensions[port-state].StatusCommand"], violations.Select(static violation => violation.Path));
	}

	/// <summary>
	/// Verifies where the extension problems sit among the others: after the problems of the detection signatures and before the checks of the parts against each other, which is the order of the members.
	/// </summary>
	[Fact]
	public void Validate_WithProblemsInSeveralParts_ReportsTheExtensionsAfterDetectionAndBeforeTheAgreement()
	{
		// Arrange
		PlatformDescriptor descriptor = new()
		{
			Name = "acme_os",
			Detection = [null!],
			Extensions = Map(new StubExtension("acme.first") { Problems = ["Member"] }),
			Config = new ConfigSpec { EnterCommand = "configure terminal", ExitCommand = "end" },
		};

		// Act
		string[] paths = [.. descriptor.Validate().Select(static violation => violation.Path)];

		// Assert
		int detection = Array.IndexOf(paths, "Detection[0]");
		int extension = Array.IndexOf(paths, "Extensions[acme.first].Member");
		int agreement = Array.IndexOf(paths, "Commit.Model");
		Assert.True(detection >= 0 && extension > detection && agreement > extension, string.Join(", ", paths));
	}

	/// <summary>
	/// Verifies that a driver cannot be built on a descriptor whose extension is not valid, and that the message names the path.
	/// </summary>
	[Fact]
	public void DeviceDriver_OnADescriptorWithAnInvalidExtension_ThrowsNamingThePath()
	{
		// Arrange
		PlatformDescriptor descriptor = Of(Map(new StubExtension("acme.first") { Problems = ["Member[1]"] }));

		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>(() => new DescriptorDriver(descriptor));

		// Assert
		Assert.Contains("Extensions[acme.first].Member[1]: The stub is broken.", failure.Message, StringComparison.Ordinal);
	}

	#endregion
}
