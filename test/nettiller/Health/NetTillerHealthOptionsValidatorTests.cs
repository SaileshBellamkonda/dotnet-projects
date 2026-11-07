// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Health;

/// <summary>
/// Tests of <see cref="NetTillerHealthOptions"/> and its validator: the defaults, every limit, and that a message names the option and never its value.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerHealthOptionsValidatorTests
{
	private static readonly NetTillerHealthOptionsValidator _validator = new();

	private static ValidateOptionsResult Validate(Action<NetTillerHealthOptions>? configure = null, string? name = null)
	{
		NetTillerHealthOptions options = new();
		configure?.Invoke(options);
		return _validator.Validate(name, options);
	}

	private static string[] FailuresOf(ValidateOptionsResult result) => [.. result.Failures ?? []];

	private static void Set(NetTillerHealthOptions options, string option, long value)
	{
		switch (option)
		{
			case nameof(NetTillerHealthOptions.Window): options.Window = TimeSpan.FromSeconds(value); break;
			case nameof(NetTillerHealthOptions.GateStallAfter): options.GateStallAfter = TimeSpan.FromSeconds(value); break;
			case nameof(NetTillerHealthOptions.SessionsInUseLimit): options.SessionsInUseLimit = (int)value; break;
			case nameof(NetTillerHealthOptions.PoolMinimumReuses): options.PoolMinimumReuses = (int)value; break;
			case nameof(NetTillerHealthOptions.PoolFailureDegradedPercent): options.PoolFailureDegradedPercent = (int)value; break;
			case nameof(NetTillerHealthOptions.PoolFailureUnhealthyPercent): options.PoolFailureUnhealthyPercent = (int)value; break;
			case nameof(NetTillerHealthOptions.LeaseWaitersDegradedAt): options.LeaseWaitersDegradedAt = (int)value; break;
			case nameof(NetTillerHealthOptions.LeaseBusyDegradedAt): options.LeaseBusyDegradedAt = (int)value; break;
			case nameof(NetTillerHealthOptions.LeaseBusyUnhealthyAt): options.LeaseBusyUnhealthyAt = (int)value; break;
			case nameof(NetTillerHealthOptions.LeaseLostDegradedAt): options.LeaseLostDegradedAt = (int)value; break;
			case nameof(NetTillerHealthOptions.LeaseLostUnhealthyAt): options.LeaseLostUnhealthyAt = (int)value; break;
			case nameof(NetTillerHealthOptions.AbandonedClosesDegradedAt): options.AbandonedClosesDegradedAt = (int)value; break;
			case nameof(NetTillerHealthOptions.AbandonedClosesUnhealthyAt): options.AbandonedClosesUnhealthyAt = (int)value; break;
			case nameof(NetTillerHealthOptions.DomainDegradedAfter): options.DomainDegradedAfter = TimeSpan.FromSeconds(value); break;
			case nameof(NetTillerHealthOptions.DomainUnhealthyAfter): options.DomainUnhealthyAfter = TimeSpan.FromSeconds(value); break;
			default: throw new ArgumentOutOfRangeException(nameof(option), option, "Unknown option.");
		}
	}

	/// <summary>
	/// Verifies that the defaults are valid.
	/// </summary>
	[Fact]
	public void Validate_WithTheDefaults_Succeeds()
	{
		// Act
		ValidateOptionsResult result = Validate();

		// Assert
		Assert.True(result.Succeeded);
	}

	/// <summary>
	/// Verifies the limits themselves: each value at the edge of its range is valid.
	/// </summary>
	/// <param name="option">The option.</param>
	/// <param name="value">The value; seconds for a time.</param>
	[Theory]
	[InlineData("Window", 10)]
	[InlineData("Window", 3600)]
	[InlineData("GateStallAfter", 60)]
	[InlineData("GateStallAfter", 86400)]
	[InlineData("SessionsInUseLimit", 1)]
	[InlineData("PoolMinimumReuses", 1)]
	[InlineData("PoolFailureDegradedPercent", 1)]
	[InlineData("PoolFailureDegradedPercent", 75)]
	[InlineData("PoolFailureUnhealthyPercent", 25)]
	[InlineData("PoolFailureUnhealthyPercent", 100)]
	[InlineData("LeaseWaitersDegradedAt", 1)]
	[InlineData("LeaseBusyDegradedAt", 25)]
	[InlineData("LeaseBusyUnhealthyAt", 1)]
	[InlineData("LeaseLostDegradedAt", 3)]
	[InlineData("LeaseLostUnhealthyAt", 1)]
	[InlineData("AbandonedClosesDegradedAt", 10)]
	[InlineData("AbandonedClosesUnhealthyAt", 1)]
	[InlineData("DomainDegradedAfter", 1)]
	[InlineData("DomainDegradedAfter", 900)]
	[InlineData("DomainUnhealthyAfter", 300)]
	[InlineData("DomainUnhealthyAfter", 2592000)]
	public void Validate_WithAValueAtTheEdgeOfItsRange_Succeeds(string option, long value)
	{
		// Act
		ValidateOptionsResult result = Validate(o => Set(o, option, value));

		// Assert
		Assert.True(result.Succeeded, string.Join(' ', FailuresOf(result)));
	}

	/// <summary>
	/// Verifies that a value outside its range is refused with a message that names the option and its limits.
	/// </summary>
	/// <param name="option">The option.</param>
	/// <param name="value">The value; seconds for a time.</param>
	/// <param name="expected">The message.</param>
	[Theory]
	[InlineData("Window", 9, "Window must be from 10 seconds to 1 hour.")]
	[InlineData("Window", 3601, "Window must be from 10 seconds to 1 hour.")]
	[InlineData("GateStallAfter", 59, "GateStallAfter must be from 1 minute to 24 hours.")]
	[InlineData("GateStallAfter", 86401, "GateStallAfter must be from 1 minute to 24 hours.")]
	[InlineData("SessionsInUseLimit", 0, "SessionsInUseLimit must be at least 1, or unset.")]
	[InlineData("PoolMinimumReuses", 0, "PoolMinimumReuses must be at least 1.")]
	[InlineData("PoolFailureDegradedPercent", 0, "PoolFailureDegradedPercent must be from 1 to 100.")]
	[InlineData("PoolFailureUnhealthyPercent", 24, "PoolFailureUnhealthyPercent must be from PoolFailureDegradedPercent to 100.")]
	[InlineData("PoolFailureUnhealthyPercent", 101, "PoolFailureUnhealthyPercent must be from PoolFailureDegradedPercent to 100.")]
	[InlineData("LeaseWaitersDegradedAt", 0, "LeaseWaitersDegradedAt must be at least 1.")]
	[InlineData("LeaseBusyDegradedAt", 0, "LeaseBusyDegradedAt must be at least 1.")]
	[InlineData("LeaseBusyUnhealthyAt", 0, "LeaseBusyUnhealthyAt must be at least LeaseBusyDegradedAt.")]
	[InlineData("LeaseLostDegradedAt", 0, "LeaseLostDegradedAt must be at least 1.")]
	[InlineData("LeaseLostUnhealthyAt", 0, "LeaseLostUnhealthyAt must be at least LeaseLostDegradedAt.")]
	[InlineData("AbandonedClosesDegradedAt", 0, "AbandonedClosesDegradedAt must be at least 1.")]
	[InlineData("AbandonedClosesUnhealthyAt", 0, "AbandonedClosesUnhealthyAt must be at least AbandonedClosesDegradedAt.")]
	[InlineData("DomainDegradedAfter", 0, "DomainDegradedAfter must be from 1 second to 30 days.")]
	[InlineData("DomainUnhealthyAfter", 299, "DomainUnhealthyAfter must be from DomainDegradedAfter to 30 days.")]
	[InlineData("DomainUnhealthyAfter", 2592001, "DomainUnhealthyAfter must be from DomainDegradedAfter to 30 days.")]
	public void Validate_WithAValueOutsideItsRange_Fails(string option, long value, string expected)
	{
		// Act
		ValidateOptionsResult result = Validate(o => Set(o, option, value));

		// Assert
		Assert.Contains(expected, FailuresOf(result));
	}

	/// <summary>
	/// Verifies that a time beyond the longest degraded limit is refused for the degraded option too, together with the unhealthy limit it would pass.
	/// </summary>
	[Fact]
	public void Validate_WithADegradedTimeBeyondThirtyDays_Fails()
	{
		// Act
		ValidateOptionsResult result = Validate(static o => o.DomainDegradedAfter = TimeSpan.FromDays(31));

		// Assert
		Assert.Contains("DomainDegradedAfter must be from 1 second to 30 days.", FailuresOf(result));
	}

	/// <summary>
	/// Verifies that every problem is reported at once.
	/// </summary>
	[Fact]
	public void Validate_WithSeveralProblems_ReportsThemAll()
	{
		// Act
		ValidateOptionsResult result = Validate(static o =>
		{
			o.Window = TimeSpan.Zero;
			o.PoolMinimumReuses = 0;
			o.LeaseWaitersDegradedAt = 0;
		});

		// Assert
		Assert.Equal(3, FailuresOf(result).Length);
	}

	/// <summary>
	/// Verifies that a message names the option and its limits and never the value that was refused.
	/// </summary>
	[Fact]
	public void Validate_NeverPutsTheRefusedValueInAMessage()
	{
		// Act
		ValidateOptionsResult result = Validate(static o =>
		{
			o.Window = TimeSpan.FromSeconds(31337);
			o.PoolFailureDegradedPercent = 4242;
			o.LeaseWaitersDegradedAt = -777;
		});

		// Assert
		string all = string.Join(' ', FailuresOf(result));
		Assert.DoesNotContain("31337", all, StringComparison.Ordinal);
		Assert.DoesNotContain("4242", all, StringComparison.Ordinal);
		Assert.DoesNotContain("777", all, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the messages of a keyed credential domain carry the key, and those of the default domain do not.
	/// </summary>
	[Fact]
	public void Validate_ForAKeyedDomain_PrefixesTheMessagesWithTheKey()
	{
		// Act
		string[] keyed = FailuresOf(Validate(static o => o.PoolMinimumReuses = 0, "lab"));
		string[] unnamed = FailuresOf(Validate(static o => o.PoolMinimumReuses = 0, Options.DefaultName));

		// Assert
		Assert.Equal("[lab] PoolMinimumReuses must be at least 1.", Assert.Single(keyed));
		Assert.Equal("PoolMinimumReuses must be at least 1.", Assert.Single(unnamed));
	}

	/// <summary>
	/// Verifies that missing options are refused.
	/// </summary>
	[Fact]
	public void Validate_WithoutOptions_Fails()
	{
		// Act
		ValidateOptionsResult result = _validator.Validate(null, null!);

		// Assert
		Assert.Equal("NetTillerHealthOptions instance is null.", Assert.Single(FailuresOf(result)));
	}
}
