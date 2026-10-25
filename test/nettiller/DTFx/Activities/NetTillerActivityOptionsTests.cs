// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx.Activities.Internal;

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// Unit tests for <see cref="NetTillerActivityOptions"/> defaults and <see cref="NetTillerActivityOptionsValidator"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerActivityOptionsTests
{
	private static readonly NetTillerActivityOptionsValidator _validator = new();

	#region Defaults

	/// <summary>
	/// Verifies the documented default values.
	/// </summary>
	[Fact]
	public void Defaults_MatchDocumentedValues()
	{
		// Act
		NetTillerActivityOptions options = new();

		// Assert
		Assert.Equal(TimeSpan.FromMinutes(5), options.ActivityTimeout);
		Assert.Equal(65_536, options.MaxOutputLength);
		Assert.Equal(262_144, options.MaxBatchOutputLength);
		Assert.Equal(10_000, options.MaxParsedRecords);
		Assert.Equal(1_048_576, options.MaxParsedLength);
		Assert.Equal(1_048_576, options.MaxConfigLength);
		Assert.Equal(65_536, options.MaxInlineTransferBytes);
		Assert.Equal(500, options.MaxCommandsPerRequest);
		Assert.False(options.AllowRequestConnectionOverride);
	}

	#endregion

	#region Validate

	/// <summary>
	/// Verifies that the default options are valid, for the unnamed instance and for a named one.
	/// </summary>
	[Theory]
	[InlineData(null)]
	[InlineData("prod-core")]
	public void Validate_DefaultOptions_Succeeds(string? name)
	{
		// Act
		ValidateOptionsResult result = _validator.Validate(name, new NetTillerActivityOptions());

		// Assert
		Assert.True(result.Succeeded);
	}

	/// <summary>
	/// Verifies that each out-of-range value is rejected and named in the failure.
	/// </summary>
	[Theory]
	[InlineData("ActivityTimeout", "00:00:00")]
	[InlineData("ActivityTimeout", "-00:00:01")]
	[InlineData("ActivityTimeout", "1.00:00:01")]
	[InlineData("MaxOutputLength", "0")]
	[InlineData("MaxOutputLength", "4194305")]
	[InlineData("MaxBatchOutputLength", "0")]
	[InlineData("MaxBatchOutputLength", "-1")]
	[InlineData("MaxBatchOutputLength", "16777217")]
	[InlineData("MaxParsedRecords", "0")]
	[InlineData("MaxParsedRecords", "-1")]
	[InlineData("MaxParsedRecords", "1000001")]
	[InlineData("MaxParsedLength", "0")]
	[InlineData("MaxParsedLength", "-1")]
	[InlineData("MaxParsedLength", "16777217")]
	[InlineData("MaxConfigLength", "0")]
	[InlineData("MaxConfigLength", "-1")]
	[InlineData("MaxConfigLength", "4194305")]
	[InlineData("MaxInlineTransferBytes", "-1")]
	[InlineData("MaxInlineTransferBytes", "1048577")]
	[InlineData("MaxCommandsPerRequest", "0")]
	[InlineData("MaxCommandsPerRequest", "10001")]
	public void Validate_OutOfRangeValue_Fails(string property, string value)
	{
		// Arrange
		NetTillerActivityOptions options = new();
		switch (property)
		{
			case "ActivityTimeout":
				options.ActivityTimeout = TimeSpan.Parse(value, CultureInfo.InvariantCulture);
				break;
			case "MaxOutputLength":
				options.MaxOutputLength = int.Parse(value, CultureInfo.InvariantCulture);
				break;
			case "MaxBatchOutputLength":
				options.MaxBatchOutputLength = int.Parse(value, CultureInfo.InvariantCulture);
				break;
			case "MaxParsedRecords":
				options.MaxParsedRecords = int.Parse(value, CultureInfo.InvariantCulture);
				break;
			case "MaxParsedLength":
				options.MaxParsedLength = int.Parse(value, CultureInfo.InvariantCulture);
				break;
			case "MaxConfigLength":
				options.MaxConfigLength = int.Parse(value, CultureInfo.InvariantCulture);
				break;
			case "MaxInlineTransferBytes":
				options.MaxInlineTransferBytes = int.Parse(value, CultureInfo.InvariantCulture);
				break;
			default:
				options.MaxCommandsPerRequest = int.Parse(value, CultureInfo.InvariantCulture);
				break;
		}

		// Act
		ValidateOptionsResult result = _validator.Validate(null, options);

		// Assert
		Assert.True(result.Failed);
		Assert.Contains(result.Failures!, failure => failure.Contains(property, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the boundary values are accepted.
	/// </summary>
	[Fact]
	public void Validate_BoundaryValues_Succeed()
	{
		// Arrange
		NetTillerActivityOptions options = new()
		{
			ActivityTimeout = TimeSpan.FromHours(24),
			MaxOutputLength = 1,
			MaxBatchOutputLength = 16_777_216,
			MaxParsedRecords = 1_000_000,
			MaxParsedLength = 16_777_216,
			MaxConfigLength = 4_194_304,
			MaxInlineTransferBytes = 0,
			MaxCommandsPerRequest = 10_000,
		};

		// Act
		ValidateOptionsResult result = _validator.Validate(null, options);

		// Assert
		Assert.True(result.Succeeded);
	}

	/// <summary>
	/// Verifies that the batch output limit has no ordering rule against the per-command limit: a configuration that was valid before
	/// the batch limit existed (a large per-command limit, the default batch limit) stays valid, and so does a batch limit below the per-command limit.
	/// </summary>
	[Theory]
	[InlineData(4_194_304, 262_144)]
	[InlineData(65_536, 1)]
	[InlineData(1, 16_777_216)]
	public void Validate_BatchOutputLengthIsIndependentOfTheCommandOutputLength_Succeeds(int maxOutputLength, int maxBatchOutputLength)
	{
		// Arrange
		NetTillerActivityOptions options = new() { MaxOutputLength = maxOutputLength, MaxBatchOutputLength = maxBatchOutputLength };

		// Act
		ValidateOptionsResult result = _validator.Validate(null, options);

		// Assert
		Assert.True(result.Succeeded);
	}

	/// <summary>
	/// Verifies that every violated rule is reported, not just the first.
	/// </summary>
	[Fact]
	public void Validate_MultipleViolations_ReportsAll()
	{
		// Arrange
		NetTillerActivityOptions options = new()
		{
			ActivityTimeout = TimeSpan.Zero,
			MaxOutputLength = 0,
			MaxCommandsPerRequest = 0,
		};

		// Act
		ValidateOptionsResult result = _validator.Validate(null, options);

		// Assert
		Assert.Equal(3, result.Failures!.Count());
	}

	/// <summary>
	/// Verifies that the failures of a named instance start with its name, and those of the unnamed instance do not.
	/// </summary>
	[Theory]
	[InlineData(null, "")]
	[InlineData("", "")]
	[InlineData("prod-core", "[prod-core] ")]
	public void Validate_Failure_IsPrefixedWithTheNameOfANamedInstance(string? name, string expectedPrefix)
	{
		// Act
		ValidateOptionsResult result = _validator.Validate(name, new NetTillerActivityOptions { MaxBatchOutputLength = 0 });

		// Assert
		string failure = Assert.Single(result.Failures!);
		Assert.StartsWith(expectedPrefix + "MaxBatchOutputLength", failure, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a <see langword="null"/> options instance is reported as a failure rather than thrown.
	/// </summary>
	[Fact]
	public void Validate_NullOptions_Fails()
	{
		// Act
		ValidateOptionsResult result = _validator.Validate(null, null!);

		// Assert
		Assert.True(result.Failed);
	}

	#endregion
}
