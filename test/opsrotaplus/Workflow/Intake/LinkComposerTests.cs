// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

using GoldBull.OpsRotaPlus.Workflow.Escalation;
using GoldBull.Workflow;
using GoldBull.Workflow.Store;

using Microsoft.Extensions.Logging;

namespace GoldBull.OpsRotaPlus.Workflow.Intake;

/// <summary>
/// Tests the links that the composer puts into pages. A token is a secret that acknowledges as its user, so it is looked
/// for in everything the service records.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
public sealed partial class LinkComposerTests
{
	private static readonly Guid UserId = AlertServiceHost.UserId;

	// The route that answers the link, and a 256 bit token as base64url.
	[GeneratedRegex("https://oncall\\.example/opsrotaplus/v1/ack/(?<token>[A-Za-z0-9_-]{43})", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
	private static partial Regex Link();

	private static (IOpsRotaPlusMessageComposer Composer, ServiceProvider Provider, ConcurrentQueue<AcknowledgeTokenCreateRequest> Tokens, CapturedLogs Logs) Compose(
		Action<OpsRotaPlusAcknowledgeLinkOptions>? configure = null,
		Exception? fault = null)
	{
		ConcurrentQueue<AcknowledgeTokenCreateRequest> tokens = [];
		CapturedLogs logs = new();
		ServiceCollection services = new();
		services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(logs));
		services.AddSingleton(Store(tokens, fault));
		services.AddWorkflowWorker(builder => builder.AddOpsRotaPlusAcknowledgeLinks(options =>
		{
			options.PublicBaseAddress = new Uri("https://oncall.example/");
			configure?.Invoke(options);
		}));
		ServiceProvider provider = services.BuildServiceProvider();

		return (provider.GetRequiredService<IOpsRotaPlusMessageComposer>(), provider, tokens, logs);
	}

	private static IOpsRotaPlusAcknowledgeTokenStore Store(ConcurrentQueue<AcknowledgeTokenCreateRequest> tokens, Exception? fault = null)
		=> SingleMethodProxy.Create<IOpsRotaPlusAcknowledgeTokenStore>("CreateAsync", arguments =>
		{
			if (fault is not null)
			{
				throw fault;
			}

			tokens.Enqueue((AcknowledgeTokenCreateRequest)arguments[0]!);
			return Task.CompletedTask;
		});

	private static Alert Alert(AlertStatus status = AlertStatus.Open, string dedupKey = "disk-full")
		=> new()
		{
			Id = Guid.CreateVersion7(),
			AssignmentGroupId = AlertServiceHost.GroupId,
			DedupKey = dedupKey,
			Status = status,
			RunNumber = 1,
			Severity = AlertSeverity.High,
			Data = new JsonObject { ["text"] = new string('x', 5000) },
			TicketReference = new string('T', 200),
			OpenedAt = DateTime.UnixEpoch,
		};

	private static Task<AlertMessage> PageAsync(IOpsRotaPlusMessageComposer composer, Alert alert, NotificationType channel, Guid? user = null)
		=> composer.ComposeAsync(alert, 1, user ?? UserId, channel, AlertNotificationPurpose.Page, TestContext.Current.CancellationToken);

	[Theory]
	[InlineData(NotificationType.Email)]
	[InlineData(NotificationType.Sms)]
	[InlineData(NotificationType.PushNotification)]
	public async Task APersonalChannel_GetsALinkWhoseHashOnlyIsStored(NotificationType channel)
	{
		(IOpsRotaPlusMessageComposer composer, ServiceProvider provider, ConcurrentQueue<AcknowledgeTokenCreateRequest> tokens, _) = Compose();
		await using ConfiguredAsyncDisposable disposal = provider.ConfigureAwait(true);
		Alert alert = Alert();
		DateTime before = DateTime.UtcNow;

		AlertMessage message = await PageAsync(composer, alert, channel);

		string token = Link().Match(message.Body).Groups["token"].Value;
		Assert.NotEmpty(token);
		AcknowledgeTokenCreateRequest stored = Assert.Single(tokens);
		Assert.Equal(SHA256.HashData(Encoding.UTF8.GetBytes(token)), stored.TokenHash.ToArray());
		Assert.Equal((alert.Id, UserId), (stored.AlertId, stored.UserId));
		Assert.InRange(stored.ExpiresAt, before.AddHours(24).AddSeconds(-1), DateTime.UtcNow.AddHours(24).AddSeconds(1));
		Assert.Equal(DateTimeKind.Utc, stored.ExpiresAt.Kind);
		Assert.DoesNotContain(token, message.Subject, StringComparison.Ordinal);
	}

	[Fact]
	public async Task EveryPageGetsATokenOfItsOwn()
	{
		(IOpsRotaPlusMessageComposer composer, ServiceProvider provider, _, _) = Compose();
		await using ConfiguredAsyncDisposable disposal = provider.ConfigureAwait(true);
		Alert alert = Alert();

		AlertMessage first = await PageAsync(composer, alert, NotificationType.Email);
		AlertMessage second = await PageAsync(composer, alert, NotificationType.Email);

		Assert.NotEqual(Link().Match(first.Body).Value, Link().Match(second.Body).Value);
	}

	[Theory]
	[InlineData(NotificationType.PhoneCall)]
	[InlineData(NotificationType.Slack)]
	[InlineData(NotificationType.MicrosoftTeams)]
	[InlineData(NotificationType.Webhook)]
	public async Task OtherChannels_GetNoLinkAndNoToken(NotificationType channel)
	{
		(IOpsRotaPlusMessageComposer composer, ServiceProvider provider, ConcurrentQueue<AcknowledgeTokenCreateRequest> tokens, _) = Compose();
		await using ConfiguredAsyncDisposable disposal = provider.ConfigureAwait(true);

		AlertMessage message = await PageAsync(composer, Alert(), channel);

		Assert.DoesNotContain("/ack/", message.Body, StringComparison.Ordinal);
		Assert.Empty(tokens);
	}

	[Fact]
	public async Task AChannelOfTheOptions_GetsALinkForAUser_ButNotForASharedChannel()
	{
		(IOpsRotaPlusMessageComposer composer, ServiceProvider provider, ConcurrentQueue<AcknowledgeTokenCreateRequest> tokens, _) =
			Compose(options => options.AcknowledgeLinkChannels.Add(NotificationType.Slack));
		await using ConfiguredAsyncDisposable disposal = provider.ConfigureAwait(true);

		AlertMessage shared = await PageAsync(composer, Alert(), NotificationType.Slack, Guid.Empty);
		AlertMessage personal = await PageAsync(composer, Alert(), NotificationType.Slack);

		Assert.DoesNotContain("/ack/", shared.Body, StringComparison.Ordinal);
		Assert.Matches(Link(), personal.Body);
		Assert.Single(tokens);
	}

	[Theory]
	[InlineData(AlertStatus.Acknowledged)]
	[InlineData(AlertStatus.Resolved)]
	public async Task AnAlertThatNeedsNoAcknowledgement_GetsNoLink(AlertStatus status)
	{
		(IOpsRotaPlusMessageComposer composer, ServiceProvider provider, ConcurrentQueue<AcknowledgeTokenCreateRequest> tokens, _) = Compose();
		await using ConfiguredAsyncDisposable disposal = provider.ConfigureAwait(true);

		AlertMessage message = await PageAsync(composer, Alert(status), NotificationType.Email);

		Assert.DoesNotContain("/ack/", message.Body, StringComparison.Ordinal);
		Assert.Empty(tokens);
	}

	[Theory]
	[InlineData(NotificationType.Sms, 320)]
	[InlineData(NotificationType.Email, AlertMessage.MaxBodyLength)]
	public async Task ALongMessage_IsCutBeforeTheLink(NotificationType channel, int limit)
	{
		(IOpsRotaPlusMessageComposer composer, ServiceProvider provider, _, _) = Compose(options => options.MaxSmsBodyLength = 320);
		await using ConfiguredAsyncDisposable disposal = provider.ConfigureAwait(true);
		Alert alert = Alert(dedupKey: new string('k', 4000));
		if (channel == NotificationType.Email)
		{
			alert = alert with { Data = new JsonObject { ["text"] = new string('x', 5000) } };
		}

		AlertMessage message = await PageAsync(composer, alert, channel);

		Assert.InRange(message.Body.Length, 1, limit);
		Match link = Link().Match(message.Body);
		Assert.True(link.Success);
		Assert.EndsWith(link.Value, message.Body, StringComparison.Ordinal);
	}

	[Fact]
	public async Task ALongNameOfTheProblem_LeavesTheLinkOfATextMessageWhole()
	{
		(IOpsRotaPlusMessageComposer composer, ServiceProvider provider, _, _) = Compose(options => options.MaxSmsBodyLength = 320);
		await using ConfiguredAsyncDisposable disposal = provider.ConfigureAwait(true);
		Alert alert = Alert() with { Data = new JsonObject { ["labels"] = new JsonObject { ["alertname"] = new string('n', 4000) } } };

		AlertMessage message = await PageAsync(composer, alert, NotificationType.Sms);

		Assert.InRange(message.Body.Length, 1, 320);
		Assert.Contains("nnnn", message.Body, StringComparison.Ordinal);
		Assert.EndsWith(Link().Match(message.Body).Value, message.Body, StringComparison.Ordinal);
		Assert.True(Link().IsMatch(message.Body));
	}

	// A page without a link still wakes somebody; a page that is not sent does not.
	[Fact]
	public async Task WhenTheTokenCannotBeStored_ThePageGoesWithoutALink()
	{
		(IOpsRotaPlusMessageComposer composer, ServiceProvider provider, _, CapturedLogs logs) = Compose(fault: new TimeoutException("S3CRET"));
		await using ConfiguredAsyncDisposable disposal = provider.ConfigureAwait(true);

		AlertMessage message = await PageAsync(composer, Alert(), NotificationType.Email);

		Assert.DoesNotContain("/ack/", message.Body, StringComparison.Ordinal);
		Assert.Contains(logs.Lines, line => line.Contains(nameof(TimeoutException), StringComparison.Ordinal));
		Assert.DoesNotContain(logs.Lines, line => line.Contains("S3CRET", StringComparison.Ordinal));
	}

	[Fact]
	public async Task AnEscalatedDelivery_PagesWithALink_AndNoHistoryOrLogHoldsTheToken()
	{
		ConcurrentQueue<AcknowledgeTokenCreateRequest> tokens = [];
		IntakeHost host = await IntakeHost.StartAsync(more: (services, builder) =>
		{
			services.AddSingleton(Store(tokens));
			builder.AddOpsRotaPlusAcknowledgeLinks(options => options.PublicBaseAddress = new Uri("https://oncall.example"));
		});
		await using ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);

		WorkflowSnapshot intake = await host.RunAsync(Deliveries.Group(Deliveries.Member("a")));
		// The level is paged once its delay has passed.
		long from = TimeProvider.System.GetTimestamp();
		while (host.Providers.Sent.Count == 0)
		{
			Assert.True(TimeProvider.System.GetElapsedTime(from) < TimeSpan.FromSeconds(20), "Timed out waiting for the page.");
			host.Advance(TimeSpan.FromMinutes(1));
			await Task.Delay(TimeSpan.FromMilliseconds(100), host.Token);
		}

		string token = Link().Match(host.Providers.Sent[0].Text).Groups["token"].Value;
		Assert.NotEmpty(token);
		Alert alert = Assert.Single(host.Alerts.Alerts);
		IReadOnlyList<string> history = [.. await host.HistoryAsync(intake), .. await host.HistoryAsync(EscalationNames.InstanceId(alert.Id, 1))];
		Assert.Contains(history, payload => payload.Contains("NotifyRecipient", StringComparison.Ordinal));
		Assert.DoesNotContain(history, payload => payload.Contains(token, StringComparison.Ordinal));
		Assert.DoesNotContain(host.Logs.Lines, line => line.Contains(token, StringComparison.Ordinal));
		Assert.DoesNotContain(host.Alerts.Events, entry => entry.Detail?.Contains(token, StringComparison.Ordinal) == true);
	}
}
