// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Tests of <see cref="SessionPoolOptions"/>: the pool is off by default, and the rules report a member and never a value.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SessionPoolOptionsTests
{
	/// <summary>
	/// Verifies that the pool is off by default and that the defaults are valid.
	/// </summary>
	[Fact]
	public void Defaults_AreOffAndValid()
	{
		// Arrange
		SessionPoolOptions options = new();

		// Act
		IReadOnlyList<string> problems = options.Validate();

		// Assert
		Assert.False(options.Enabled);
		Assert.Equal(8, options.MaxIdleSessions);
		Assert.Equal(TimeSpan.FromMinutes(1), options.IdleTimeout);
		Assert.Equal(TimeSpan.FromMinutes(15), options.MaxLifetime);
		Assert.Empty(problems);
	}

	/// <summary>
	/// Verifies that the limits are inclusive.
	/// </summary>
	[Fact]
	public void Validate_AtTheLimits_ReportsNothing()
	{
		// Arrange
		SessionPoolOptions low = new() { MaxIdleSessions = 1, IdleTimeout = TimeSpan.FromSeconds(1), MaxLifetime = TimeSpan.FromSeconds(1) };
		SessionPoolOptions high = new() { MaxIdleSessions = 256, IdleTimeout = TimeSpan.FromHours(24), MaxLifetime = TimeSpan.FromHours(24) };

		// Act
		IReadOnlyList<string> problems = [.. low.Validate(), .. high.Validate()];

		// Assert
		Assert.Empty(problems);
	}

	/// <summary>
	/// Verifies that each rule reports the member it checks.
	/// </summary>
	/// <param name="idle">The most idle sessions.</param>
	/// <param name="idleSeconds">The idle timeout in seconds.</param>
	/// <param name="lifetimeSeconds">The lifetime in seconds.</param>
	/// <param name="expected">The member that is reported.</param>
	[Theory]
	[InlineData(0, 60, 900, "SessionPoolMaxIdleSessions")]
	[InlineData(257, 60, 900, "SessionPoolMaxIdleSessions")]
	[InlineData(8, 0, 900, "SessionPoolIdleTimeout")]
	[InlineData(8, 86_401, 90_000, "SessionPoolIdleTimeout")]
	[InlineData(8, 60, 0, "SessionPoolMaxLifetime")]
	[InlineData(8, 60, 59, "SessionPoolMaxLifetime")]
	[InlineData(8, 60, 86_401, "SessionPoolMaxLifetime")]
	public void Validate_WithAValueOutOfRange_ReportsTheMember(int idle, int idleSeconds, int lifetimeSeconds, string expected)
	{
		// Arrange
		SessionPoolOptions options = new() { MaxIdleSessions = idle, IdleTimeout = TimeSpan.FromSeconds(idleSeconds), MaxLifetime = TimeSpan.FromSeconds(lifetimeSeconds) };

		// Act
		IReadOnlyList<string> problems = options.Validate();

		// Assert
		Assert.Contains(problems, problem => problem.StartsWith(expected + " ", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the options of the client build settings with the same defaults, so the pool stays off unless it is switched on.
	/// </summary>
	[Fact]
	public void ToSessionPoolOptions_WithTheDefaults_BuildsTheDefaultSettings()
	{
		// Arrange
		NetTillerOptions options = new();

		// Act
		SessionPoolOptions settings = options.ToSessionPoolOptions();

		// Assert
		Assert.False(settings.Enabled);
		Assert.Equal(8, settings.MaxIdleSessions);
		Assert.Equal(TimeSpan.FromMinutes(1), settings.IdleTimeout);
		Assert.Equal(TimeSpan.FromMinutes(15), settings.MaxLifetime);
	}

	/// <summary>
	/// Verifies that every option of the client reaches the settings.
	/// </summary>
	[Fact]
	public void ToSessionPoolOptions_CarriesEveryOption()
	{
		// Arrange
		NetTillerOptions options = new()
		{
			SessionPoolEnabled = true,
			SessionPoolMaxIdleSessions = 3,
			SessionPoolIdleTimeout = TimeSpan.FromSeconds(30),
			SessionPoolMaxLifetime = TimeSpan.FromMinutes(10),
		};

		// Act
		SessionPoolOptions settings = options.ToSessionPoolOptions();

		// Assert
		Assert.True(settings.Enabled);
		Assert.Equal(3, settings.MaxIdleSessions);
		Assert.Equal(TimeSpan.FromSeconds(30), settings.IdleTimeout);
		Assert.Equal(TimeSpan.FromMinutes(10), settings.MaxLifetime);
	}
}
