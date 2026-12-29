// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Mail;

/// <summary>One service key holds one sender of the email steps.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EmailSenderRegistrationTests
{
	[Theory]
	[InlineData(null, false)]
	[InlineData(null, true)]
	[InlineData("tenant-a", false)]
	[InlineData("tenant-a", true)]
	public void Registering_TheSecondSenderUnderTheSameKey_Throws(string? serviceKey, bool mailKitFirst)
	{
		RecordingStepWorkerBuilder builder = new(new ServiceCollection());
		_ = mailKitFirst ? builder.AddMailKitEmailSteps(serviceKey) : builder.AddSmtpEmailSteps(serviceKey);
		int services = builder.Services.Count;

		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
			() => mailKitFirst ? builder.AddSmtpEmailSteps(serviceKey) : builder.AddMailKitEmailSteps(serviceKey));

		Assert.Contains("AddSmtpEmailSteps", exception.Message, StringComparison.Ordinal);
		Assert.Contains("AddMailKitEmailSteps", exception.Message, StringComparison.Ordinal);
		Assert.Equal(services, builder.Services.Count);
	}

	[Theory]
	[InlineData(null, "tenant-a")]
	[InlineData("tenant-a", null)]
	[InlineData("tenant-a", "tenant-b")]
	public void Registering_TheSendersUnderDifferentKeys_GivesEachItsOwn(string? smtpKey, string? mailKitKey)
	{
		ServiceCollection services = [];
		services.Configure<SmtpSettings>(smtpKey ?? string.Empty, static settings => settings.Host = "smtp.example.test");
		services.Configure<SmtpSettings>(mailKitKey ?? string.Empty, static settings => settings.Host = "smtp.example.test");
		RecordingStepWorkerBuilder builder = new(services);

		builder.AddSmtpEmailSteps(smtpKey).AddMailKitEmailSteps(mailKitKey);

		using ServiceProvider provider = services.BuildServiceProvider();
		Assert.Equal("SmtpEmailSteps", provider.GetRequiredKeyedService<IEmailSteps>(smtpKey).GetType().Name);
		Assert.Equal("MailKitEmailSteps", provider.GetRequiredKeyedService<IEmailSteps>(mailKitKey).GetType().Name);
	}

	[Theory]
	[InlineData(null, false)]
	[InlineData(null, true)]
	[InlineData("tenant-a", false)]
	[InlineData("tenant-a", true)]
	public void Registering_TheSameSenderAgain_ChangesNothing(string? serviceKey, bool mailKit)
	{
		ServiceCollection services = [];
		services.Configure<SmtpSettings>(serviceKey ?? string.Empty, static settings => settings.Host = "smtp.example.test");
		RecordingStepWorkerBuilder builder = new(services);
		_ = mailKit ? builder.AddMailKitEmailSteps(serviceKey) : builder.AddSmtpEmailSteps(serviceKey);

		// A blank key is the default one
		_ = mailKit ? builder.AddMailKitEmailSteps(serviceKey ?? " ") : builder.AddSmtpEmailSteps(serviceKey ?? " ");

		using ServiceProvider provider = services.BuildServiceProvider();
		Assert.Single(provider.GetKeyedServices<IEmailSteps>(serviceKey));
	}
}
