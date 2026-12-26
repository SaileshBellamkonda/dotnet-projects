// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.OpsRotaPlus.Workflow.Internal;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// Tests the Slack and Teams steps over a fake contact resolver and fake services.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ChannelStepsTests
{
	// Seeded as the address and quoted by the failing fakes.
	private const string Address = "jane.doe@example.com";

	private static readonly Guid Id = Guid.Parse("00000000-0000-0000-0000-000000000001");

	private readonly FakeResolver _resolver = new() { Address = Address };
	private readonly FakeProvider _provider = new();

	public static TheoryData<string> Lookups => ["slack-user", "slack-group", "teams-user", "teams-group"];

	public static TheoryData<string> Sends => ["slack-user", "slack-group", "slack-target", "teams-user", "teams-group", "teams-target"];

	[Theory]
	[InlineData("slack-user", NotificationType.Slack, false, Address)]
	[InlineData("slack-group", NotificationType.Slack, true, Address)]
	[InlineData("teams-user", NotificationType.MicrosoftTeams, false, Address)]
	[InlineData("teams-group", NotificationType.MicrosoftTeams, true, Address)]
	public async Task Send_PassesTheAddressOfTheTargetKindToTheService(string operation, NotificationType channel, bool group, string expected)
	{
		bool sent = await Run(Steps(), operation);

		Assert.True(sent);
		Assert.Equal((group, channel), Assert.Single(_resolver.Asked));
		Assert.Equal(expected, _provider.Recipient);
	}

	// Slack targets are named in the options; a Teams target is the channel key that the adapter knows.
	[Theory]
	[InlineData("slack-target", "C0123")]
	[InlineData("teams-target", "ops")]
	public async Task Send_Target_PassesTheConfiguredChannel(string operation, string expected)
	{
		Assert.True(await Run(Steps(), operation));
		Assert.Equal(expected, _provider.Recipient);
		Assert.Empty(_resolver.Asked);
	}

	[Fact]
	public async Task SendSlackMessageToTarget_UnknownName_AnswersNotSent()
	{
		Assert.False(await Steps().SendSlackMessageToTargetAsync("nobody", "text", TestContext.Current.CancellationToken));
		Assert.Null(_provider.Recipient);
	}

	[Theory]
	[MemberData(nameof(Lookups))]
	public async Task Send_NoAddress_AnswersNotSentWithoutCallingTheService(string operation)
	{
		_resolver.Address = null;

		Assert.False(await Run(Steps(), operation));
		Assert.Null(_provider.Recipient);
	}

	[Theory]
	[MemberData(nameof(Sends))]
	public async Task Send_ServiceAnswersNotSent_PassesTheAnswerOn(string operation)
	{
		_provider.Refuses = true;

		Assert.False(await Run(Steps(), operation));
	}

	[Theory]
	[MemberData(nameof(Sends))]
	public async Task Send_ProviderThrows_FailsWithoutTheProvidersText(string operation)
	{
		_provider.Failure = new InvalidOperationException($"Cannot send to {Address}", new InvalidOperationException(Address));

		NotificationFailedException exception = await Assert.ThrowsAsync<NotificationFailedException>(() => Run(Steps(), operation));

		Assert.Null(exception.InnerException);
		Assert.DoesNotContain(Address, exception.ToString(), StringComparison.Ordinal);
		Assert.Contains(nameof(FakeProvider), exception.Message, StringComparison.Ordinal);
	}

	[Theory]
	[MemberData(nameof(Lookups))]
	public async Task Send_ResolverThrows_FailsWithoutTheResolversText(string operation)
	{
		_resolver.Failure = new InvalidOperationException(Address, new InvalidOperationException(Address));

		NotificationFailedException exception = await Assert.ThrowsAsync<NotificationFailedException>(() => Run(Steps(), operation));

		Assert.Null(exception.InnerException);
		Assert.DoesNotContain(Address, exception.ToString(), StringComparison.Ordinal);
		Assert.Contains(Id.ToString(), exception.Message, StringComparison.Ordinal);
	}

	[Theory]
	[MemberData(nameof(Sends))]
	public async Task Send_NoService_FailsNamingTheChannel(string operation)
	{
		OpsRotaPlusChannelSteps steps = Steps(new ServiceCollection());

		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(() => Run(steps, operation));

		string channel = operation is "slack-user" or "slack-group" or "slack-target" ? "Slack" : "MicrosoftTeams";
		Assert.Contains($" {channel} ", exception.Message, StringComparison.Ordinal);
	}

	private static async Task<bool> Run(OpsRotaPlusChannelSteps steps, string operation)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		return operation switch
		{
			"slack-user" => await steps.SendSlackMessageToUserAsync(Id, "text", cancellationToken).ConfigureAwait(false),
			"slack-group" => await steps.SendSlackMessageToGroupAsync(Id, "text", cancellationToken).ConfigureAwait(false),
			"slack-target" => await steps.SendSlackMessageToTargetAsync("Operations", "text", cancellationToken).ConfigureAwait(false),
			"teams-user" => await steps.SendTeamsMessageToUserAsync(Id, "text", cancellationToken).ConfigureAwait(false),
			"teams-group" => await steps.SendTeamsMessageToGroupAsync(Id, "text", cancellationToken).ConfigureAwait(false),
			_ => await steps.SendTeamsMessageToTargetAsync("ops", "text", cancellationToken).ConfigureAwait(false),
		};
	}

	private OpsRotaPlusChannelSteps Steps()
		=> Steps(new ServiceCollection()
			.AddKeyedSingleton<IOpsRotaPlusSlackNotificationService>("slack", _provider)
			.AddKeyedSingleton<IOpsRotaPlusTeamsNotificationService>("teams", _provider));

	private OpsRotaPlusChannelSteps Steps(IServiceCollection services)
	{
		OpsRotaPlusStepsOptions options = new() { SlackServiceKey = "slack", TeamsServiceKey = "teams" };
		options.SlackChannels["operations"] = "C0123";
		ServiceProvider provider = services.BuildServiceProvider();

		return new(provider, _resolver, new WebhookConnectionSender(provider, Options.Create(options)), Options.Create(options));
	}

	private sealed class FakeResolver : IOpsRotaPlusContactResolver
	{
		public string? Address { get; set; }

		public Exception? Failure { get; set; }

		public List<(bool Group, NotificationType Channel)> Asked { get; } = [];

		public Task<string?> ResolveUserAddressAsync(Guid userId, NotificationType channel, CancellationToken cancellationToken = default)
			=> Answer(false, channel);

		public Task<string?> ResolveGroupAddressAsync(Guid groupId, NotificationType channel, CancellationToken cancellationToken = default)
			=> Answer(true, channel);

		private Task<string?> Answer(bool group, NotificationType channel)
		{
			Asked.Add((group, channel));
			return Failure is null ? Task.FromResult(Address) : Task.FromException<string?>(Failure);
		}
	}

	private sealed class FakeProvider : IOpsRotaPlusSlackNotificationService, IOpsRotaPlusTeamsNotificationService
	{
		public string? Recipient { get; private set; }

		public bool Refuses { get; set; }

		public Exception? Failure { get; set; }

		public Task<bool> SendSlackMessageAsync(string channelId, string message, CancellationToken cancellationToken = default)
			=> Answer(channelId);

		public Task<bool> SendTeamsMessageAsync(string teamsChannelId, string message, CancellationToken cancellationToken = default)
			=> Answer(teamsChannelId);

		private Task<bool> Answer(string recipient)
		{
			Recipient = recipient;
			return Failure is null ? Task.FromResult(!Refuses) : Task.FromException<bool>(Failure);
		}
	}
}
