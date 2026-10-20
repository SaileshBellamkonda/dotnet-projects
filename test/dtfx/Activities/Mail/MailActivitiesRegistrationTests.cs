// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.DTFx.Activities.Mail.Internal;

namespace GoldBull.DTFx.Activities.Mail;

/// <summary>
/// Tests of <see cref="DTFxActivitiesMailDurableTaskWorkerBuilderExtensions.AddSmtpEmailActivities(IDurableTaskWorkerBuilder, string?)"/>:
/// what it registers, which SMTP settings each registration reads, and that the registered activities run through the activity runner the worker uses.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class MailActivitiesRegistrationTests
{
	private const string SERVICE_KEY = "tenant-a";

	private static readonly TypelessJsonDataConverter _converter = new();

	/// <summary>
	/// Verifies that the two activities are registered under their own names without a service key, both at version V1, and that the builder is returned for chaining.
	/// </summary>
	[Fact]
	public void AddSmtpEmailActivities_WithoutAServiceKey_RegistersTheTwoActivitiesUnderTheirNames()
	{
		// Arrange
		ServiceCollection services = [];
		RecordingWorkerBuilder builder = new(services);

		// Act
		IDurableTaskWorkerBuilder returned = builder.AddSmtpEmailActivities();

		// Assert
		Assert.Same(builder, returned);
		string[] actual = [.. builder.Activities.Select(static a => a.Name).Order(StringComparer.Ordinal)];
		Assert.Equal(["Email/MsgToText", "Email/SendNotification"], actual);
		Assert.All(builder.Activities, static a => Assert.Equal("V1", a.Version));
	}

	/// <summary>
	/// Verifies that a service key prefixes the activity names, so several mail servers can be registered side by side.
	/// </summary>
	[Fact]
	public void AddSmtpEmailActivities_WithAServiceKey_PrefixesTheActivityNames()
	{
		// Arrange
		ServiceCollection services = [];
		RecordingWorkerBuilder builder = new(services);

		// Act
		builder.AddSmtpEmailActivities(SERVICE_KEY);

		// Assert
		string[] actual = [.. builder.Activities.Select(static a => a.Name).Order(StringComparer.Ordinal)];
		Assert.Equal(["tenant-a/Email/MsgToText", "tenant-a/Email/SendNotification"], actual);
	}

	/// <summary>
	/// Verifies that a null builder is rejected.
	/// </summary>
	[Fact]
	public void AddSmtpEmailActivities_WithANullBuilder_ThrowsArgumentNullException()
	{
		// Arrange
		IDurableTaskWorkerBuilder builder = null!;

		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => builder.AddSmtpEmailActivities());

		// Assert
		Assert.Equal("builder", exception.ParamName);
	}

	/// <summary>
	/// Verifies that without a service key the activities are an unkeyed transient service.
	/// </summary>
	[Fact]
	public void AddSmtpEmailActivities_WithoutAServiceKey_RegistersAnUnkeyedTransientService()
	{
		// Arrange
		using ActivityHost host = new(serviceKey: null, new SmtpSettings { Host = "smtp.example.test" });

		// Act
		IEmailActivities first = host.Provider.GetRequiredService<IEmailActivities>();
		IEmailActivities second = host.Provider.GetRequiredService<IEmailActivities>();

		// Assert
		Assert.IsType<SmtpEmailActivities>(first);
		Assert.NotSame(first, second);
		Assert.Null(host.Provider.GetKeyedService<IEmailActivities>(SERVICE_KEY));
	}

	/// <summary>
	/// Verifies that with a service key the activities are a keyed transient service and not an unkeyed one.
	/// </summary>
	[Fact]
	public void AddSmtpEmailActivities_WithAServiceKey_RegistersAKeyedTransientServiceOnly()
	{
		// Arrange
		using ActivityHost host = new(SERVICE_KEY, new SmtpSettings { Host = "smtp.example.test" });

		// Act
		IEmailActivities first = host.Provider.GetRequiredKeyedService<IEmailActivities>(SERVICE_KEY);
		IEmailActivities second = host.Provider.GetRequiredKeyedService<IEmailActivities>(SERVICE_KEY);

		// Assert
		Assert.IsType<SmtpEmailActivities>(first);
		Assert.NotSame(first, second);
		Assert.Null(host.Provider.GetService<IEmailActivities>());
	}

	/// <summary>
	/// Verifies that a blank service key is treated as no service key.
	/// </summary>
	/// <param name="serviceKey">The blank service key.</param>
	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	public void AddSmtpEmailActivities_WithABlankServiceKey_RegistersLikeNoServiceKey(string serviceKey)
	{
		// Arrange
		ServiceCollection services = [];
		RecordingWorkerBuilder builder = new(services);

		// Act
		builder.AddSmtpEmailActivities(serviceKey);

		// Assert
		string[] actual = [.. builder.Activities.Select(static a => a.Name).Order(StringComparer.Ordinal)];
		Assert.Equal(["Email/MsgToText", "Email/SendNotification"], actual);
		Assert.Contains(services, static d => d.ServiceType == typeof(IEmailActivities) && d.ServiceKey is null);
	}

	/// <summary>
	/// Verifies that an implementation the host registered before is kept.
	/// </summary>
	[Fact]
	public void AddSmtpEmailActivities_WhenTheHostRegisteredItsOwnImplementation_KeepsIt()
	{
		// Arrange
		ServiceCollection services = [];
		services.AddSingleton<IEmailActivities>(new HostEmailActivities());
		RecordingWorkerBuilder builder = new(services);
		builder.AddSmtpEmailActivities();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		IEmailActivities activities = provider.GetRequiredService<IEmailActivities>();

		// Assert
		Assert.IsType<HostEmailActivities>(activities);
	}

	/// <summary>
	/// Verifies that the registered text activity runs through the activity runner and returns the text of the notification.
	/// </summary>
	[Fact]
	public async Task MsgToTextActivity_RunThroughTheRunner_ReturnsTheTextPreview()
	{
		// Arrange
		using ActivityHost host = new(serviceKey: null, new SmtpSettings { Host = "smtp.example.test" });
		string[] to = ["ada@example.test"];
		EmailNotificationDataV1 request = new("sender@example.test", to, "Weekly report", "Hello team.");

		// Act
		string output = await host.RunAsync("Email/MsgToText", request);

		// Assert
		string text = _converter.Deserialize<string>(output);
		Assert.Equal($"From: sender@example.test\nTo: ada@example.test\nSubject: Weekly report\n{Environment.NewLine}Hello team.{Environment.NewLine}", text);
	}

	/// <summary>
	/// Verifies that the registered send activity, without a service key, delivers through the host and port of the default SMTP settings.
	/// </summary>
	[Fact]
	public async Task SendNotificationActivity_RunThroughTheRunner_DeliversThroughTheDefaultSettings()
	{
		// Arrange
		await using FakeSmtpServer server = FakeSmtpServer.Start();
		using ActivityHost host = new(serviceKey: null, new SmtpSettings { Host = IPAddress.Loopback.ToString(), Port = server.Port });
		string[] to = ["ada@example.test"];
		EmailNotificationDataV1 request = new("sender@example.test", to, "Weekly report", "Hello team.");

		// Act
		await host.RunAsync("Email/SendNotification", request);
		FakeSmtpServer.ReceivedMail mail = await server.WaitForMailAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["RCPT TO:<ada@example.test>"], mail.CommandsStartingWith("RCPT TO:"));
		Assert.Equal("Weekly report", mail.Header("Subject"));
	}

	/// <summary>
	/// Verifies that the registered send activity, with a service key, delivers through the host and port of the named SMTP settings of that key.
	/// </summary>
	[Fact]
	public async Task SendNotificationActivity_WithAServiceKey_DeliversThroughTheNamedSettings()
	{
		// Arrange
		await using FakeSmtpServer server = FakeSmtpServer.Start();
		using ActivityHost host = new(SERVICE_KEY, new SmtpSettings { Host = IPAddress.Loopback.ToString(), Port = server.Port });
		string[] to = ["ada@example.test"];
		EmailNotificationDataV1 request = new("sender@example.test", to, "Weekly report", "Hello team.");

		// Act
		await host.RunAsync("tenant-a/Email/SendNotification", request);
		FakeSmtpServer.ReceivedMail mail = await server.WaitForMailAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["RCPT TO:<ada@example.test>"], mail.CommandsStartingWith("RCPT TO:"));
		Assert.Equal("Weekly report", mail.Header("Subject"));
	}

	/// <summary>
	/// Verifies that a send that fails reaches the caller of the runner as a task failure carrying the error message.
	/// </summary>
	[Fact]
	public async Task SendNotificationActivity_WhenTheServerRefusesTheConnection_FailsTheRun()
	{
		// Arrange
		using ActivityHost host = new(serviceKey: null, new SmtpSettings { Host = IPAddress.Loopback.ToString(), Port = FakeSmtpServer.ReserveClosedPort() });
		string[] to = ["ada@example.test"];
		EmailNotificationDataV1 request = new("sender@example.test", to, "Weekly report", "Hello team.");

		// Act
		DurableTaskFailureException thrown = await Assert.ThrowsAsync<DurableTaskFailureException>(() => host.RunAsync("Email/SendNotification", request));

		// Assert
		Assert.IsType<SmtpException>(thrown.InnerException);
	}

	/// <summary>
	/// A service provider with the activities registered over SMTP settings bound the way a host binds them, plus a way to run a registered activity the way the worker does.
	/// </summary>
	private sealed class ActivityHost : IDisposable
	{
		private readonly RecordingWorkerBuilder _builder;
		private readonly TestMeterFactory _meterFactory = new();

		public ActivityHost(string? serviceKey, SmtpSettings settings)
		{
			ServiceCollection services = [];
			services.AddSingleton<IMeterFactory>(_meterFactory);
			if (serviceKey is null)
			{
				services.Configure<SmtpSettings>(options => Copy(settings, options));
			}
			else
			{
				services.Configure<SmtpSettings>(serviceKey, options => Copy(settings, options));
			}

			_builder = new RecordingWorkerBuilder(services);
			_builder.AddSmtpEmailActivities(serviceKey);
			Provider = services.BuildServiceProvider();
		}

		public ServiceProvider Provider { get; }

		public async Task<string> RunAsync(string activityName, EmailNotificationDataV1 request)
		{
			RecordingWorkerBuilder.RegisteredActivity registered = _builder.Activities.Single(a => a.Name == activityName);
			TaskActivity activity = registered.Factory(Provider);
			object[] arguments = [request];
			TaskContext context = new(new OrchestrationInstance { InstanceId = "instance-1", ExecutionId = "execution-1" });

			return await activity.RunAsync(context, _converter.Serialize(arguments));
		}

		public void Dispose()
		{
			Provider.Dispose();
			_meterFactory.Dispose();
		}

		private static void Copy(SmtpSettings from, SmtpSettings to)
		{
			to.Host = from.Host;
			to.Port = from.Port;
			to.UseSSL = from.UseSSL;
			to.Credential = from.Credential;
		}
	}

	/// <summary>
	/// An implementation a host registers itself.
	/// </summary>
	private sealed class HostEmailActivities : IEmailActivities
	{
		/// <inheritdoc/>
		public Task SendEmailV1Async(EmailNotificationDataV1 request) => Task.CompletedTask;

		/// <inheritdoc/>
		public Task<string> EmailDataToTextV1Async(EmailNotificationDataV1 request) => Task.FromResult(string.Empty);
	}
}
