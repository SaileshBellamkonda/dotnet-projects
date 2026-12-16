// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http;

using DotNet.Testcontainers.Containers;

using Xunit.Sdk;

using IContainer = DotNet.Testcontainers.Containers.IContainer;

namespace GoldBull.Integration.NetTiller.Standalone;

public sealed partial class SshTargetFixtureTests
{
	#region PollUntilAnsweredAsync

	/// <summary>
	/// Verifies the wait that the jump host fixtures use after they reload <c>sshd</c>: connection-level errors (the tunnel is not open yet, the old process still answers without
	/// forwarding) are retried until an attempt succeeds.
	/// </summary>
	[Fact]
	public async Task PollUntilAnsweredAsync_WhenTheConnectionFailsAtFirstThenWorks_RetriesAndReturnsNull()
	{
		// Arrange
		int attempts = 0;

		// Act
		string? reason = await SshTargetFixture.PollUntilAnsweredAsync(
			_ =>
			{
				attempts++;
				return Task.FromResult(attempts < 4 ? Refusal(Target(), nameof(DeviceConnectionException)) : Answer(Target()));
			},
			TimeSpan.FromSeconds(30),
			TimeSpan.FromMilliseconds(1));

		// Assert
		Assert.Null(reason);
		Assert.Equal(4, attempts);
	}

	/// <summary>
	/// Verifies that a rejected host key or a refused login ends the wait at once with the reason, after one attempt: neither can heal, and repeating a failed login until the time is up
	/// would count against the source address on OpenSSH 10.3 (the bug this guards against retried them for the whole minute).
	/// </summary>
	/// <param name="errorKind">The kind of error the attempt reports.</param>
	[Theory]
	[InlineData(nameof(DeviceHostKeyException))]
	[InlineData(nameof(DeviceAuthenticationException))]
	public async Task PollUntilAnsweredAsync_WhenTheHostKeyOrTheLoginIsRejected_StopsAfterOneAttemptWithTheReason(string errorKind)
	{
		// Arrange
		int attempts = 0;

		// Act
		string? reason = await SshTargetFixture.PollUntilAnsweredAsync(
			_ =>
			{
				attempts++;
				return Task.FromResult(Refusal(Target(), errorKind));
			},
			TimeSpan.FromSeconds(30),
			TimeSpan.FromMilliseconds(1));

		// Assert
		Assert.Equal(1, attempts);
		Assert.StartsWith($"{errorKind}: ", reason, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the wait is bounded and says what the last attempt reported when the time is up (a time limit of zero is up before the first pause, so the test does not wait).
	/// </summary>
	[Fact]
	public async Task PollUntilAnsweredAsync_WhenTheTimeIsUp_ReportsTheLastAttempt()
	{
		// Arrange
		int attempts = 0;

		// Act
		string? reason = await SshTargetFixture.PollUntilAnsweredAsync(
			_ =>
			{
				attempts++;
				return Task.FromResult(Refusal(Target(), nameof(DeviceConnectionException)));
			},
			TimeSpan.Zero,
			TimeSpan.FromMilliseconds(1));

		// Assert
		Assert.Equal(1, attempts);
		Assert.Contains("no answer within 0 s", reason, StringComparison.Ordinal);
		Assert.Contains($"{nameof(DeviceConnectionException)}: The connection failed.", reason, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an attempt that throws ends the wait with the exception named in the reason instead of propagating.
	/// </summary>
	[Fact]
	public async Task PollUntilAnsweredAsync_WhenAnAttemptThrows_ReportsItAsUnexpected()
	{
		// Act
		string? reason = await SshTargetFixture.PollUntilAnsweredAsync(
			_ => throw new InvalidOperationException("The NetTiller options are invalid."),
			TimeSpan.FromSeconds(30),
			TimeSpan.FromMilliseconds(1));

		// Assert
		Assert.Contains("failed unexpectedly", reason, StringComparison.Ordinal);
		Assert.Contains("InvalidOperationException", reason, StringComparison.Ordinal);
	}

	#endregion
}
