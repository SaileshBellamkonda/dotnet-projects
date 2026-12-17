// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

public sealed partial class DeviceDriverRegistryExtensionTests
{
	#region VerifyExtensions

	/// <summary>
	/// Verifies that a registry with no attachment has nothing to verify and creates no driver to find out.
	/// </summary>
	[Fact]
	public void VerifyExtensions_WithoutAttachments_ReportsNothingAndCreatesNoDriver()
	{
		// Arrange
		int created = 0;
		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateEmptyBuilder()
			.Add("acme_os", () =>
			{
				created++;
				return new DescriptorDriver(_acme);
			})
			.Build();

		// Act
		IReadOnlyList<string> problems = registry.VerifyExtensions();

		// Assert
		Assert.Empty(problems);
		Assert.Equal(0, created);
		Assert.Empty(DeviceDriverRegistry.Default.VerifyExtensions());
	}

	/// <summary>
	/// Verifies that a registry whose attachments all reach their platforms reports nothing, and that it creates the driver of the targeted platforms only.
	/// </summary>
	[Fact]
	public void VerifyExtensions_WithAttachmentsThatReachTheirPlatforms_ReportsNothingAndMaterializesOnlyTheTargets()
	{
		// Arrange
		int acme = 0;
		int other = 0;
		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateEmptyBuilder()
			.Add("acme_os", () =>
			{
				acme++;
				return new DescriptorDriver(_acme);
			})
			.AddAlias("acme_legacy", "acme_os")
			.Add("other_os", () =>
			{
				other++;
				return new DescriptorDriver(_other);
			})
			.AddExtension("acme_os", new StubExtension(FIRST_KEY))
			.AddExtension("acme_legacy", new StubExtension("acme.second"))
			.Build();

		// Act
		IReadOnlyList<string> problems = registry.VerifyExtensions();

		// Assert
		Assert.Empty(problems);
		Assert.Equal(1, acme);
		Assert.Equal(0, other);
	}

	/// <summary>
	/// Verifies the message for a platform that no driver of the registry is registered under, that it is not repeated for the same platform and key, and that the target is the normalized one.
	/// </summary>
	[Fact]
	public void VerifyExtensions_ForAPlatformNoDriverIsRegisteredUnder_ReportsItOnce()
	{
		// Arrange
		DeviceDriverRegistry registry = Builder()
			.AddExtension("Missing_OS", new StubExtension(FIRST_KEY))
			.AddExtension("missing_os", new StubExtension(FIRST_KEY, "again"))
			.AddExtension("missing_os", new StubExtension("acme.second"))
			.Build();

		// Act
		IReadOnlyList<string> problems = registry.VerifyExtensions();

		// Assert
		Assert.Equal(
			[
				"The extension 'acme.first' is attached to the platform 'missing_os', which no driver of the registry is registered under.",
				"The extension 'acme.second' is attached to the platform 'missing_os', which no driver of the registry is registered under.",
			],
			problems);
	}

	/// <summary>
	/// Verifies the message for a key that is registered but whose descriptor is another platform: the attachment names a key that is an alias of the registry and not of the descriptor.
	/// </summary>
	[Fact]
	public void VerifyExtensions_ForAKeyWhoseDescriptorIsAnotherPlatform_ReportsThePlatformToUse()
	{
		// Arrange
		DeviceDriverRegistry registry = Builder().AddAlias("acme_extra", "acme_os").AddExtension("acme_extra", new StubExtension(FIRST_KEY)).Build();

		// Act
		IReadOnlyList<string> problems = registry.VerifyExtensions();

		// Assert
		Assert.Equal(
			["The extension 'acme.first' is attached to the platform 'acme_extra', but the driver registered under that key describes the platform 'acme_os'. Attach it to 'acme_os'."],
			problems);
	}

	/// <summary>
	/// Verifies the message for two different values that are added to one key of one platform, that the last still wins, and that it is reported once however many pairs there are.
	/// </summary>
	[Fact]
	public void VerifyExtensions_ForDifferentValuesAddedToOneKey_ReportsOneConflictAndTheLastStillWins()
	{
		// Arrange
		DeviceDriverRegistry registry = Builder()
			.AddExtension("acme_os", new StubExtension(FIRST_KEY, "one"))
			.AddExtension("acme_legacy", new StubExtension(FIRST_KEY, "two"))
			.AddExtension("acme_os", new StubExtension(FIRST_KEY, "three"))
			.Build();

		// Act
		IReadOnlyList<string> problems = registry.VerifyExtensions();

		// Assert
		Assert.Equal(["Two different values are attached to the extension 'acme.first' of the platform 'acme_os'. Attach one of them, or use UpdatePlatformExtension to choose."], problems);
		Assert.Equal("three", ValueOf(Read(registry, "acme_os"), FIRST_KEY));
	}

	/// <summary>
	/// Verifies that values that are the same instance or equal are not a conflict, and that different values on different keys or on different platforms are not either.
	/// </summary>
	[Fact]
	public void VerifyExtensions_ForEqualValuesOrDifferentKeysOrPlatforms_ReportsNothing()
	{
		// Arrange
		StubExtension same = new(FIRST_KEY, "one");
		DeviceDriverRegistry registry = Builder()
			.AddExtension("acme_os", same)
			.AddExtension("acme_os", same)
			.AddExtension("acme_legacy", new StubExtension(FIRST_KEY, "one"))
			.AddExtension("acme_os", new StubExtension("acme.second", "x"))
			.AddExtension("acme_os", new StubExtension("acme.third", "y"))
			.AddExtension("other_os", new StubExtension(FIRST_KEY, "different"))
			.Build();

		// Act & Assert
		Assert.Empty(registry.VerifyExtensions());
		Assert.Equal("one", ValueOf(Read(registry, "acme_os"), FIRST_KEY));
		Assert.Equal("different", ValueOf(Read(registry, "other_os"), FIRST_KEY));
	}

	/// <summary>
	/// Verifies that a conflict, a missing platform and a mismatch are reported together, each as its own message.
	/// </summary>
	[Fact]
	public void VerifyExtensions_WithSeveralProblems_ReportsAllOfThem()
	{
		// Arrange
		DeviceDriverRegistry registry = Builder()
			.AddAlias("acme_extra", "acme_os")
			.AddExtension("missing_os", new StubExtension(FIRST_KEY))
			.AddExtension("acme_extra", new StubExtension(FIRST_KEY))
			.AddExtension("acme_os", new StubExtension(FIRST_KEY, "one"))
			.AddExtension("acme_os", new StubExtension(FIRST_KEY, "two"))
			.Build();

		// Act
		IReadOnlyList<string> problems = registry.VerifyExtensions();

		// Assert
		Assert.Equal(3, problems.Count);
		Assert.Contains(problems, static problem => problem.Contains("no driver of the registry is registered under", StringComparison.Ordinal));
		Assert.Contains(problems, static problem => problem.Contains("describes the platform 'acme_os'", StringComparison.Ordinal));
		Assert.Contains(problems, static problem => problem.Contains("Two different values", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a factory that fails fails the verification with the exception it throws, as it fails a lookup of the platform.
	/// </summary>
	[Fact]
	public void VerifyExtensions_WithAFactoryThatFails_ThrowsWhatTheFactoryThrows()
	{
		// Arrange
		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateEmptyBuilder()
			.Add("broken_os", static () => throw new InvalidOperationException("The driver cannot be created."))
			.AddExtension("broken_os", new StubExtension(FIRST_KEY))
			.Build();

		// Act & Assert
		_ = Assert.Throws<InvalidOperationException>(registry.VerifyExtensions);
	}

	#endregion
}
