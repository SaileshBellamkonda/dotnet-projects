// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using GoldBull.OpsRotaPlus.Workflow.Escalation;
using GoldBull.OpsRotaPlus.Workflow.HandOver;
using GoldBull.Workflow;
using GoldBull.Workflow.Store;

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// Proves who is told about an override, what counts as sent and that neither history nor a failure holds an address or
/// the text of a provider. The expectations are the rules of a hand-over notice: it goes to the personal channels of the
/// person, is retried, takes <see langword="false"/> as not sent and marks the override after the first confirmed send.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HandOverNoticeTests
{
	[Fact]
	public async Task NotifyAsync_ForAnAddedOverride_SendsToTheNewPersonAndMarksIt()
	{
		HandOverHost host = await HandOverHost.StartAsync(new FakeProviders()).ConfigureAwait(true);
		await using (host.ConfigureAwait(true))
		{
			await host.NotifyAsync(cancelled: false, HandOverHost.NewUserId).ConfigureAwait(true);

			WorkflowStatus status = await host.ElapseToTheEndAsync(cancelled: false, moveClock: false).ConfigureAwait(true);

			Assert.Equal(WorkflowStatus.Completed, status);
			(NotificationType channel, string address, string text) = Assert.Single(host.Providers.Sent);
			Assert.Equal((NotificationType.Email, "new@example.com"), (channel, address));
			Assert.Contains("Network", text, StringComparison.Ordinal);
			Assert.Contains("Ada", text, StringComparison.Ordinal);
			Assert.Equal([HandOverHost.OverrideId], host.Overrides.Notified);
		}
	}

	[Fact]
	public async Task NotifyAsync_WhenTheProviderAnswersFalse_TriesAgainAndMarksOnlyAConfirmedSend()
	{
		FakeProviders providers = new() { Accepts = false };
		HandOverHost host = await HandOverHost.StartAsync(providers).ConfigureAwait(true);
		await using (host.ConfigureAwait(true))
		{
			await host.NotifyAsync(cancelled: false, HandOverHost.NewUserId).ConfigureAwait(true);
			await host.WaitForSendsAsync(1).ConfigureAwait(true);
			Assert.Empty(host.Overrides.Notified);
			providers.Accepts = true;

			Assert.Equal(WorkflowStatus.Completed, await host.ElapseToTheEndAsync(cancelled: false).ConfigureAwait(true));
			Assert.Equal([HandOverHost.OverrideId], host.Overrides.Notified);
		}
	}

	[Fact]
	public async Task NotifyAsync_WhenTheProviderThrows_KeepsItsTextOutOfHistoryAndNeverMarks()
	{
		FakeProviders providers = new() { Failure = static address => new InvalidOperationException($"secret refusal of {address}") };
		HandOverHost host = await HandOverHost.StartAsync(providers).ConfigureAwait(true);
		await using (host.ConfigureAwait(true))
		{
			await host.NotifyAsync(cancelled: false, HandOverHost.NewUserId).ConfigureAwait(true);

			Assert.Equal(WorkflowStatus.Failed, await host.ElapseToTheEndAsync(cancelled: false).ConfigureAwait(true));
			Assert.Empty(host.Overrides.Notified);
			IReadOnlyList<string> history = await host.HistoryAsync(cancelled: false).ConfigureAwait(true);
			Assert.NotEmpty(history);
			Assert.All(history, static entry =>
			{
				Assert.DoesNotContain("secret", entry, StringComparison.Ordinal);
				Assert.DoesNotContain("example.com", entry, StringComparison.Ordinal);
				Assert.DoesNotContain("Ada", entry, StringComparison.Ordinal);
			});
		}
	}

	[Fact]
	public async Task NotifyAsync_ForACancelledOverride_TellsEveryRecipientAndMarksNothing()
	{
		HandOverHost host = await HandOverHost.StartAsync(new FakeProviders()).ConfigureAwait(true);
		await using (host.ConfigureAwait(true))
		{
			host.Overrides.CancelledAt = DateTime.UtcNow;

			await host.NotifyAsync(cancelled: true, HandOverHost.NewUserId, HandOverHost.ReplacedUserId).ConfigureAwait(true);

			Assert.Equal(WorkflowStatus.Completed, await host.ElapseToTheEndAsync(cancelled: true, moveClock: false).ConfigureAwait(true));
			Assert.Equal(["ada@example.com", "new@example.com"], host.Providers.Sent.Select(static sent => sent.Address).Order(StringComparer.Ordinal));
			Assert.All(host.Providers.Sent, static sent => Assert.Contains("cancelled", sent.Text, StringComparison.Ordinal));
			Assert.Empty(host.Overrides.Notified);
		}
	}

	[Fact]
	public async Task NotifyAsync_ForAnOverrideCancelledBeforeTheSend_SaysNothingAboutTakingOver()
	{
		HandOverHost host = await HandOverHost.StartAsync(new FakeProviders()).ConfigureAwait(true);
		await using (host.ConfigureAwait(true))
		{
			host.Overrides.CancelledAt = DateTime.UtcNow;

			await host.NotifyAsync(cancelled: false, HandOverHost.NewUserId).ConfigureAwait(true);

			Assert.Equal(WorkflowStatus.Completed, await host.ElapseToTheEndAsync(cancelled: false, moveClock: false).ConfigureAwait(true));
			Assert.Empty(host.Providers.Sent);
		}
	}

	[Fact]
	public async Task NotifyAsync_Again_StartsNoSecondNotice()
	{
		HandOverHost host = await HandOverHost.StartAsync(new FakeProviders()).ConfigureAwait(true);
		await using (host.ConfigureAwait(true))
		{
			await host.NotifyAsync(cancelled: false, HandOverHost.NewUserId).ConfigureAwait(true);
			await host.NotifyAsync(cancelled: false, HandOverHost.NewUserId).ConfigureAwait(true);

			Assert.Equal(WorkflowStatus.Completed, await host.ElapseToTheEndAsync(cancelled: false, moveClock: false).ConfigureAwait(true));
			Assert.Single(host.Providers.Sent);
		}
	}
}
