// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// The status a device gets from its dates on the day of the run. Matching is in the Matching part of this class and everything the report says about its own
/// completeness in the Sections part.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class LifecycleReportBuilderTests
{
	private static readonly DateTimeOffset _now = new(2026, 6, 15, 12, 0, 0, TimeSpan.Zero);

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>The effective date is the earlier of the end of security updates and the end of support, and it is the last supported day.</summary>
	[Theory]
	[InlineData(null, null, LifecycleStatus.Unknown, null)]
	[InlineData("2026-06-14", null, LifecycleStatus.Expired, "2026-06-14")]
	[InlineData("2026-06-15", null, LifecycleStatus.ExpiringSoon, "2026-06-15")]
	[InlineData(null, "2026-12-01", LifecycleStatus.ExpiringSoon, "2026-12-01")]
	[InlineData("2027-06-15", null, LifecycleStatus.ExpiringSoon, "2027-06-15")]
	[InlineData("2027-06-16", null, LifecycleStatus.Supported, "2027-06-16")]
	[InlineData("2030-01-01", "2026-06-01", LifecycleStatus.Expired, "2026-06-01")]
	[InlineData("2026-06-01", "2030-01-01", LifecycleStatus.Expired, "2026-06-01")]
	public async Task BuildAsync_EffectiveDate_DecidesTheStatus(string? support, string? security, LifecycleStatus status, string? effective)
	{
		StubLifecycleSource dates = new("dates", Record(support: Day(support), security: Day(security)));

		LifecycleReport report = await BuildAsync(Inventory(Device("sw1")), dates);

		LifecycleAssessment assessment = Assert.Single(report.Devices).Lifecycle;
		Assert.Equal(status, assessment.Status);
		Assert.Equal(Day(effective), assessment.EffectiveDate);
	}

	/// <summary>A window of zero months leaves only the last supported day as expiring.</summary>
	[Theory]
	[InlineData(6, "2026-12-15", LifecycleStatus.ExpiringSoon)]
	[InlineData(6, "2026-12-16", LifecycleStatus.Supported)]
	[InlineData(0, "2026-06-15", LifecycleStatus.ExpiringSoon)]
	[InlineData(0, "2026-06-16", LifecycleStatus.Supported)]
	[InlineData(int.MaxValue, "9000-01-01", LifecycleStatus.ExpiringSoon)]
	public async Task BuildAsync_WarningWindow_EndsOnTheSameDayOfAMonth(int months, string support, LifecycleStatus status)
	{
		StubLifecycleSource dates = new("dates", Record(support: Day(support)));

		LifecycleReport report = await new LifecycleReportBuilder(new ManualTimeProvider(_now))
			.BuildAsync(Inventory(Device("sw1")), [dates], new LifecycleReportOptions { WarningMonths = months }, Ct);

		Assert.Equal(status, Assert.Single(report.Devices).Lifecycle.Status);
		Assert.Equal(months, report.WarningMonths);
	}

	[Fact]
	public async Task BuildAsync_EndOfSaleAndSoftwareMaintenanceOnly_IsUnknownAndShowsThem()
	{
		DeviceLifecycleRecord record = Record() with { EndOfSale = new DateOnly(2020, 1, 1), EndOfSoftwareMaintenance = new DateOnly(2021, 1, 1), Reference = "EOL-1" };

		LifecycleReport report = await BuildAsync(Inventory(Device("sw1")), new StubLifecycleSource("dates", record));

		LifecycleAssessment expected = new()
		{
			Status = LifecycleStatus.Unknown,
			EndOfSale = new DateOnly(2020, 1, 1),
			EndOfSoftwareMaintenance = new DateOnly(2021, 1, 1),
			Source = "dates",
			Reference = "EOL-1",
		};
		Assert.Equal(expected, Assert.Single(report.Devices).Lifecycle);
	}

	[Fact]
	public async Task BuildAsync_MatchedRecord_GivesEveryDateSourceAndReference()
	{
		DeviceLifecycleRecord record = new("Cisco", "C9300", null, new DateOnly(2027, 1, 1), new DateOnly(2028, 1, 1), new DateOnly(2029, 1, 1), new DateOnly(2030, 1, 1), "ignored", "EOL-2");

		LifecycleReport report = await BuildAsync(Inventory(Device("sw1")), new StubLifecycleSource("dates", record));

		LifecycleAssessment expected = new()
		{
			Status = LifecycleStatus.Supported,
			EffectiveDate = new DateOnly(2029, 1, 1),
			EndOfSale = new DateOnly(2027, 1, 1),
			EndOfSoftwareMaintenance = new DateOnly(2028, 1, 1),
			EndOfSecurityUpdates = new DateOnly(2029, 1, 1),
			EndOfSupport = new DateOnly(2030, 1, 1),
			Source = "dates",
			Reference = "EOL-2",
		};
		Assert.Equal(expected, Assert.Single(report.Devices).Lifecycle);
	}

	[Fact]
	public async Task BuildAsync_NoRecordForTheModel_IsUnknown()
	{
		LifecycleReport report = await BuildAsync(Inventory(Device("sw1", model: "other")), new StubLifecycleSource("dates", Record(support: new DateOnly(2030, 1, 1))));

		Assert.Equal(new LifecycleAssessment { Status = LifecycleStatus.Unknown }, Assert.Single(report.Devices).Lifecycle);
	}

	[Fact]
	public async Task BuildAsync_NoLifecycleSources_CallsEveryDeviceUnknown()
	{
		LifecycleReport report = await BuildAsync(Inventory(Device("sw1"), Device("sw2")));

		Assert.All(report.Devices, device => Assert.Equal(LifecycleStatus.Unknown, device.Lifecycle.Status));
		Assert.Equal(new LifecycleStatusCounts { Unknown = 2 }, report.Counts);
	}

	/// <summary>The date of a run is the UTC date, also on a machine that is already in the next day.</summary>
	[Fact]
	public async Task BuildAsync_Today_IsTheUtcDateOfTheTimeProvider()
	{
		StubLifecycleSource dates = new("dates", Record(support: new DateOnly(2026, 6, 14)));
		LifecycleReportBuilder builder = new(new EastOfUtcTimeProvider(new DateTimeOffset(2026, 6, 14, 20, 0, 0, TimeSpan.Zero)));

		LifecycleReport report = await builder.BuildAsync(Inventory(Device("sw1")), [dates], new LifecycleReportOptions(), Ct);

		Assert.Equal(new DateOnly(2026, 6, 14), report.Date);
		Assert.Equal(LifecycleStatus.ExpiringSoon, Assert.Single(report.Devices).Lifecycle.Status);
	}

	[Fact]
	public void Options_Default_WarnsTwelveMonthsAhead() => Assert.Equal(12, new LifecycleReportOptions().WarningMonths);

	[Fact]
	public async Task BuildAsync_NegativeWarningWindow_Throws()
	{
		LifecycleReportBuilder builder = new(new ManualTimeProvider(_now));

		await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => builder.BuildAsync(Inventory(), [], new LifecycleReportOptions { WarningMonths = -1 }, Ct));
	}

	[Fact]
	public async Task BuildAsync_NullArgument_Throws()
	{
		LifecycleReportBuilder builder = new(new ManualTimeProvider(_now));

		await Assert.ThrowsAsync<ArgumentNullException>(() => builder.BuildAsync(null!, [], new LifecycleReportOptions(), Ct));
		await Assert.ThrowsAsync<ArgumentNullException>(() => builder.BuildAsync(Inventory(), null!, new LifecycleReportOptions(), Ct));
		await Assert.ThrowsAsync<ArgumentNullException>(() => builder.BuildAsync(Inventory(), [], null!, Ct));
	}

	[Fact]
	public async Task BuildAsync_CancelledToken_Throws()
	{
		LifecycleReportBuilder builder = new(new ManualTimeProvider(_now));
		using CancellationTokenSource cancelled = new();
		await cancelled.CancelAsync();

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => builder.BuildAsync(Inventory(Device("sw1")), [], new LifecycleReportOptions(), cancelled.Token));
	}

	private static Task<LifecycleReport> BuildAsync(IDeviceInventorySource inventory, params IDeviceLifecycleSource[] sources) =>
		new LifecycleReportBuilder(new ManualTimeProvider(_now)).BuildAsync(inventory, sources, new LifecycleReportOptions(), Ct);

	private static StubDetailedInventorySource Inventory(params DeviceInventoryEntry[] entries) => new("inventory", entries);

	private static DeviceInventoryEntry Device(string name, string? manufacturer = "Cisco", string? model = "C9300", string? partNumber = null, string? site = null) =>
		new() { Name = name, Host = name + ".example.net", Attributes = Hardware(manufacturer, model, partNumber, site) };

	private static Dictionary<string, string> Hardware(string? manufacturer = "Cisco", string? model = "C9300", string? partNumber = null, string? site = null)
	{
		Dictionary<string, string> attributes = new(StringComparer.Ordinal);
		foreach ((string key, string? value) in (ReadOnlySpan<(string, string?)>)
			[
				(DeviceInventoryAttributes.MANUFACTURER, manufacturer),
				(DeviceInventoryAttributes.MODEL, model),
				(DeviceInventoryAttributes.PART_NUMBER, partNumber),
				(DeviceInventoryAttributes.SITE, site),
			])
		{
			if (value is not null)
			{
				attributes.Add(key, value);
			}
		}

		return attributes;
	}

	// The stubs put their own name in the source of a record.
	private static DeviceLifecycleRecord Record(string manufacturer = "Cisco", string model = "C9300", string? partNumber = null, DateOnly? support = null, DateOnly? security = null) =>
		new(manufacturer, model, partNumber, null, null, security, support, string.Empty, null);

	private static DateOnly? Day(string? text) => text is null ? null : DateOnly.ParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture);

	/// <summary>A clock fourteen hours east of UTC, where the local date is often a day ahead.</summary>
	private sealed class EastOfUtcTimeProvider(DateTimeOffset now) : TimeProvider
	{
		private static readonly TimeZoneInfo _zone = TimeZoneInfo.CreateCustomTimeZone("east", TimeSpan.FromHours(14), "east", "east");

		public override TimeZoneInfo LocalTimeZone => _zone;

		public override DateTimeOffset GetUtcNow() => now;
	}
}
