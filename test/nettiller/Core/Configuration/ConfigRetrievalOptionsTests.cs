// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Unit tests for <see cref="ConfigRetrievalOptions"/>: the command must be a single line without control characters, and the read timeout must be positive.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigRetrievalOptionsTests
{
	#region Command

	/// <summary>
	/// Verifies that ordinary single-line commands, including pipes and quotes, are accepted and kept as given.
	/// </summary>
	/// <param name="command">The command.</param>
	[Theory]
	[InlineData("show running-config")]
	[InlineData("show running-config | section bgp")]
	[InlineData("cat /etc/ssh/sshd_config")]
	[InlineData("display current-configuration")]
	[InlineData("grep -v '^#' /etc/hosts")]
	[InlineData("  show version  ")]
	public void Command_SingleLine_IsAccepted(string command)
	{
		// Act
		ConfigRetrievalOptions options = new() { Command = command };

		// Assert
		Assert.Equal(command, options.Command);
	}

	/// <summary>
	/// Verifies that a command with a line break (which would send a second command), a tab, an escape sequence, or another control character is rejected before it can reach a device.
	/// </summary>
	/// <param name="command">The command.</param>
	[Theory]
	[InlineData("show running-config\nreload")]
	[InlineData("show running-config\r\nreload")]
	[InlineData("show running-config\r")]
	[InlineData("\nshow running-config")]
	[InlineData("show\trunning-config")]
	[InlineData("show running-config\u001b[2J")]
	[InlineData("show running-config\0")]
	[InlineData("show running-config\u0085reload")]
	public void Command_WithAControlCharacter_IsRejected(string command)
	{
		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => new ConfigRetrievalOptions { Command = command });

		// Assert
		Assert.DoesNotContain("reload", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an empty or white-space command is rejected (null is how to ask for the driver's command).
	/// </summary>
	/// <param name="command">The command.</param>
	[Theory]
	[InlineData("")]
	[InlineData(" ")]
	public void Command_EmptyOrWhiteSpace_IsRejected(string command)
	{
		// Act & Assert
		Assert.Throws<ArgumentException>(() => new ConfigRetrievalOptions { Command = command });
	}

	/// <summary>
	/// Verifies that the defaults ask for the driver's command and limit, and that a <see langword="null"/> command is accepted.
	/// </summary>
	[Fact]
	public void Defaults_UseTheDriversCommandAndLimit()
	{
		// Act
		ConfigRetrievalOptions options = new() { Command = null };

		// Assert
		Assert.Null(options.Command);
		Assert.Null(options.ReadTimeout);
		Assert.Null(new ConfigRetrievalOptions().Command);
	}

	#endregion

	#region ReadTimeout

	/// <summary>
	/// Verifies that a positive read timeout is accepted.
	/// </summary>
	[Fact]
	public void ReadTimeout_Positive_IsAccepted()
	{
		// Act
		ConfigRetrievalOptions options = new() { ReadTimeout = TimeSpan.FromSeconds(30) };

		// Assert
		Assert.Equal(TimeSpan.FromSeconds(30), options.ReadTimeout);
	}

	/// <summary>
	/// Verifies that a zero or negative read timeout is rejected.
	/// </summary>
	/// <param name="seconds">The read timeout in seconds.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	public void ReadTimeout_ZeroOrNegative_IsRejected(int seconds)
	{
		// Act & Assert
		Assert.Throws<ArgumentOutOfRangeException>(() => new ConfigRetrievalOptions { ReadTimeout = TimeSpan.FromSeconds(seconds) });
	}

	#endregion
}
