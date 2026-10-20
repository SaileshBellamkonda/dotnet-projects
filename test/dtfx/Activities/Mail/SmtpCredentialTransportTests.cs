// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.DTFx.Activities.Mail.Internal;

using Microsoft.Extensions.Options;

namespace GoldBull.DTFx.Activities.Mail;

/// <summary>
/// Tests that <see cref="SmtpSettings"/> carrying a <see cref="SmtpSettings.Credential"/> are refused unless <see cref="SmtpSettings.UseSSL"/> is on, so credentials never cross the wire in clear text,
/// both when the activities are built directly and when they are resolved from a registration.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SmtpCredentialTransportTests
{
	private const string SERVICE_KEY = "tenant-a";

	/// <summary>
	/// Verifies that constructing the activities with a credential and without TLS is refused.
	/// </summary>
	[Fact]
	public void Constructor_WithACredentialAndNoTls_ThrowsInvalidOperationException()
	{
		// Arrange
		SmtpSettings settings = new() { Host = "smtp.example.test", Port = 587, UseSSL = false, Credential = new NetworkCredential("user", "secret") };

		// Act
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => new SmtpEmailActivities(settings, logger: null, meterFactory: null));

		// Assert
		Assert.DoesNotContain("secret", exception.Message, StringComparison.Ordinal);
		Assert.Contains(nameof(SmtpSettings.UseSSL), exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a credential holding only a password, or only a user name, is also refused without TLS.
	/// </summary>
	/// <param name="userName">The user name of the credential.</param>
	/// <param name="password">The password of the credential.</param>
	[Theory]
	[InlineData("user", "")]
	[InlineData("", "secret")]
	public void Constructor_WithAPartialCredentialAndNoTls_ThrowsInvalidOperationException(string userName, string password)
	{
		// Arrange
		SmtpSettings settings = new() { Host = "smtp.example.test", Credential = new NetworkCredential(userName, password) };

		// Act and Assert
		Assert.Throws<InvalidOperationException>(() => new SmtpEmailActivities(settings, logger: null, meterFactory: null));
	}

	/// <summary>
	/// Verifies that a credential with TLS is accepted.
	/// </summary>
	[Fact]
	public void Constructor_WithACredentialAndTls_Succeeds()
	{
		// Arrange
		SmtpSettings settings = new() { Host = "smtp.example.test", Port = 587, UseSSL = true, Credential = new NetworkCredential("user", "secret") };

		// Act
		SmtpEmailActivities activities = new(settings, logger: null, meterFactory: null);

		// Assert
		Assert.NotNull(activities);
	}

	/// <summary>
	/// Verifies that an unauthenticated relay on port 25 without TLS is accepted, and so is an empty credential.
	/// </summary>
	/// <param name="useEmptyCredential">Whether to carry an empty credential instead of none.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Constructor_WithNoCredentialAndNoTls_Succeeds(bool useEmptyCredential)
	{
		// Arrange
		SmtpSettings settings = new() { Host = "smtp.example.test", Credential = useEmptyCredential ? new NetworkCredential() : null };

		// Act
		SmtpEmailActivities activities = new(settings, logger: null, meterFactory: null);

		// Assert
		Assert.NotNull(activities);
	}

	/// <summary>
	/// Verifies that resolving the default registration over settings with a credential and no TLS fails, before any connection is made.
	/// </summary>
	[Fact]
	public void AddSmtpEmailActivities_WithACredentialAndNoTls_RefusesToResolve()
	{
		// Arrange
		using ServiceProvider provider = Register(serviceKey: null, new SmtpSettings { Host = "smtp.example.test", Credential = new NetworkCredential("user", "secret") });

		// Act and Assert
		Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IEmailActivities>());
	}

	/// <summary>
	/// Verifies that resolving a keyed registration over settings with a credential and no TLS fails.
	/// </summary>
	[Fact]
	public void AddSmtpEmailActivities_WithAServiceKeyACredentialAndNoTls_RefusesToResolve()
	{
		// Arrange
		using ServiceProvider provider = Register(SERVICE_KEY, new SmtpSettings { Host = "smtp.example.test", Credential = new NetworkCredential("user", "secret") });

		// Act and Assert
		Assert.Throws<OptionsValidationException>(() => provider.GetRequiredKeyedService<IEmailActivities>(SERVICE_KEY));
	}

	/// <summary>
	/// Verifies that the registration resolves when the credential comes with TLS.
	/// </summary>
	[Fact]
	public void AddSmtpEmailActivities_WithACredentialAndTls_Resolves()
	{
		// Arrange
		using ServiceProvider provider = Register(serviceKey: null, new SmtpSettings { Host = "smtp.example.test", Port = 587, UseSSL = true, Credential = new NetworkCredential("user", "secret") });

		// Act
		IEmailActivities activities = provider.GetRequiredService<IEmailActivities>();

		// Assert
		Assert.IsType<SmtpEmailActivities>(activities);
	}

	/// <summary>
	/// Verifies that the registration resolves for a relay without a credential and without TLS.
	/// </summary>
	[Fact]
	public void AddSmtpEmailActivities_WithNoCredentialAndNoTls_Resolves()
	{
		// Arrange
		using ServiceProvider provider = Register(serviceKey: null, new SmtpSettings { Host = "smtp.example.test" });

		// Act
		IEmailActivities activities = provider.GetRequiredService<IEmailActivities>();

		// Assert
		Assert.IsType<SmtpEmailActivities>(activities);
	}

	private static ServiceProvider Register(string? serviceKey, SmtpSettings settings)
	{
		ServiceCollection services = [];
		void Copy(SmtpSettings to)
		{
			to.Host = settings.Host;
			to.Port = settings.Port;
			to.UseSSL = settings.UseSSL;
			to.Credential = settings.Credential;
		}

		if (serviceKey is null)
		{
			services.Configure<SmtpSettings>(Copy);
		}
		else
		{
			services.Configure<SmtpSettings>(serviceKey, Copy);
		}

		RecordingWorkerBuilder builder = new(services);
		builder.AddSmtpEmailActivities(serviceKey);
		return services.BuildServiceProvider();
	}
}
