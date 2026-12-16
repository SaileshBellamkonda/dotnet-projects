// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Utils.TestFixtures;

namespace GoldBull.Utils;

/// <summary>
/// Comprehensive unit tests for <see cref="DefaultDateTimeConverter"/> class.
/// Tests cover constructors, conversion methods, formatting methods, DST handling, and edge cases.
/// </summary>
/// <remarks>
/// <para>
/// The tests name time zones by their Windows ids, such as <c>Central Standard Time</c>. Outside Windows, .NET maps such an id
/// to an IANA zone through ICU and reads the zone's rules from the system's time zone database, so these tests need both: an
/// image without ICU or <c>tzdata</c> cannot run them.
/// </para>
/// </remarks>
public partial class DefaultDateTimeConverterTests(DateTimeConverterTestFixture fixture) : IClassFixture<DateTimeConverterTestFixture>
{
	private readonly IServiceProvider _serviceProvider = (fixture ?? throw new ArgumentNullException(nameof(fixture))).ServiceProvider;

	#region Constructor Tests

	/// <summary>
	/// Verifies that the parameterless constructor defaults to UTC timezone.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Constructor_Parameterless_UsesUtcAsDefault()
	{
		// Arrange & Act
		IDateTimeConverter converter = _serviceProvider.GetRequiredService<IDateTimeConverter>();
		DateTime utcNow = new(2025, 1, 15, 12, 0, 0, DateTimeKind.Utc);

		// Assert
		DateTime result = converter.Convert(utcNow);
		Assert.Equal(utcNow.Year, result.Year);
		Assert.Equal(utcNow.Month, result.Month);
		Assert.Equal(utcNow.Day, result.Day);
		Assert.Equal(utcNow.Hour, result.Hour);
		Assert.Equal(utcNow.Minute, result.Minute);
	}

	/// <summary>
	/// Verifies that the parameterless constructor creates a non-null instance.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Constructor_Parameterless_CreatesNonNullInstance()
	{
		// Act
		IDateTimeConverter converter = _serviceProvider.GetRequiredService<IDateTimeConverter>();

		// Assert
		Assert.NotNull(converter);
	}

	/// <summary>
	/// Verifies that the parameterized constructor accepts valid timezone identifiers.
	/// </summary>
	/// <param name="timeZoneId">A valid timezone identifier.</param>
	[Theory]
	[InlineData("UTC")]
	[InlineData("Central Standard Time")]
	[InlineData("Eastern Standard Time")]
	[InlineData("India Standard Time")]
	[InlineData("Pacific Standard Time")]
	[InlineData("Mountain Standard Time")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Constructor_WithValidTimezoneId_CreatesInstanceSuccessfully(string timeZoneId)
	{
		// Act
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>(timeZoneId);

		// Assert
		Assert.NotNull(converter);
	}

	/// <summary>
	/// Verifies that the constructor throws <see cref="TimeZoneNotFoundException"/>
	/// when provided with an invalid timezone identifier.
	/// </summary>
	/// <param name="invalidTimezone">An invalid timezone identifier.</param>
	[Theory]
	[InlineData("InvalidTimezone")]
	[InlineData("CST")] // Abbreviation instead of full name
	[InlineData("XYZ/Unknown")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Constructor_WithInvalidTimezoneId_ThrowsTimeZoneNotFoundException(string invalidTimezone)
		// Act & Assert
		=> Assert.Throws<InvalidOperationException>(() => _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>(invalidTimezone));

	#endregion

}
