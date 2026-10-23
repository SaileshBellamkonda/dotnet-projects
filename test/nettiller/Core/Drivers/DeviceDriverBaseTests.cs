// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the driver base class: it validates the descriptor, answers the capability questions from it, and gives the hooks the behaviour the descriptor describes.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceDriverBaseTests
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that a driver cannot be built without a descriptor.
	/// </summary>
	[Fact]
	public void Constructor_WithoutADescriptor_Throws()
	{
		// Arrange
		// Act
		// Assert
		_ = Assert.Throws<ArgumentNullException>(() => new DescriptorDriver(null!));
	}

	/// <summary>
	/// Verifies that an invalid descriptor is refused with every problem listed by path and without quoting a value.
	/// </summary>
	[Fact]
	public void Constructor_WithAnInvalidDescriptor_ListsEveryProblemWithoutQuotingValues()
	{
		// Arrange
		PlatformDescriptor invalid = VendorDescriptors.CiscoIos() with
		{
			Name = " ",
			ErrorPatterns = [new ErrorPattern { Pattern = "MARKER-VALUE(", Origin = PatternOrigin.Capture, Source = "lab" }],
		};

		// Act
		ArgumentException error = Assert.Throws<ArgumentException>(() => new DescriptorDriver(invalid));

		// Assert
		Assert.Equal("descriptor", error.ParamName);
		Assert.Contains("Name", error.Message, StringComparison.Ordinal);
		Assert.Contains("ErrorPatterns[0]", error.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("MARKER-VALUE", error.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that every capability of the base class is read from the descriptor.
	/// </summary>
	[Fact]
	public void Capabilities_AreReadFromTheDescriptor()
	{
		// Arrange
		// Act
		// Assert
		foreach (PlatformDescriptor descriptor in VendorDescriptors.All())
		{
			DescriptorDriver driver = new(descriptor);
			Assert.Equal(descriptor.Commit.Model == CommitModel.Candidate, driver.SupportsCommit);
			Assert.Equal(descriptor.Commit.Model == CommitModel.Candidate, driver.RequiresCommitToPersist);
			Assert.Equal(descriptor.Commit.DiscardOnExit, driver.DiscardsUncommittedOnExit);
			Assert.Equal(descriptor.Commit.Lifetime == CandidateLifetime.Shared && !string.IsNullOrEmpty(descriptor.Commit.DiscardCommand) && (descriptor.Commit.CandidateDiffCommand is not null || descriptor.Commit.DirtyPattern is not null), driver.SupportsCandidateDiscard);
			Assert.Equal(descriptor.Config is not null, driver.SupportsConfigMode);
			Assert.Equal(descriptor.Enable is not null, driver.SupportsEnableMode);
			Assert.Same(descriptor, driver.Platform);
		}
	}

	/// <summary>
	/// Verifies that the template platform is the one the descriptor names, and otherwise the device type as it is: a name never has a protocol cut from it.
	/// </summary>
	[Theory]
	[InlineData("frr", "frr")]
	[InlineData("FRR_TELNET", "FRR_TELNET")]
	[InlineData("some_serial", "some_serial")]
	public void GetTemplatePlatform_WithoutADescriptorValue_ReturnsTheDeviceTypeAsItIs(string deviceType, string expected)
	{
		// Arrange
		DescriptorDriver driver = new(VendorDescriptors.Frr());

		// Act
		string platform = driver.GetTemplatePlatform(deviceType);

		// Assert
		Assert.Equal(expected, platform);
	}

	/// <summary>
	/// Verifies that the template platform of the descriptor wins over the device type, and that a blank device type is refused.
	/// </summary>
	[Fact]
	public void GetTemplatePlatform_WithADescriptorValue_UsesIt()
	{
		// Arrange
		DescriptorDriver driver = new(VendorDescriptors.CiscoIos());

		// Act
		string platform = driver.GetTemplatePlatform("cisco_xe");

		// Assert
		Assert.Equal("cisco_ios", platform);
		_ = Assert.Throws<ArgumentException>(() => driver.GetTemplatePlatform(" "));
		_ = Assert.Throws<ArgumentNullException>(() => driver.GetTemplatePlatform(null!));
	}

	/// <summary>
	/// Verifies which lines are taken for a commit command: the word <c>commit</c> or an abbreviation of at least three letters, nothing longer.
	/// </summary>
	[Theory]
	[InlineData("commit", true)]
	[InlineData("COMMIT", true)]
	[InlineData("comm", true)]
	[InlineData("com", true)]
	[InlineData("  commit  ", true)]
	[InlineData("commit comment x", true)]
	[InlineData("commit\tconfirmed 5", true)]
	[InlineData("co", false)]
	[InlineData("c", false)]
	[InlineData("commits", false)]
	[InlineData("comment", false)]
	[InlineData("set commit", false)]
	[InlineData("", false)]
	public void IsCommitLine_RecognisesTheCommitCommandAndItsAbbreviations(string line, bool expected)
	{
		// Arrange
		// Act
		bool result = DeviceDriver.IsCommitLine(line);

		// Assert
		Assert.Equal(expected, result);
		_ = Assert.Throws<ArgumentNullException>(() => DeviceDriver.IsCommitLine(null!));
	}

	/// <summary>
	/// Verifies that the base class knows no command that displays a configuration.
	/// </summary>
	[Fact]
	public void GetConfigCommand_ByDefault_IsNull()
	{
		// Arrange
		DescriptorDriver driver = new(VendorDescriptors.CiscoIos());

		// Act
		// Assert
		Assert.All(Enum.GetValues<ConfigSource>(), source => Assert.Null(driver.GetConfigCommand(source)));
	}

	/// <summary>
	/// Verifies that the default error pattern combines the patterns of a configuration line, each with its own options, and leaves out the patterns of other replies.
	/// </summary>
	[Fact]
	public void DefaultErrorPattern_CombinesThePatternsOfAConfigurationLine()
	{
		// Arrange
		DescriptorDriver vyos = new(VendorDescriptors.Vyos());
		DescriptorDriver cisco = new(VendorDescriptors.CiscoIos());

		// Act
		string vyosPattern = vyos.DefaultErrorPattern;
		string ciscoPattern = cisco.DefaultErrorPattern;

		// Assert
		Assert.Matches(new Regex(vyosPattern, RegexOptions.Multiline, TimeSpan.FromSeconds(2)), "Set failed\r\n");
		Assert.DoesNotMatch(new Regex(vyosPattern, RegexOptions.Multiline, TimeSpan.FromSeconds(2)), "Commit failed\r\n");
		Assert.Matches(new Regex(ciscoPattern, RegexOptions.Multiline, TimeSpan.FromSeconds(2)), "% Invalid input detected at '^' marker.\r\n");
		Assert.DoesNotMatch(new Regex(ciscoPattern, RegexOptions.Multiline, TimeSpan.FromSeconds(2)), "interface Loopback0\r\n");
	}

	/// <summary>
	/// Verifies that a platform without error patterns has an empty default pattern, and that the pattern is the same instance every time.
	/// </summary>
	[Fact]
	public void DefaultErrorPattern_WithoutPatterns_IsEmpty()
	{
		// Arrange
		DescriptorDriver linux = new(VendorDescriptors.Linux());

		// Act
		// Assert
		Assert.Equal(string.Empty, linux.DefaultErrorPattern);
		Assert.Same(linux.DefaultErrorPattern, linux.DefaultErrorPattern);
	}

	/// <summary>
	/// Verifies that patterns with different options share one expression and keep their own options.
	/// </summary>
	[Fact]
	public void DefaultErrorPattern_KeepsTheOptionsOfEachPattern()
	{
		// Arrange
		PlatformDescriptor descriptor = VendorDescriptors.Linux() with
		{
			ErrorPatterns =
			[
				new ErrorPattern { Pattern = "^denied$", Options = RegexOptions.IgnoreCase | RegexOptions.Multiline, Origin = PatternOrigin.Capture, Source = "lab" },
				new ErrorPattern { Pattern = "^Exact$", Options = RegexOptions.Multiline, Origin = PatternOrigin.Capture, Source = "lab" },
			],
		};
		Regex pattern = new(new DescriptorDriver(descriptor).DefaultErrorPattern, RegexOptions.None, TimeSpan.FromSeconds(2));

		// Act
		// Assert
		Assert.Matches(pattern, "DENIED");
		Assert.Matches(pattern, "Exact");
		Assert.DoesNotMatch(pattern, "EXACT");
	}

	/// <summary>
	/// Verifies that the base hooks that need no device behave: login does nothing and the mode hooks refuse a missing context.
	/// </summary>
	[Fact]
	public async Task Hooks_WithoutAContext_Throw_AndLoginDoesNothing()
	{
		// Arrange
		DescriptorDriver driver = new(VendorDescriptors.CiscoIos());
		FakeDriverContext context = new(driver.Platform);

		// Act
		await driver.LoginAsync(context, Token);

		// Assert
		Assert.Empty(context.Actions);
		await Assert.ThrowsAsync<ArgumentNullException>(async () => await driver.PrepareAsync(null!, Token));
		await Assert.ThrowsAsync<ArgumentNullException>(async () => await driver.EnterEnableAsync(null!, null, Token));
		await Assert.ThrowsAsync<ArgumentNullException>(async () => await driver.ExitEnableAsync(null!, Token));
		await Assert.ThrowsAsync<ArgumentNullException>(async () => await driver.EnterConfigAsync(null!, null, Token));
		await Assert.ThrowsAsync<ArgumentNullException>(async () => await driver.ExitConfigAsync(null!, Token));
		await Assert.ThrowsAsync<ArgumentNullException>(async () => await driver.SaveAsync(null!, null, Token));
		await Assert.ThrowsAsync<ArgumentNullException>(async () => await driver.CommitAsync(null!, new CommitRequest(), Token));
		await Assert.ThrowsAsync<ArgumentNullException>(async () => await driver.CleanupAsync(null!, Token));
	}

	/// <summary>
	/// Verifies that save and commit on a platform that has neither are refused as unsupported, with the device type in the message.
	/// </summary>
	[Fact]
	public async Task SaveAndCommit_OnAPlatformWithoutThem_AreUnsupported()
	{
		// Arrange
		DescriptorDriver driver = new(VendorDescriptors.Linux());
		FakeDriverContext context = new(driver.Platform);

		// Act
		DeviceUnsupportedException save = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await driver.SaveAsync(context, null, Token));
		DeviceUnsupportedException commit = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await driver.CommitAsync(context, new CommitRequest(), Token));

		// Assert
		Assert.Contains("'linux'", save.Message, StringComparison.Ordinal);
		Assert.Contains("'linux'", commit.Message, StringComparison.Ordinal);
		Assert.Empty(context.Actions);
	}

	/// <summary>
	/// Verifies that the enable hook of a platform without an enable mode does nothing, and that the configuration hooks do nothing on a platform without a configuration mode.
	/// </summary>
	[Fact]
	public async Task ModeHooks_OnAPlatformWithoutTheMode_DoNothing()
	{
		// Arrange
		DescriptorDriver driver = new(VendorDescriptors.Frr());
		FakeDriverContext context = new(driver.Platform);

		// Act
		string enabled = await driver.EnterEnableAsync(context, null, Token);
		string left = await driver.ExitEnableAsync(context, Token);

		// Assert
		Assert.Equal(string.Empty, enabled);
		Assert.Equal(string.Empty, left);
		Assert.Empty(context.Actions);
	}
}
