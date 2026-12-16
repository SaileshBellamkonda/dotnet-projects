// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Utils.TestFixtures;

namespace GoldBull.Utils;

public partial class DefaultDateTimeConverterTests
{
	#region DST Handling Tests

	/// <summary>
	/// Verifies handling of times during spring forward DST transition.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void DstTransition_SpringForward_HandlesCorrectly()
	{
		// Arrange - US DST 2025: March 9, 2:00 AM -> 3:00 AM
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("Central Standard Time");
		DateTime beforeTransition = new(2025, 3, 9, 7, 30, 0, DateTimeKind.Utc);
		DateTime afterTransition = new(2025, 3, 9, 8, 30, 0, DateTimeKind.Utc);

		// Act
		DateTime beforeResult = converter.Convert(beforeTransition);
		DateTime afterResult = converter.Convert(afterTransition);

		// Assert
		Assert.Equal(1, beforeResult.Hour);
		Assert.Equal(3, afterResult.Hour);
	}

	/// <summary>
	/// Verifies handling of times during fall back DST transition.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void DstTransition_FallBack_HandlesCorrectly()
	{
		// Arrange - US DST 2025: November 2, 2:00 AM -> 1:00 AM
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("Central Standard Time");
		DateTime beforeTransition = new(2025, 11, 2, 6, 30, 0, DateTimeKind.Utc);
		DateTime afterTransition = new(2025, 11, 2, 7, 30, 0, DateTimeKind.Utc);

		// Act
		DateTime beforeResult = converter.Convert(beforeTransition); DateTime afterResult = converter.Convert(afterTransition);

		// Assert
		Assert.Equal(1, beforeResult.Hour);
		Assert.Equal(1, afterResult.Hour);
	}

	/// <summary>
	/// Verifies DST handling is independent across different timezones.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void DstTransition_DifferentTimezones_HandleIndependently()
	{
		// Arrange
		IDateTimeConverter cstConverter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("Central Standard Time");
		IDateTimeConverter estConverter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("Eastern Standard Time");
		DateTime summerDate = new(2025, 7, 15, 12, 0, 0, DateTimeKind.Utc);

		// Act
		string cstResult = cstConverter.Format(summerDate);
		string estResult = estConverter.Format(summerDate);

		// Assert
		Assert.Contains("CDT", cstResult, StringComparison.OrdinalIgnoreCase);
		Assert.Contains("EDT", estResult, StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>
	/// Verifies timezones without DST always use standard name year-round.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void DstTransition_NoSupportForDst_AlwaysUsesStandardName()
	{
		// Arrange - India Standard Time doesn't observe DST
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("India Standard Time");
		DateTime winterDate = new(2025, 1, 15, 12, 0, 0, DateTimeKind.Utc);
		DateTime summerDate = new(2025, 7, 15, 12, 0, 0, DateTimeKind.Utc);

		// Act
		string winterFormat = converter.Format(winterDate);
		string summerFormat = converter.Format(summerDate);

		// Assert
		Assert.Contains("IST", winterFormat, StringComparison.OrdinalIgnoreCase);
		Assert.Contains("IST", summerFormat, StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>
	/// Verifies Eastern timezone DST transitions.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void DstTransition_EasternTimezone_TransitionsCorrectly()
	{
		// Arrange
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("Eastern Standard Time");
		DateTime winterDate = new(2025, 1, 15, 12, 0, 0, DateTimeKind.Utc);
		DateTime summerDate = new(2025, 7, 15, 12, 0, 0, DateTimeKind.Utc);

		// Act
		string winterResult = converter.Format(winterDate);
		string summerResult = converter.Format(summerDate);

		// Assert
		Assert.Contains("EST", winterResult, StringComparison.OrdinalIgnoreCase);
		Assert.Contains("EDT", summerResult, StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>
	/// Verifies Pacific timezone DST transitions.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void DstTransition_PacificTimezone_TransitionsCorrectly()
	{
		// Arrange
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("Pacific Standard Time");
		DateTime winterDate = new(2025, 1, 15, 12, 0, 0, DateTimeKind.Utc);
		DateTime summerDate = new(2025, 7, 15, 12, 0, 0, DateTimeKind.Utc);

		// Act
		DateTime winterResult = converter.Convert(winterDate);
		DateTime summerResult = converter.Convert(summerDate);

		// Assert
		Assert.Equal(4, winterResult.Hour); // PST: UTC-8
		Assert.Equal(5, summerResult.Hour); // PDT: UTC-7
	}

	/// <summary>
	/// Verifies UTC timezone never observes DST.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void DstTransition_UtcTimezone_NeverObservesDst()
	{
		// Arrange
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("UTC");
		DateTime winterDate = new(2025, 1, 15, 12, 0, 0, DateTimeKind.Utc);
		DateTime summerDate = new(2025, 7, 15, 12, 0, 0, DateTimeKind.Utc);

		// Act
		string winterFormat = converter.Format(winterDate);
		string summerFormat = converter.Format(summerDate);

		// Assert
		Assert.Contains("UTC", winterFormat, StringComparison.OrdinalIgnoreCase);
		Assert.Contains("UTC", summerFormat, StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>
	/// Verifies conversion around DST start boundary.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void DstTransition_AroundSpringForwardBoundary_HandlesCorrectly()
	{
		// Arrange - March 9, 2025 at 2:00 AM local time
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("Central Standard Time");
		DateTime justBefore = new(2025, 3, 9, 7, 59, 59, DateTimeKind.Utc);
		DateTime justAfter = new(2025, 3, 9, 8, 0, 1, DateTimeKind.Utc);

		// Act
		string beforeFormat = converter.Format(justBefore);
		string afterFormat = converter.Format(justAfter);

		// Assert
		Assert.Contains("CST", beforeFormat, StringComparison.OrdinalIgnoreCase);
		Assert.Contains("CDT", afterFormat, StringComparison.OrdinalIgnoreCase);
	}

	#endregion

	#region Edge Cases and Error Handling

	/// <summary>
	/// Verifies handling of midnight times.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void EdgeCase_MidnightTime_HandlesCorrectly()
	{
		// Arrange
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("Central Standard Time");
		DateTime midnight = new(2025, 1, 15, 0, 0, 0, DateTimeKind.Utc);

		// Act
		DateTime result = converter.Convert(midnight);
		string formatted = converter.Format(midnight);

		// Assert
		Assert.Equal(DateTimeKind.Unspecified, result.Kind);
		Assert.Contains("CST", formatted, StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>
	/// Verifies handling of end-of-day times.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void EdgeCase_EndOfDayTime_HandlesCorrectly()
	{
		// Arrange
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("Eastern Standard Time");
		DateTime endOfDay = new(2025, 1, 15, 23, 59, 59, DateTimeKind.Utc);

		// Act
		DateTime result = converter.Convert(endOfDay);
		string formatted = converter.Format(endOfDay);

		// Assert
		Assert.Equal(DateTimeKind.Unspecified, result.Kind);
		Assert.Contains("EST", formatted, StringComparison.OrdinalIgnoreCase);
	}

	#endregion
}
