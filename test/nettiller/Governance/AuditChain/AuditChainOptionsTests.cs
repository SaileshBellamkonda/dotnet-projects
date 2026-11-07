// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.AuditChain;

/// <summary>
/// Tests of <see cref="AuditChainOptions"/> and of <see cref="AuditChainOptionsValidator"/>: the default (at most 1024 records wait for the chain), the limits of the option, an options instance that is missing, and that no message shows a value.
/// The package has one option, so there is no test of several problems reported together.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AuditChainOptionsTests
{
	private static readonly AuditChainOptionsValidator _validator = new();

	private static string[] FailuresOf(ValidateOptionsResult result) => [.. result.Failures ?? []];

	/// <summary>
	/// Verifies that the option starts at 1024 pending records and that the default is valid.
	/// </summary>
	[Fact]
	public void Default_Allows1024PendingRecordsAndIsValid()
	{
		// Arrange
		AuditChainOptions options = new();

		// Act
		ValidateOptionsResult result = _validator.Validate(name: null, options);

		// Assert
		Assert.Equal(1024, options.MaxPendingRecords);
		Assert.True(result.Succeeded);
	}

	/// <summary>
	/// Verifies that the option is valid at the edges of its range: the smallest and the largest value.
	/// </summary>
	/// <param name="value">The value at an edge.</param>
	[Theory]
	[InlineData(1)]
	[InlineData(65536)]
	public void Validate_AtTheLimits_ReportsNothing(int value)
	{
		// Arrange
		AuditChainOptions options = new() { MaxPendingRecords = value };

		// Act
		string[] failures = FailuresOf(_validator.Validate(name: null, options));

		// Assert
		Assert.Empty(failures);
	}

	/// <summary>
	/// Verifies that a value outside the range is reported with the name of the option and the limits, and that the message never shows the value, whatever it is.
	/// </summary>
	/// <param name="value">The value outside the range.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	[InlineData(65537)]
	[InlineData(int.MinValue)]
	[InlineData(int.MaxValue)]
	public void Validate_WithAValueOutOfRange_ReportsTheOptionAndTheLimitsOnly(int value)
	{
		// Arrange
		AuditChainOptions options = new() { MaxPendingRecords = value };

		// Act
		ValidateOptionsResult result = _validator.Validate(name: null, options);

		// Assert
		Assert.True(result.Failed);
		Assert.Equal("MaxPendingRecords must be from 1 to 65536.", Assert.Single(FailuresOf(result)));
	}

	/// <summary>
	/// Verifies that an options instance that is missing is refused with a message and no exception, so the validation of the host reports it like any other problem.
	/// </summary>
	[Fact]
	public void Validate_WithoutAnOptionsInstance_Fails()
	{
		// Arrange
		AuditChainOptions? options = null;

		// Act
		ValidateOptionsResult result = _validator.Validate(name: null, options!);

		// Assert
		Assert.Equal("AuditChainOptions instance is null.", Assert.Single(FailuresOf(result)));
	}
}
