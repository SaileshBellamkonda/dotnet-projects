// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using GoldBull.Connections;
using GoldBull.OpsRotaPlus.Workflow.Internal;
using GoldBull.Workflow;
using GoldBull.Workflow.Engine;

using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace GoldBull.OpsRotaPlus.Workflow.Escalation;

/// <summary>
/// Tests paging a user, paging the fallback group and checking a delivery, over fake providers, a fake alert store that
/// keeps claimed and sent notifications, and the real message composer.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EscalationNotifyStepsTests : IDisposable
{
	private const int Run = 4;

	private static readonly Guid AlertId = Guid.Parse("00000000-0000-0000-0000-0000000000f1");
	private static readonly Guid GroupId = Guid.Parse("00000000-0000-0000-0000-0000000000a0");
	private static readonly Guid FallbackId = Guid.Parse("00000000-0000-0000-0000-0000000000c0");
	private static readonly Guid First = Guid.Parse("00000000-0000-0000-0000-000000000001");
	private static readonly Guid Second = Guid.Parse("00000000-0000-0000-0000-000000000002");

	private readonly FakeProviders _providers = new();
	private readonly Resolver _resolver = new();
	private readonly WebhookConnectionTests.FakeConnections _connections = new();
	private readonly OpsRotaPlusStepsOptions _options = new();
	private readonly Dictionary<string, Func<object?[], object?>> _data = [];
	private readonly Dictionary<string, Func<object?[], object?>> _alerts = [];
	private readonly HashSet<AlertNotificationKey> _claimed = [];
	private readonly HashSet<AlertNotificationKey> _sent = [];
	private readonly List<AlertEvent> _events = [];
	private readonly ServiceCollection _services = new();
	private Alert? _alert = NewAlert(AlertStatus.Open, Run);
	private int _completionsToFail;

	public EscalationNotifyStepsTests()
	{
		_services.AddSingleton<IOpsRotaPlusEmailNotificationService>(_providers);
		_services.AddSingleton<IOpsRotaPlusSmsNotificationService>(_providers);
		_services.AddSingleton<IOpsRotaPlusSmsStatusService>(_providers);
		_services.AddSingleton<IOpsRotaPlusPhoneCallNotificationService>(_providers);
		_services.AddSingleton<IOpsRotaPlusPushNotificationService>(_providers);
		_services.AddSingleton<IOpsRotaPlusSlackNotificationService>(_providers);
		_services.AddSingleton<IOpsRotaPlusTeamsNotificationService>(_providers);
		_services.AddSingleton<IConnectionSource>(_connections);
		_services.AddSingleton<IConnectionHttpClientProvider>(_connections);

		_alerts["GetAsync"] = _ => Task.FromResult(_alert);
		_alerts["ClaimNotificationAsync"] = arguments =>
		{
			lock (_claimed)
			{
				AlertNotificationKey key = (AlertNotificationKey)arguments[0]!;
				_claimed.Add(key);
				return Task.FromResult(!_sent.Contains(key));
			}
		};
		_alerts["CompleteNotificationAsync"] = arguments =>
		{
			lock (_claimed)
			{
				if (_completionsToFail-- > 0)
				{
					throw new TimeoutException("The store is down.");
				}

				_sent.Add((AlertNotificationKey)arguments[0]!);
				return Task.CompletedTask;
			}
		};
		_alerts["AppendEventAsync"] = arguments =>
		{
			_events.Add((AlertEvent)arguments[0]!);
			return Task.CompletedTask;
		};
	}

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	public void Dispose()
		=> _connections.Dispose();

	// A channel that answers a message id gives it back, so that the delivery can be checked.
	[Theory]
	[InlineData(NotificationType.Email, null)]
	[InlineData(NotificationType.Sms, "sms-1")]
	[InlineData(NotificationType.PhoneCall, "call-1")]
	[InlineData(NotificationType.PushNotification, null)]
	[InlineData(NotificationType.Slack, null)]
	[InlineData(NotificationType.MicrosoftTeams, null)]
	public async Task NotifyRecipient_AcceptedSend_IsMarkedSentUnderItsOccurrence(NotificationType channel, string? messageId)
	{
		NotifyRecipientResultV1 result = await NotifyAsync(channel);

		Assert.Equal(new NotifyRecipientResultV1(AlertNotificationOutcome.Sent, messageId), result);
		(NotificationType used, string address, string text) = Assert.Single(_providers.Sent);
		Assert.Equal((channel, $"address-of-{First:N}"), (used, address));
		Assert.Contains("disk-full", text, StringComparison.Ordinal);
		AlertNotificationKey key = Assert.Single(_sent);
		Assert.Equal((AlertId, First, channel), (key.AlertId, key.UserId, key.Channel));
		Assert.Equal(new NotificationOccurrence { RunNumber = Run, PlanNumber = 2, Repeat = 1, Level = 3, Purpose = AlertNotificationPurpose.Page }, key.Occurrence);
	}

	// False and null are what a service answers when nothing was sent.
	[Theory]
	[InlineData(NotificationType.Email)]
	[InlineData(NotificationType.Sms)]
	[InlineData(NotificationType.PhoneCall)]
	[InlineData(NotificationType.PushNotification)]
	[InlineData(NotificationType.Slack)]
	[InlineData(NotificationType.MicrosoftTeams)]
	public async Task NotifyRecipient_RefusedSend_FailsAndIsNotMarkedSent(NotificationType channel)
	{
		_providers.Accepts = false;

		Exception failure = await FailureAsync(() => NotifyAsync(channel));

		Assert.Contains(First.ToString(), failure.Message, StringComparison.Ordinal);
		Assert.Contains(channel.ToString(), failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("address-of", failure.Message, StringComparison.Ordinal);
		Assert.Empty(_sent);
	}

	[Theory]
	[InlineData(NotificationType.Email)]
	[InlineData(NotificationType.Sms)]
	public async Task NotifyRecipient_ProviderThrows_FailsWithoutItsTextOrException(NotificationType channel)
	{
		_providers.Failure = address => new HttpRequestException($"Cannot reach {address}", null, System.Net.HttpStatusCode.BadGateway);

		Exception failure = await FailureAsync(() => NotifyAsync(channel));

		Assert.Null(failure.InnerException);
		Assert.Contains("status 502", failure.Message, StringComparison.Ordinal);
		Assert.Contains(nameof(FakeProviders), failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("address-of", failure.ToString(), StringComparison.Ordinal);
		Assert.Empty(_sent);
	}

	// A crash after the send and before the mark leaves the row pending, and the retry sends again.
	[Fact]
	public async Task NotifyRecipient_MarkFails_SendsAgain_AndThenOnlyOnce()
	{
		_completionsToFail = 1;

		await Assert.ThrowsAsync<TimeoutException>(() => NotifyAsync(NotificationType.Email));
		NotifyRecipientResultV1 retried = await NotifyAsync(NotificationType.Email);
		NotifyRecipientResultV1 again = await NotifyAsync(NotificationType.Email);

		Assert.Equal(AlertNotificationOutcome.Sent, retried.Outcome);
		Assert.Equal(AlertNotificationOutcome.Duplicate, again.Outcome);
		Assert.Equal(2, _providers.Sent.Count);
	}

	[Theory]
	[InlineData(AlertStatus.Acknowledged, Run, AlertNotificationOutcome.AlertClosed)]
	[InlineData(AlertStatus.Resolved, Run, AlertNotificationOutcome.AlertClosed)]
	[InlineData(AlertStatus.Unacknowledged, Run, AlertNotificationOutcome.AlertClosed)]
	[InlineData(AlertStatus.Open, Run + 1, AlertNotificationOutcome.Superseded)]
	public async Task NotifyRecipient_AlertTakesNoPageFromThisRun_SendsNothing(AlertStatus status, int held, AlertNotificationOutcome outcome)
	{
		_alert = NewAlert(status, held);

		NotifyRecipientResultV1 result = await NotifyAsync(NotificationType.Email);

		Assert.Equal(outcome, result.Outcome);
		Assert.Empty(_providers.Sent);
		Assert.Empty(_claimed);
	}

	[Fact]
	public async Task NotifyRecipient_NoAddress_SendsNothing()
	{
		_resolver.Without.Add(First);

		NotifyRecipientResultV1 result = await NotifyAsync(NotificationType.Sms);

		Assert.Equal(AlertNotificationOutcome.NoAddress, result.Outcome);
		Assert.Empty(_providers.Sent);
		Assert.Empty(_claimed);
	}

	[Theory]
	[InlineData(NotificationType.Email)]
	[InlineData(NotificationType.Webhook)]
	public async Task NotifyRecipient_NoServiceForTheChannel_SaysSo(NotificationType channel)
	{
		_services.Clear();

		NotifyRecipientResultV1 result = await NotifyAsync(channel);

		Assert.Equal(AlertNotificationOutcome.ChannelNotConfigured, result.Outcome);
		Assert.Empty(_claimed);
	}

	// The connection admits steps by name, so the sender needs the name the step runs as.
	[Fact]
	public async Task NotifyRecipient_Webhook_PostsJsonThroughTheConnectionUnderTheStepName()
	{
		_resolver.Address = _ => "ops-hook";
		StepRunContext context = new() { Instance = new WorkflowInstanceId { InstanceId = "instance-1" }, StepName = "OpsRotaPlus/NotifyRecipient" };

		NotifyRecipientResultV1 result = await NotifyAsync(NotificationType.Webhook, context);

		Assert.Equal(AlertNotificationOutcome.Sent, result.Outcome);
		JsonNode posted = JsonNode.Parse(Assert.Single(_connections.Requests).Body)!;
		Assert.Equal(AlertId, posted["alertId"]!.GetValue<Guid>());
		Assert.Contains("disk-full", posted["subject"]!.GetValue<string>(), StringComparison.Ordinal);
		Assert.All(_connections.Asked, asked => Assert.Equal("ops-hook", asked.Name));
		Assert.Contains(("ops-hook", "OpsRotaPlus/NotifyRecipient"), _connections.Asked);
	}

	[Theory]
	[InlineData(AlertStatus.Open, Run, 4)]
	[InlineData(AlertStatus.Unacknowledged, Run, 4)]
	[InlineData(AlertStatus.Open, Run + 1, 4)]
	[InlineData(AlertStatus.Acknowledged, Run, 0)]
	[InlineData(AlertStatus.Resolved, Run, 0)]
	public async Task NotifyFallback_PagesEveryMemberOnEveryChannel_WhileTheAlertTakesAPage(AlertStatus status, int held, int pages)
	{
		_alert = NewAlert(status, held);
		SetUpFallback([NewUser(First, true), NewUser(Second, true), NewUser(GroupId, false)], NotificationType.Email, NotificationType.Sms);

		NotifyFallbackResultV1 result = await FallbackAsync();

		Assert.Equal(pages, result.Notified);
		Assert.Equal(pages, _providers.Sent.Count);
		Assert.All(_sent, key => Assert.Equal(AlertNotificationPurpose.Fallback, key.Occurrence.Purpose));
		Assert.Empty(_events);
	}

	[Fact]
	public async Task NotifyFallback_IsCapped_AndPagesNobodyTwice()
	{
		SetUpFallback([NewUser(Second, true), NewUser(First, true)], NotificationType.Email);
		_options.MaxRecipientsPerLevel = 1;

		NotifyFallbackResultV1 first = await FallbackAsync();
		NotifyFallbackResultV1 again = await FallbackAsync();

		Assert.Equal((1, 1), (first.Notified, again.Notified));
		Assert.Equal($"address-of-{First:N}", Assert.Single(_providers.Sent).Address);
	}

	[Fact]
	public async Task NotifyFallback_OneSendFails_PagesTheOthersAndThenFails()
	{
		SetUpFallback([NewUser(First, true), NewUser(Second, true)], NotificationType.Email);
		_providers.Failure = address => address.EndsWith(First.ToString("N"), StringComparison.Ordinal) ? new InvalidOperationException(address) : null;

		Exception failure = await FailureAsync(FallbackAsync);

		Assert.Equal(Second, Assert.Single(_sent).UserId);
		Assert.Contains(First.ToString(), failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("address-of", failure.ToString(), StringComparison.Ordinal);
		Assert.Empty(_events);
	}

	[Theory]
	[InlineData("no group")]
	[InlineData("no member")]
	[InlineData("no address")]
	public async Task NotifyFallback_NobodyReached_IsRecorded(string cause)
	{
		SetUpFallback(cause == "no member" ? [] : [NewUser(First, true)], NotificationType.Email);
		_options.FallbackGroupId = cause == "no group" ? null : FallbackId;

		if (cause == "no address")
		{
			_resolver.Without.Add(First);
		}

		NotifyFallbackResultV1 result = await FallbackAsync();

		Assert.Equal(0, result.Notified);
		AlertEvent recorded = Assert.Single(_events, entry => entry.Kind != AlertEventKind.NotificationFailed);
		Assert.Equal((AlertId, Run, AlertEventKind.FallbackUnreached), (recorded.AlertId, recorded.RunNumber, recorded.Kind));
	}

	// One post for the group, claimed under the group so that a retry does not post again.
	[Theory]
	[InlineData(NotificationType.Slack)]
	[InlineData(NotificationType.MicrosoftTeams)]
	public async Task NotifyRecipient_Group_PostsOnceToTheGroupsChannel(NotificationType channel)
	{
		_resolver.Groups[GroupId] = "team-room";

		NotifyRecipientResultV1 first = await NotifyGroupAsync(channel);
		NotifyRecipientResultV1 again = await NotifyGroupAsync(channel);

		Assert.Equal((AlertNotificationOutcome.Sent, AlertNotificationOutcome.Duplicate), (first.Outcome, again.Outcome));
		Assert.Equal((channel, "team-room"), (Assert.Single(_providers.Sent).Channel, _providers.Sent[0].Address));
		AlertNotificationKey key = Assert.Single(_sent);
		Assert.Equal((GroupId, (Guid?)null, channel), (key.GroupId!.Value, key.UserId, key.Channel));
	}

	[Fact]
	public async Task NotifyRecipient_GroupWithoutAChannel_AnswersNoAddress()
	{
		NotifyRecipientResultV1 result = await NotifyGroupAsync(NotificationType.Slack);

		Assert.Equal(AlertNotificationOutcome.NoAddress, result.Outcome);
		Assert.Empty(_providers.Sent);
		Assert.Empty(_claimed);
	}

	[Fact]
	public async Task NotifyRecipient_GroupPostRefused_FailsNamingTheGroupAndIsNotMarkedSent()
	{
		_resolver.Groups[GroupId] = "team-room";
		_providers.Accepts = false;

		Exception failure = await FailureAsync(() => NotifyGroupAsync(NotificationType.Slack));

		Assert.Contains($"group {GroupId}", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("team-room", failure.Message, StringComparison.Ordinal);
		Assert.Empty(_sent);
	}

	// Channels for which the fallback group has no address of its own go to the members, e-mail always.
	[Fact]
	public async Task NotifyFallback_GroupWithAChannel_PostsOnceThereAndPagesTheMembersOnTheOthers()
	{
		SetUpFallback([NewUser(First, true), NewUser(Second, true)], NotificationType.Slack, NotificationType.Email);
		_resolver.Groups[FallbackId] = "fallback-room";

		NotifyFallbackResultV1 result = await FallbackAsync();

		Assert.Equal(3, result.Notified);
		Assert.Equal("fallback-room", Assert.Single(_providers.Sent, sent => sent.Channel == NotificationType.Slack).Address);
		Assert.Equal(2, _providers.Sent.Count(sent => sent.Channel == NotificationType.Email));
		Assert.Equal(FallbackId, Assert.Single(_sent, key => key.Channel == NotificationType.Slack).GroupId);
	}

	[Fact]
	public async Task NotifyFallback_GroupWithoutAChannel_PagesEachMember()
	{
		SetUpFallback([NewUser(First, true), NewUser(Second, true)], NotificationType.Slack);

		NotifyFallbackResultV1 result = await FallbackAsync();

		Assert.Equal(2, result.Notified);
		Assert.Equal([$"address-of-{First:N}", $"address-of-{Second:N}"], _providers.Sent.Select(sent => sent.Address).Order());
		Assert.All(_sent, key => Assert.NotNull(key.UserId));
	}

	[Fact]
	public async Task NotifyFallback_RetryAfterAnotherSendFailed_DoesNotPostToTheGroupAgain()
	{
		SetUpFallback([NewUser(First, true)], NotificationType.Slack, NotificationType.Email);
		_resolver.Groups[FallbackId] = "fallback-room";
		_providers.Failure = address => address == "fallback-room" ? null : new InvalidOperationException(address);
		await FailureAsync(FallbackAsync);
		_providers.Failure = _ => null;

		NotifyFallbackResultV1 retried = await FallbackAsync();

		Assert.Equal(2, retried.Notified);
		Assert.Single(_providers.Sent, sent => sent.Address == "fallback-room");
	}

	// A group post that fails is not replaced by pages to the members: the group has a channel.
	[Fact]
	public async Task NotifyFallback_GroupPostFails_PagesNoMemberOnThatChannel()
	{
		SetUpFallback([NewUser(First, true)], NotificationType.Slack);
		_resolver.Groups[FallbackId] = "fallback-room";
		_providers.Accepts = false;

		Exception failure = await FailureAsync(FallbackAsync);

		Assert.Contains($"group {FallbackId}", failure.Message, StringComparison.Ordinal);
		Assert.Equal("fallback-room", Assert.Single(_providers.Sent).Address);
		Assert.Equal(AlertEventKind.FallbackUnreached, Assert.Single(_events).Kind);
	}

	[Theory]
	[InlineData(SmsStatus.Delivered, DeliveryOutcomeV1.Delivered)]
	[InlineData(SmsStatus.Failed, DeliveryOutcomeV1.Failed)]
	[InlineData(SmsStatus.Undelivered, DeliveryOutcomeV1.Failed)]
	[InlineData(SmsStatus.PartiallyDelivered, DeliveryOutcomeV1.Failed)]
	[InlineData(SmsStatus.Cancelled, DeliveryOutcomeV1.Failed)]
	[InlineData(SmsStatus.Queued, DeliveryOutcomeV1.Unknown)]
	[InlineData(SmsStatus.Sent, DeliveryOutcomeV1.Unknown)]
	public async Task CheckDelivery_Sms_AnswersWhatTheProviderReports(SmsStatus status, DeliveryOutcomeV1 outcome)
	{
		_providers.SmsStatus = status;

		Assert.Equal(outcome, await CheckAsync(NotificationType.Sms));
	}

	[Theory]
	[InlineData(PhoneCallStatus.Completed, DeliveryOutcomeV1.Delivered)]
	[InlineData(PhoneCallStatus.Busy, DeliveryOutcomeV1.Failed)]
	[InlineData(PhoneCallStatus.NoAnswer, DeliveryOutcomeV1.Failed)]
	[InlineData(PhoneCallStatus.Failed, DeliveryOutcomeV1.Failed)]
	[InlineData(PhoneCallStatus.Cancelled, DeliveryOutcomeV1.Failed)]
	[InlineData(PhoneCallStatus.Ringing, DeliveryOutcomeV1.Unknown)]
	public async Task CheckDelivery_PhoneCall_AnswersWhatTheProviderReports(PhoneCallStatus status, DeliveryOutcomeV1 outcome)
	{
		_providers.CallStatus = status;

		Assert.Equal(outcome, await CheckAsync(NotificationType.PhoneCall));
	}

	[Fact]
	public async Task CheckDelivery_NothingToAsk_OrANewerRun_SaysSo()
	{
		Assert.Equal(DeliveryOutcomeV1.Unknown, await CheckAsync(NotificationType.Email));

		_alert = NewAlert(AlertStatus.Open, Run + 1);
		Assert.Equal(DeliveryOutcomeV1.Superseded, await CheckAsync(NotificationType.Sms));

		_alert = NewAlert(AlertStatus.Open, Run);
		_services.Clear();
		Assert.Equal(DeliveryOutcomeV1.Unknown, await CheckAsync(NotificationType.Sms));
	}

	[Fact]
	public async Task CheckDelivery_ProviderThrows_FailsWithoutItsText()
	{
		_providers.Failure = _ => new InvalidOperationException("+1 425 555 0100");

		Exception failure = await FailureAsync(() => CheckAsync(NotificationType.Sms));

		Assert.Null(failure.InnerException);
		Assert.DoesNotContain("555", failure.ToString(), StringComparison.Ordinal);
	}

	private static async Task<Exception> FailureAsync<T>(Func<Task<T>> call)
	{
		Exception failure = await Assert.ThrowsAnyAsync<Exception>(call).ConfigureAwait(true);
		Assert.Equal("NotificationFailedException", failure.GetType().Name);
		return failure;
	}

	// The provider is built for each call, so that a test can take services away first.
	private OpsRotaPlusEscalationSteps Steps()
	{
		ServiceProvider provider = _services.BuildServiceProvider();
		IOptions<OpsRotaPlusStepsOptions> options = Options.Create(_options);

		return new OpsRotaPlusEscalationSteps(
			ScriptedProxy.Create<IOpsRotaPlusDataOperations>(_data, out _),
			ScriptedProxy.Create<IOpsRotaPlusAlertStore>(_alerts, out _),
			ScriptedProxy.Create<IOpsRotaPlusSlaStore>([], out _),
			new OpsRotaPlusMessageComposer(),
			new EscalationSender(provider, _resolver, new WebhookConnectionSender(provider, options), options),
			options,
			NullLogger<OpsRotaPlusEscalationSteps>.Instance);
	}

	private Task<NotifyRecipientResultV1> NotifyAsync(NotificationType channel, StepRunContext? context = null)
		=> Steps().NotifyRecipientAsync(new NotifyRecipientRequestV1(AlertId, Run, 2, 1, 3, First, channel, null), context, Token);

	// Recorded by the attempt that succeeds, so the retries of the step do not record it again.
	[Fact]
	public async Task NotifyFallback_MemberOrChannelThatCannotBePaged_IsRecordedOnce()
	{
		SetUpFallback([NewUser(First, true), NewUser(Second, true)], NotificationType.Email, NotificationType.Sms);
		_resolver.Without.Add(First);
		_providers.Failure = address => address == $"address-of-{Second:N}" ? new InvalidOperationException(address) : null;
		await FailureAsync(FallbackAsync);
		Assert.DoesNotContain(_events, entry => entry.Kind == AlertEventKind.NotificationFailed);
		_providers.Failure = _ => null;

		await FallbackAsync();

		Assert.Equal(
			[$"Fallback, user {First}, Email: no address", $"Fallback, user {First}, Sms: no address"],
			_events.Where(entry => entry.Kind == AlertEventKind.NotificationFailed).Select(entry => entry.Detail!).Order(StringComparer.Ordinal));
	}

	[Fact]
	public async Task NotifyFallback_ChannelWithoutAService_IsRecorded()
	{
		SetUpFallback([NewUser(First, true)], NotificationType.Email);
		_services.RemoveAll<IOpsRotaPlusEmailNotificationService>();

		NotifyFallbackResultV1 result = await FallbackAsync();

		Assert.Equal(0, result.Notified);
		Assert.Equal(
			$"Fallback, user {First}, Email: no service for the channel",
			Assert.Single(_events, entry => entry.Kind == AlertEventKind.NotificationFailed).Detail);
	}

	private Task<NotifyRecipientResultV1> NotifyGroupAsync(NotificationType channel)
		=> Steps().NotifyRecipientAsync(new NotifyRecipientRequestV1(AlertId, Run, 2, 1, 3, null, channel, GroupId), null, Token);

	private Task<NotifyFallbackResultV1> FallbackAsync()
		=> Steps().NotifyFallbackAsync(new NotifyFallbackRequestV1(AlertId, Run, 2), null, Token);

	private Task<DeliveryOutcomeV1> CheckAsync(NotificationType channel)
		=> Steps().CheckDeliveryAsync(new CheckDeliveryRequestV1(AlertId, Run, First, channel, "message-1"), Token);

	private void SetUpFallback(User[] members, params NotificationType[] channels)
	{
		_options.FallbackGroupId = FallbackId;

		foreach (NotificationType channel in channels)
		{
			_options.FallbackChannels.Add(channel);
		}

		_data["GetActiveUsersInGroupAsync"] = _ => Task.FromResult<IReadOnlyList<User>>(members);
	}

	private static Alert NewAlert(AlertStatus status, int runNumber) => new()
	{
		Id = AlertId,
		AssignmentGroupId = GroupId,
		DedupKey = "disk-full",
		Status = status,
		RunNumber = runNumber,
		Severity = AlertSeverity.High,
		Data = new JsonObject(),
		OpenedAt = DateTime.UnixEpoch,
	};

	private static User NewUser(Guid id, bool active) => new()
	{
		Id = id,
		UserId = id.ToString("N"),
		Email = "person@example.com",
		Metadata = new JsonObject(),
		IsActive = active,
		CreatedAt = DateTime.UnixEpoch,
		UpdatedAt = DateTime.UnixEpoch,
	};

	private sealed class Resolver : IOpsRotaPlusContactResolver
	{
		public HashSet<Guid> Without { get; } = [];

		public Func<Guid, string> Address { get; set; } = id => $"address-of-{id:N}";

		public Task<string?> ResolveUserAddressAsync(Guid userId, NotificationType channel, CancellationToken cancellationToken = default)
			=> Task.FromResult(Without.Contains(userId) ? null : Address(userId));

		public Dictionary<Guid, string> Groups { get; } = [];

		public Task<string?> ResolveGroupAddressAsync(Guid groupId, NotificationType channel, CancellationToken cancellationToken = default)
			=> Task.FromResult(Groups.GetValueOrDefault(groupId));
	}
}
