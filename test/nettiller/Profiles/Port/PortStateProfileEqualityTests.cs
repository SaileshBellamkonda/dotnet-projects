// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Profiles.Port.PortProfileSamples;

namespace GoldBull.NetTiller.Profiles.Port;

/// <summary>
/// Tests of the equality of <see cref="PortStateProfile"/>: the lists are compared by content, not by reference, because two plugins that attach equal data to a platform must not be reported as a conflict.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PortStateProfileEqualityTests
{
	private static readonly Dictionary<string, Func<PortStateProfile, PortStateProfile>> _changes = new(StringComparer.Ordinal)
	{
		["status-command"] = static p => p with { StatusCommand = "show interface {interface}" },
		["diagnostic-added"] = static p => p with { DiagnosticCommands = [.. p.DiagnosticCommands, "show version {interface}"] },
		["diagnostic-reordered"] = static p => p with { DiagnosticCommands = [p.DiagnosticCommands[0], p.DiagnosticCommands[2], p.DiagnosticCommands[1]] },
		["diagnostic-changed"] = static p => p with { DiagnosticCommands = [p.DiagnosticCommands[0], p.DiagnosticCommands[1], "show logging | include x{interface}"] },
		["shutdown"] = static p => p with { ShutdownCommands = ["interface {interface}", "shut"] },
		["no-shutdown"] = static p => p with { NoShutdownCommands = ["interface {interface}", "no shut"] },
		["admin-down"] = static p => p with { AdminDownPatterns = ["administratively"] },
		["oper-up"] = static p => p with { OperUpPatterns = ["protocol is up"] },
		["oper-down"] = static p => p with { OperDownPatterns = ["protocol is down"] },
		["err-disabled"] = static p => p with { ErrDisabledPatterns = [] },
		["not-found"] = static p => p with { NotFoundPatterns = ["Invalid"] },
		["management"] = static p => p with { ManagementInterfacePatterns = [@"^mgmt1$"] },
		["name-pattern"] = static p => p with { NamePattern = @"^(?<name>\S+) " },
		["name-pattern-removed"] = static p => p with { NamePattern = null },
		["requires-explicit-allow"] = static p => p with { RequiresExplicitAllow = true },
		["supports-remediation"] = static p => p with { SupportsRemediation = false },
		["except-device-types"] = static p => p with { ExceptDeviceTypes = ["cisco_ioswlc"] },
	};

	/// <summary>Gets the name of each change that makes a profile different from the sample.</summary>
	/// <value>The names, one per member.</value>
	public static TheoryData<string> ChangeNames => [.. _changes.Keys];

	/// <summary>
	/// Verifies that two profiles built from separate but equal lists are equal, whichever way they are compared, and have the same hash code.
	/// </summary>
	[Fact]
	public void Equals_WithTheSameContentInSeparateLists_IsTrue()
	{
		// Arrange
		PortStateProfile first = Valid();
		PortStateProfile second = Valid();

		// Act & Assert
		Assert.NotSame(first.DiagnosticCommands, second.DiagnosticCommands);
		Assert.True(first.Equals(second));
		Assert.True(first.Equals((object)second));
		Assert.True(first == second);
		Assert.False(first != second);
		Assert.Equal(first.GetHashCode(), second.GetHashCode());
	}

	/// <summary>
	/// Verifies that a copy made with a <see langword="with"/> expression that changes nothing is equal to the original.
	/// </summary>
	[Fact]
	public void Equals_WithACopyThatChangesNothing_IsTrue()
	{
		// Arrange
		PortStateProfile original = Valid();

		// Act
		PortStateProfile copy = original with { };

		// Assert
		Assert.Equal(original, copy);
		Assert.Equal(original.GetHashCode(), copy.GetHashCode());
	}

	/// <summary>
	/// Verifies that a profile is equal to itself.
	/// </summary>
	[Fact]
	public void Equals_WithTheSameInstance_IsTrue()
	{
		// Arrange
		PortStateProfile profile = Valid();

		// Act & Assert
		Assert.True(profile.Equals(profile));
	}

	/// <summary>
	/// Verifies that a profile is not equal to <see langword="null"/> or to an object of another type.
	/// </summary>
	[Fact]
	public void Equals_WithNullOrAnotherType_IsFalse()
	{
		// Arrange
		PortStateProfile profile = Valid();

		// Act & Assert
		Assert.False(profile.Equals((PortStateProfile?)null));
		Assert.False(profile.Equals((object?)null));
		Assert.False(profile.Equals(new ForeignExtension(PortStateProfile.KEY)));
	}

	/// <summary>
	/// Verifies that a change to any one member makes two profiles different, and that the order of a list counts.
	/// </summary>
	/// <param name="change">The name of the change.</param>
	[Theory]
	[MemberData(nameof(ChangeNames))]
	public void Equals_WithOneMemberChanged_IsFalse(string change)
	{
		// Arrange
		PortStateProfile original = Valid();
		PortStateProfile changed = _changes[change](Valid());

		// Act & Assert
		Assert.False(original.Equals(changed));
		Assert.False(changed.Equals(original));
		Assert.True(original != changed);
	}

	/// <summary>
	/// Verifies that a list with a <see langword="null"/> element is compared by content too, so a profile that is not valid is still comparable.
	/// </summary>
	[Fact]
	public void Equals_WithNullElementsInTheLists_ComparesThemByContent()
	{
		// Arrange
		PortStateProfile first = Valid() with { NotFoundPatterns = [null!, "Invalid"] };
		PortStateProfile second = Valid() with { NotFoundPatterns = [null!, "Invalid"] };
		PortStateProfile other = Valid() with { NotFoundPatterns = ["Invalid", null!] };

		// Act & Assert
		Assert.Equal(first, second);
		Assert.Equal(first.GetHashCode(), second.GetHashCode());
		Assert.NotEqual(first, other);
	}

	/// <summary>
	/// Verifies that a profile with a status command that is <see langword="null"/> (which the validator reports) can be compared and hashed without throwing.
	/// </summary>
	[Fact]
	public void EqualsAndGetHashCode_WithANullStatusCommand_DoNotThrow()
	{
		// Arrange
		PortStateProfile first = Valid() with { StatusCommand = null! };
		PortStateProfile second = Valid() with { StatusCommand = null! };

		// Act
		Exception? failure = Record.Exception(() => _ = first.GetHashCode() + (first.Equals(second) ? 1 : 0));

		// Assert
		Assert.Null(failure);
		Assert.Equal(first, second);
		Assert.NotEqual(first, Valid());
	}

	/// <summary>
	/// Verifies that two plugins that attach equal profiles to one platform are not in conflict, which is why the lists are compared by content: the second add changes nothing and is no problem.
	/// </summary>
	[Fact]
	public void AddPortStateProfile_OfEqualProfilesInSeparateLists_IsNoConflict()
	{
		// Arrange
		(DeviceDriverRegistry registry, FeatureCatalog catalog) = Resolve(static drivers => AddPlatforms(drivers, Platform("acme_os"))
			.AddPortStateProfile("acme_os", Valid())
			.AddPortStateProfile("acme_os", Valid()));

		// Act
		IReadOnlyList<string> problems = registry.VerifyExtensions();

		// Assert
		Assert.Empty(problems);
		Assert.Empty(catalog.Findings);
		Assert.Equal(Valid(), registry.GetPortStateProfile("acme_os")!.Profile);
	}

	/// <summary>
	/// Verifies that two different profiles added to one platform are a conflict that the feature log reports, so the comparison does not make every pair equal; the first profile stays in force.
	/// </summary>
	[Fact]
	public void AddPortStateProfile_OfDifferentProfiles_IsAConflict()
	{
		// Arrange
		(DeviceDriverRegistry registry, FeatureCatalog catalog) = Resolve(static drivers => AddPlatforms(drivers, Platform("acme_os"))
			.AddPortStateProfile("acme_os", Valid())
			.AddPortStateProfile("acme_os", Valid() with { RequiresExplicitAllow = true }));

		// Act
		FeatureFinding finding = Assert.Single(catalog.Findings);

		// Assert
		Assert.Equal(new FeatureFinding(FeatureSeams.PLATFORM_DATA, "extension.acme_os.port-state", null, FeatureSeverity.Problem, "The item is there with another value, so this call changed nothing. Update it to change it.", "GoldBull.NetTiller.Profiles"), finding);
		Assert.Equal(Valid(), registry.GetPortStateProfile("acme_os")!.Profile);
	}
}
