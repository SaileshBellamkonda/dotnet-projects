// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.DTFx.Activities.Mail.Internal;

using Microsoft.Extensions.Options;

namespace GoldBull.DTFx.Activities.Mail;

/// <summary>
/// Tests that a missing <see cref="SmtpSettings.Host"/> fails the start of the host, for the default and a keyed registration, and that a mail request that cannot be sent is refused with an argument error.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SmtpHostValidationTests
{
	private const string SERVICE_KEY = "tenant-a";

	/// <summary>Verifies that startup validation fails without a host.</summary>
	/// <param name="serviceKey">The service key of the registration, or <see langword="null"/> for the default one.</param>
	[Theory]
	[InlineData(null)]
	[InlineData(SERVICE_KEY)]
	public void StartupValidation_WithoutAHost_ThrowsOptionsValidationException(string? serviceKey)
	{
		// Arrange
		using ServiceProvider provider = Register(serviceKey, static settings => settings.Port = 25);

		// Act
		OptionsValidationException exception = Assert.Throws<OptionsValidationException>(() => Start(provider));

		// Assert
		Assert.Contains("SmtpSettings.Host", string.Join(", ", exception.Failures), StringComparison.Ordinal);
	}

	/// <summary>Verifies that startup validation passes with a host.</summary>
	/// <param name="serviceKey">The service key of the registration, or <see langword="null"/> for the default one.</param>
	[Theory]
	[InlineData(null)]
	[InlineData(SERVICE_KEY)]
	public void StartupValidation_WithAHost_Succeeds(string? serviceKey)
	{
		// Arrange
		using ServiceProvider provider = Register(serviceKey, static settings => settings.Host = "smtp.example.test");

		// Act
		Exception? exception = Record.Exception(() => Start(provider));

		// Assert
		Assert.Null(exception);
	}

	/// <summary>Verifies that building a message without a request is refused.</summary>
	[Fact]
	public void CreateMailMessage_WithoutARequest_ThrowsArgumentNullException()
	{
		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => SmtpEmailActivities.CreateMailMessage(null!));

		// Assert
		Assert.Equal("request", exception.ParamName);
	}

	/// <summary>Verifies that a request without recipients is refused with an error that names them.</summary>
	/// <param name="withEmptyList">Whether the recipients are an empty list rather than missing.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void CreateMailMessage_WithoutARecipient_ThrowsArgumentException(bool withEmptyList)
	{
		// Arrange
		EmailNotificationDataV1 request = new("sender@example.test", withEmptyList ? [] : null!, "Weekly report");

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => SmtpEmailActivities.CreateMailMessage(request));

		// Assert
		Assert.Equal("request", exception.ParamName);
		Assert.Contains("EmailNotificationDataV1.To", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>Verifies that sending without a request, or without a recipient, fails with an argument error before any connection is made.</summary>
	[Fact]
	public async Task SendEmail_WithABadRequest_ThrowsAnArgumentException()
	{
		// Arrange
		SmtpEmailActivities activities = new(new SmtpSettings { Host = "smtp.example.test" }, logger: null, meterFactory: null);

		// Act and Assert
		await Assert.ThrowsAsync<ArgumentNullException>(() => activities.SendEmailV1Async(null!));
		await Assert.ThrowsAsync<ArgumentException>(() => activities.SendEmailV1Async(new EmailNotificationDataV1("sender@example.test", [], "Weekly report")));
	}

	/// <summary>Runs the startup validation a host performs when it starts, when one is registered.</summary>
	private static void Start(ServiceProvider provider) => provider.GetService<IStartupValidator>()?.Validate();

	private static ServiceProvider Register(string? serviceKey, Action<SmtpSettings> configure)
	{
		ServiceCollection services = [];
		if (serviceKey is null)
		{
			services.Configure<SmtpSettings>(configure);
		}
		else
		{
			services.Configure<SmtpSettings>(serviceKey, configure);
		}

		RecordingWorkerBuilder builder = new(services);
		builder.AddSmtpEmailActivities(serviceKey);
		return services.BuildServiceProvider();
	}
}
