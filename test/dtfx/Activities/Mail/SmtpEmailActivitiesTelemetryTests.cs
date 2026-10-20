// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.DTFx.Activities.Mail.Internal;

namespace GoldBull.DTFx.Activities.Mail;

/// <summary>
/// Telemetry tests of <see cref="SmtpEmailActivities"/>: which meter and instruments it uses, what each activity records, and that its measurements carry no tags.
/// </summary>
/// <remarks>
/// A tag whose value is different for every call (an execution identifier, a fresh GUID) mints a new metric series per measurement, so the instruments of this family are untagged.
/// Every test but the shared-meter one builds the activities over a <see cref="TestMeterFactory"/>, which keeps the measurements of parallel tests apart.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SmtpEmailActivitiesTelemetryTests : IDisposable
{
	private readonly TestMeterFactory _meterFactory = new();

	/// <inheritdoc/>
	public void Dispose() => _meterFactory.Dispose();

	private SmtpEmailActivities CreateActivities(int port)
		=> new(new SmtpSettings { Host = IPAddress.Loopback.ToString(), Port = port }, logger: null, _meterFactory);

	private static EmailNotificationDataV1 CreateNotification()
	{
		string[] to = ["ada@example.test"];
		return new EmailNotificationDataV1("sender@example.test", to, "Weekly report", "Hello team.");
	}

	/// <summary>
	/// Verifies that the activities create exactly one meter, named after the DTFx product, with the four instruments of the family.
	/// </summary>
	[Fact]
	public void Constructor_WithAMeterFactory_CreatesTheDTFxMeterAndFourInstruments()
	{
		// Arrange
		using MeasurementCollector collector = new(_meterFactory);

		// Act
		SmtpEmailActivities activities = CreateActivities(port: 25);

		// Assert
		Assert.NotNull(activities);
		Meter meter = Assert.Single(_meterFactory.Meters);
		Assert.Equal(DTFxMeter.METER_NAME, meter.Name);
		Assert.Equal("V1", meter.Version);
		string[] expected = ["activity.email_to_text.active", "activity.email_to_text.runs", "activity.send_email.active", "activity.send_email.runs"];
		string[] actual = [.. collector.InstrumentNames.Order(StringComparer.Ordinal)];
		Assert.Equal(expected, actual);
	}

	/// <summary>
	/// Verifies that a conversion counts one run, brings the active counter up and back down, and tags nothing.
	/// </summary>
	[Fact]
	public async Task EmailDataToTextV1Async_OnSuccess_CountsOneRunAndBalancesTheActiveCounter()
	{
		// Arrange
		using MeasurementCollector collector = new(_meterFactory);
		SmtpEmailActivities activities = CreateActivities(port: 25);

		// Act
		await activities.EmailDataToTextV1Async(CreateNotification());

		// Assert
		long[] one = [1];
		long[] upThenDown = [1, -1];
		Assert.Equal(one, collector.ValuesOf("activity.email_to_text.runs"));
		Assert.Equal(upThenDown, collector.ValuesOf("activity.email_to_text.active"));
		Assert.Empty(collector.ValuesOf("activity.send_email.runs"));
		Assert.All(collector.Measurements, static measurement => Assert.Equal(0, measurement.TagCount));
	}

	/// <summary>
	/// Verifies that a send counts one run, brings the active counter up and back down, and tags nothing.
	/// </summary>
	[Fact]
	public async Task SendEmailV1Async_OnSuccess_CountsOneRunAndBalancesTheActiveCounter()
	{
		// Arrange
		await using FakeSmtpServer server = FakeSmtpServer.Start();
		using MeasurementCollector collector = new(_meterFactory);
		SmtpEmailActivities activities = CreateActivities(server.Port);

		// Act
		await activities.SendEmailV1Async(CreateNotification());

		// Assert
		long[] one = [1];
		long[] upThenDown = [1, -1];
		Assert.Equal(one, collector.ValuesOf("activity.send_email.runs"));
		Assert.Equal(upThenDown, collector.ValuesOf("activity.send_email.active"));
		Assert.Empty(collector.ValuesOf("activity.email_to_text.runs"));
		Assert.All(collector.Measurements, static measurement => Assert.Equal(0, measurement.TagCount));
	}

	/// <summary>
	/// Verifies that a send that fails is still counted as a run, still balances the active counter, and tags nothing.
	/// </summary>
	[Fact]
	public async Task SendEmailV1Async_OnFailure_CountsOneRunAndBalancesTheActiveCounter()
	{
		// Arrange
		using MeasurementCollector collector = new(_meterFactory);
		SmtpEmailActivities activities = CreateActivities(FakeSmtpServer.ReserveClosedPort());

		// Act
		await Assert.ThrowsAsync<DurableTaskFailureException>(() => activities.SendEmailV1Async(CreateNotification()));

		// Assert
		long[] one = [1];
		long[] upThenDown = [1, -1];
		Assert.Equal(one, collector.ValuesOf("activity.send_email.runs"));
		Assert.Equal(upThenDown, collector.ValuesOf("activity.send_email.active"));
		Assert.All(collector.Measurements, static measurement => Assert.Equal(0, measurement.TagCount));
	}

	/// <summary>
	/// Verifies that two conversions count two runs on the same untagged series.
	/// </summary>
	[Fact]
	public async Task EmailDataToTextV1Async_CalledTwice_CountsTwoRunsOnTheSameSeries()
	{
		// Arrange
		using MeasurementCollector collector = new(_meterFactory);
		SmtpEmailActivities activities = CreateActivities(port: 25);

		// Act
		await activities.EmailDataToTextV1Async(CreateNotification());
		await activities.EmailDataToTextV1Async(CreateNotification());

		// Assert
		long[] oneEach = [1, 1];
		Assert.Equal(oneEach, collector.ValuesOf("activity.email_to_text.runs"));
		Assert.All(collector.Measurements, static measurement => Assert.Equal(0, measurement.TagCount));
	}

	/// <summary>
	/// Verifies that without a meter factory the activities use the process-wide DTFx meter.
	/// </summary>
	[Fact]
	public async Task EmailDataToTextV1Async_WithoutAMeterFactory_RecordsOnTheSharedDTFxMeter()
	{
		// Arrange
		using MeasurementCollector collector = new(static meter => ReferenceEquals(meter, DTFxMeter.Instance));
		SmtpEmailActivities activities = new(new SmtpSettings { Host = "smtp.example.test" }, logger: null, meterFactory: null);

		// Act
		await activities.EmailDataToTextV1Async(CreateNotification());

		// Assert
		long[] one = [1];
		Assert.Equal(one, collector.ValuesOf("activity.email_to_text.runs"));
	}
}
