// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the descriptors of the generic platform and of the Linux platform (which the registry of the umbrella verbs holds), the drivers made of them, and their place in that registry.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PlatformDescriptorsTests
{
	/// <summary>
	/// Verifies that the built-in descriptors have no validation problem.
	/// </summary>
	[Fact]
	public void BuiltInDescriptors_Validate()
	{
		// Arrange
		// Act
		IReadOnlyList<PlatformViolation> linux = LinuxShell.Descriptor.Validate();
		IReadOnlyList<PlatformViolation> generic = GenericPlatform.Descriptor.Validate();

		// Assert
		Assert.Empty(linux);
		Assert.Empty(generic);
	}

	/// <summary>
	/// Verifies the facts about Linux that the engine relies on: the prompts, sudo as the privileged and configuration mode, and no save, commit model or error pattern.
	/// </summary>
	[Fact]
	public void LinuxDescriptor_DescribesAShellWithSudo()
	{
		// Arrange
		PlatformDescriptor linux = LinuxShell.Descriptor;

		// Act
		// Assert
		Assert.Equal("linux", linux.Name);
		Assert.Equal(["$", "#"], linux.Prompt.Terminators);
		Assert.True(linux.Prompt.RebaseOnModeChange);
		Assert.True(linux.Terminal.RemovesEscapeSequences);
		Assert.Equal("exit", linux.Terminal.LogoutCommand);
		Assert.Equal("sudo -s", linux.Enable?.Command);
		Assert.Equal("exit", linux.Enable?.ExitCommand);
		Assert.True(linux.Config?.IsEnableMode);
		Assert.Equal(CommitModel.Immediate, linux.Commit.Model);
		Assert.Null(linux.Save);
		Assert.Empty(linux.ErrorPatterns);
		Assert.Empty(linux.Setup);
		Assert.Equal([TransportLoginStyle.TransportAuthenticated], linux.AcceptedLogins);
	}

	/// <summary>
	/// Verifies that the root prompt rule asks for a non-blank character before the hash, so the fragment of a sudo lecture that ends in an indented hash is not a root prompt.
	/// </summary>
	[Theory]
	[InlineData("root@host:/#", PlatformMode.Enable)]
	[InlineData("root@host:~# ", PlatformMode.Enable)]
	[InlineData("#", PlatformMode.Enable)]
	[InlineData("user@host:~$ ", PlatformMode.User)]
	[InlineData("We trust you have received the usual lecture\r\n    #", PlatformMode.User)]
	public void LinuxDescriptor_ReadsTheModeFromThePrompt(string prompt, PlatformMode expected)
	{
		// Arrange
		PlatformDescriptor linux = LinuxShell.Descriptor;

		// Act
		PlatformMode mode = PlatformMode.User;
		foreach (ModeRule rule in linux.Prompt.Modes)
		{
			if (Regex.IsMatch(prompt, rule.Pattern, rule.Options, TimeSpan.FromSeconds(2)))
			{
				mode = rule.Mode;
				break;
			}
		}

		// Assert
		Assert.Equal(expected, mode);
	}

	/// <summary>
	/// Verifies that the password request of sudo is recognised only at the end of a line, with any capitalisation.
	/// </summary>
	[Theory]
	[InlineData("[sudo] password for user: ", true)]
	[InlineData("Password:", true)]
	[InlineData("some text\r\n[sudo] password for user: ", true)]
	[InlineData("the password policy: is documented here\r\nmore text", false)]
	public void LinuxDescriptor_RecognisesThePasswordRequest(string text, bool expected)
	{
		// Arrange
		EnableSpec enable = LinuxShell.Descriptor.Enable!;

		// Act
		bool matched = Regex.IsMatch(text, enable.SecretPattern, enable.SecretPatternOptions, TimeSpan.FromSeconds(2));

		// Assert
		Assert.Equal(expected, matched);
	}

	/// <summary>
	/// Verifies that the generic descriptor has a prompt that accepts the common terminators, and no modes, setup, configuration, save, or logout.
	/// </summary>
	[Fact]
	public void GenericDescriptor_DescribesADeviceWithOnlyAPrompt()
	{
		// Arrange
		PlatformDescriptor generic = GenericPlatform.Descriptor;

		// Act
		// Assert
		Assert.Equal("generic", generic.Name);
		Assert.Equal(string.Empty, generic.Terminal.LogoutCommand);
		Assert.Empty(generic.Prompt.Modes);
		Assert.Empty(generic.Setup);
		Assert.Null(generic.Enable);
		Assert.Null(generic.Config);
		Assert.Null(generic.Save);
		Assert.Equal(CommitModel.None, generic.Commit.Model);
		Assert.All(["host#", "host> ", "user@host:~$", "host%"], prompt => Assert.Matches(generic.Prompt.Pattern!, prompt));
		Assert.DoesNotMatch(generic.Prompt.Pattern!, "login:");
	}

	/// <summary>
	/// Verifies that the default registry serves the generic and Linux drivers under their names, in any case, and a new instance for every session.
	/// </summary>
	[Fact]
	public void DefaultRegistry_ServesGenericAndLinux()
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		DeviceDriver generic = registry.Resolve("generic");
		DeviceDriver genericUpper = registry.Resolve("GENERIC");
		DeviceDriver linux = registry.Resolve("linux");
		DeviceDriver linuxAgain = registry.Resolve("linux");
		DeviceDriver linuxUpper = registry.Resolve("LINUX");

		// Assert
		Assert.Equal("TerminalServerDriver", generic.GetType().Name);
		Assert.Equal("TerminalServerDriver", genericUpper.GetType().Name);
		Assert.Equal("LinuxDriver", linux.GetType().Name);
		Assert.Equal("LinuxDriver", linuxUpper.GetType().Name);
		Assert.Equal("GoldBull.NetTiller.Drivers.Linux", linux.GetType().Assembly.GetName().Name);
		Assert.NotSame(linux, linuxAgain);
		Assert.True(registry.IsSupported("generic"));
		Assert.False(registry.IsSupported("linux_telnet"));
	}

	/// <summary>
	/// Verifies that the Linux driver reads its capabilities from the descriptor and keeps the sudo failure text.
	/// </summary>
	[Fact]
	public void LinuxDriver_ReadsItsCapabilitiesFromTheDescriptor()
	{
		// Arrange
		DeviceDriver driver = TestRegistries.Build(static drivers => drivers.UpdateLinuxDriver(static options => options.RunningConfigCommand = "cat /etc/hostname")).Resolve("linux");

		// Act
		// Assert
		Assert.False(driver.SupportsCommit);
		Assert.False(driver.RequiresCommitToPersist);
		Assert.True(driver.SupportsConfigMode);
		Assert.True(driver.SupportsEnableMode);
		Assert.Equal(string.Empty, driver.DefaultErrorPattern);
		Assert.Equal("linux", driver.GetTemplatePlatform("linux"));
		Assert.Equal("cat /etc/hostname", driver.GetConfigCommand(ConfigSource.Running));
		Assert.Null(driver.GetConfigCommand(ConfigSource.Startup));
	}
}
