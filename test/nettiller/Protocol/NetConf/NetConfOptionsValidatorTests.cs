// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// Tests of the validator of <see cref="NetConfOptions"/>. The limits are a design of GoldBull; no specification sets them.
/// </summary>
public sealed class NetConfOptionsValidatorTests
{
	private static ValidateOptionsResult Validate(NetConfOptions options, string? name = null) => new NetConfOptionsValidator().Validate(name, options);

	/// <summary>
	/// Verifies the defaults, and that they are valid.
	/// </summary>
	[Fact]
	public void Validate_OfTheDefaults_Succeeds()
	{
		// Arrange
		NetConfOptions options = new();

		// Act
		ValidateOptionsResult result = Validate(options);

		// Assert
		Assert.True(result.Succeeded);
		Assert.Equal(TimeSpan.FromSeconds(30), options.RequestTimeout);
		Assert.Equal(TimeSpan.FromSeconds(10), options.HelloTimeout);
		Assert.Equal(8 * 1024 * 1024, options.MaxMessageBytes);
		Assert.Equal(TimeSpan.FromMinutes(5), options.SessionIdleTimeout);
	}

	/// <summary>
	/// Verifies that each timeout has to be more than zero and at most one hour.
	/// </summary>
	/// <param name="seconds">The timeout, in seconds.</param>
	/// <param name="valid">Whether the value is accepted.</param>
	[Theory]
	[InlineData(-1, false)]
	[InlineData(0, false)]
	[InlineData(1, true)]
	[InlineData(3600, true)]
	[InlineData(3601, false)]
	public void Validate_OfATimeout_AcceptsMoreThanZeroAndAtMostOneHour(int seconds, bool valid)
	{
		TimeSpan value = TimeSpan.FromSeconds(seconds);
		(string Member, NetConfOptions Options)[] cases =
		[
			(nameof(NetConfOptions.RequestTimeout), new() { RequestTimeout = value }),
			(nameof(NetConfOptions.HelloTimeout), new() { HelloTimeout = value }),
			(nameof(NetConfOptions.SessionIdleTimeout), new() { SessionIdleTimeout = value }),
		];

		foreach ((string member, NetConfOptions options) in cases)
		{
			// Act
			ValidateOptionsResult result = Validate(options);

			// Assert
			Assert.Equal(valid, result.Succeeded);
			if (!valid)
			{
				Assert.StartsWith(member, Assert.Single(result.Failures!), StringComparison.Ordinal);
			}
		}
	}

	/// <summary>
	/// Verifies that the idle time of a session is at least one second, the least that the pool takes.
	/// </summary>
	[Fact]
	public void Validate_OfASessionIdleTimeoutUnderASecond_Fails()
	{
		// Act
		ValidateOptionsResult result = Validate(new() { SessionIdleTimeout = TimeSpan.FromMilliseconds(999) });

		// Assert
		Assert.StartsWith(nameof(NetConfOptions.SessionIdleTimeout), Assert.Single(result.Failures!), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the size of a message has to be positive and at most the ceiling.
	/// </summary>
	/// <param name="bytes">The size.</param>
	/// <param name="valid">Whether the value is accepted.</param>
	[Theory]
	[InlineData(-1, false)]
	[InlineData(0, false)]
	[InlineData(1, true)]
	[InlineData(NetConfOptions.MAX_MESSAGE_BYTES_CEILING, true)]
	[InlineData(NetConfOptions.MAX_MESSAGE_BYTES_CEILING + 1, false)]
	public void Validate_OfMaxMessageBytes_AcceptsOneToTheCeiling(int bytes, bool valid)
	{
		// Act
		ValidateOptionsResult result = Validate(new() { MaxMessageBytes = bytes });

		// Assert
		Assert.Equal(valid, result.Succeeded);
	}

	/// <summary>
	/// Verifies that every problem is reported at once and names the credential domain.
	/// </summary>
	[Fact]
	public void Validate_WithSeveralProblems_ReportsAllOfThemForTheDomain()
	{
		// Arrange
		NetConfOptions options = new() { RequestTimeout = TimeSpan.Zero, HelloTimeout = TimeSpan.Zero, MaxMessageBytes = 0, SessionIdleTimeout = TimeSpan.Zero };

		// Act
		ValidateOptionsResult result = Validate(options, "lab");

		// Assert
		Assert.Equal(4, result.Failures!.Count());
		Assert.All(result.Failures!, static failure => Assert.StartsWith("[lab] ", failure, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a missing instance fails.
	/// </summary>
	[Fact]
	public void Validate_OfNull_Fails() => Assert.True(Validate(null!).Failed);
}
