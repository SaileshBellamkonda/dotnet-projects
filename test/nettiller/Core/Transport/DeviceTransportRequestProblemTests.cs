// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Transport;

/// <summary>
/// Tests of <see cref="DeviceTransportRequest.Validate"/> on a request whose members are all wrong, so that every problem is reported at once and names its member.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceTransportRequestProblemTests
{
	/// <summary>
	/// Verifies that each wrong member gets one message of its own, in the order of the members, and that no message carries a value.
	/// </summary>
	[Fact]
	public void Validate_WithEveryMemberWrong_ReportsEveryProblem()
	{
		// Arrange
		DeviceTransportRequest request = new()
		{
			Host = " ",
			Port = 70000,
			DeviceType = string.Empty,
			Password = "fake-secret",
			ConnectionTimeout = TimeSpan.Zero,
			SessionCloseTimeout = TimeSpan.Zero,
			MaxBufferedOutputLength = 0,
			Encoding = null!,
			TerminalType = " ",
			TerminalColumns = 0,
			TerminalRows = 0,
			TimeProvider = null!,
		};

		// Act
		IReadOnlyList<string> problems = request.Validate();

		// Assert
		Assert.Equal(
			[
				"Host: must not be empty.",
				"Port: must be from 1 to 65535.",
				"DeviceType: must not be empty.",
				"ConnectionTimeout: must be positive.",
				"SessionCloseTimeout: must be positive.",
				"MaxBufferedOutputLength: must be at least 1.",
				"Encoding: must not be null.",
				"TerminalType: must not be empty.",
				"TerminalColumns: must be at least 1.",
				"TerminalRows: must be at least 1.",
				"TimeProvider: must not be null.",
			],
			problems);
		Assert.Equal("DeviceTransportRequest { redacted }", request.ToString());
	}
}
