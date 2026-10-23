// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the rules of <see cref="NetTillerOptionsValidator"/> for the session log directory and the session pool.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerOptionsValidatorSessionTests
{
	private static readonly NetTillerOptionsValidator _validator = new();

	private static ValidateOptionsResult Validate(Action<NetTillerOptions>? configure = null, string? name = null)
	{
		NetTillerOptions options = new();
		configure?.Invoke(options);
		return _validator.Validate(name, options);
	}

	private static string[] FailuresOf(ValidateOptionsResult result) => [.. result.Failures ?? []];

	/// <summary>
	/// Verifies that the options the client starts with, which turn the pool off, are valid.
	/// </summary>
	[Fact]
	public void Validate_WithTheDefaultPool_Succeeds()
	{
		// Act
		ValidateOptionsResult result = Validate();

		// Assert
		Assert.True(result.Succeeded);
	}

	/// <summary>
	/// Verifies that an absolute session log directory is valid.
	/// </summary>
	[Fact]
	public void Validate_WithAnAbsoluteSessionLogDirectory_Succeeds()
	{
		// Act
		ValidateOptionsResult result = Validate(static o => o.SessionLogDirectory = Path.Combine(Path.GetTempPath(), "nettiller-logs"));

		// Assert
		Assert.True(result.Succeeded);
	}

	/// <summary>
	/// Verifies that a relative session log directory is refused: the transcript sink writes only below an absolute directory, and a relative one would follow the working directory of the process.
	/// </summary>
	[Theory]
	[InlineData("logs")]
	[InlineData("./logs")]
	[InlineData("../logs")]
	public void Validate_WithARelativeSessionLogDirectory_Fails(string directory)
	{
		// Act
		ValidateOptionsResult result = Validate(o => o.SessionLogDirectory = directory);

		// Assert
		Assert.Equal("SessionLogDirectory must be an absolute directory path.", Assert.Single(FailuresOf(result)));
	}

	/// <summary>
	/// Verifies that a session log directory with a NUL character is refused.
	/// </summary>
	[Fact]
	public void Validate_WithANulInTheSessionLogDirectory_Fails()
	{
		// Act
		ValidateOptionsResult result = Validate(static o => o.SessionLogDirectory = Path.Combine(Path.GetTempPath(), "a\0b"));

		// Assert
		Assert.Equal("SessionLogDirectory must be an absolute directory path.", Assert.Single(FailuresOf(result)));
	}

	/// <summary>
	/// Verifies that every problem of the session pool options is reported, each naming its member.
	/// </summary>
	[Fact]
	public void Validate_WithBadSessionPoolOptions_ReportsEachProblem()
	{
		// Act
		ValidateOptionsResult result = Validate(static o =>
		{
			o.SessionPoolMaxIdleSessions = 0;
			o.SessionPoolIdleTimeout = TimeSpan.Zero;
			o.SessionPoolMaxLifetime = TimeSpan.FromDays(2);
		});

		// Assert
		string[] failures = FailuresOf(result);
		Assert.Equal(3, failures.Length);
		Assert.All(failures, static failure => Assert.StartsWith("SessionPool", failure, StringComparison.Ordinal));
		Assert.Contains(failures, static failure => failure.StartsWith("SessionPoolMaxIdleSessions ", StringComparison.Ordinal));
		Assert.Contains(failures, static failure => failure.StartsWith("SessionPoolIdleTimeout ", StringComparison.Ordinal));
		Assert.Contains(failures, static failure => failure.StartsWith("SessionPoolMaxLifetime ", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the options are valid at the edges of their ranges.
	/// </summary>
	[Fact]
	public void Validate_WithTheLimitsOfTheRanges_Succeeds()
	{
		// Act
		ValidateOptionsResult result = Validate(static o =>
		{
			o.SessionPoolEnabled = true;
			o.SessionPoolMaxIdleSessions = 256;
			o.SessionPoolIdleTimeout = TimeSpan.FromSeconds(1);
			o.SessionPoolMaxLifetime = TimeSpan.FromHours(24);
		});

		// Assert
		Assert.True(result.Succeeded, string.Join("; ", FailuresOf(result)));
	}
}
