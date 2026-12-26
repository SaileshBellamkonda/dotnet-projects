// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics;

using GoldBull.Workflow.Ui.Services;

using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace GoldBull.Workflow.Ui.Live;

public sealed partial class WorkflowLiveServiceTests
{
	[Fact]
	public async Task TheChoice_IsReadFromThePreferences()
	{
		_preferences.Values[PREFERENCE] = "\"10s\"";
		await using WorkflowLiveService service = Create();

		await service.InitializeAsync(Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(WorkflowLiveChoice.Every(TimeSpan.FromSeconds(10)), service.State.Choice);
		Assert.Empty(JSInterop.Invocations[WorkflowLiveChoiceStorage.READ_FUNCTION]);
	}

	[Theory]
	[InlineData("garbage")]
	[InlineData("7s")]
	[InlineData("")]
	[InlineData("0s")]
	public async Task AStoredChoiceThatIsNoChoice_LeavesLive(string stored)
	{
		_preferences.Values[PREFERENCE] = JsonSerializer.Serialize(stored);
		await using WorkflowLiveService service = Create();

		await service.InitializeAsync(Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.True(service.State.Choice.IsLive);
	}

	[Theory]
	[InlineData("garbage")]
	[InlineData("7s")]
	[InlineData("")]
	[InlineData("0s")]
	public async Task AnOldValueThatIsNoChoice_IsIgnored(string stored)
	{
		JSInterop.Setup<string?>(WorkflowLiveChoiceStorage.READ_FUNCTION, WorkflowLiveChoiceStorage.LEGACY_KEY).SetResult(stored);
		await using WorkflowLiveService service = Create();

		await service.InitializeAsync(Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.True(service.State.Choice.IsLive);
		Assert.Empty(_preferences.Writes);
		Assert.Empty(JSInterop.Invocations[WorkflowLiveChoiceStorage.REMOVE_FUNCTION]);
	}

	[Fact]
	public async Task AnOldValue_IsCarriedOverOnce_AndItsKeyRemoved()
	{
		JSInterop.Setup<string?>(WorkflowLiveChoiceStorage.READ_FUNCTION, WorkflowLiveChoiceStorage.LEGACY_KEY).SetResult("10s");
		await using WorkflowLiveService first = Create();
		await first.InitializeAsync(Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
		await using WorkflowLiveService second = Create();
		await second.InitializeAsync(Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(WorkflowLiveChoice.Every(TimeSpan.FromSeconds(10)), first.State.Choice);
		Assert.Equal(WorkflowLiveChoice.Every(TimeSpan.FromSeconds(10)), second.State.Choice);
		Assert.Equal((PREFERENCE, "\"10s\""), Assert.Single(_preferences.Writes));
		Assert.Single(JSInterop.Invocations[WorkflowLiveChoiceStorage.READ_FUNCTION]);
		Assert.Equal([WorkflowLiveChoiceStorage.LEGACY_KEY], Assert.Single(JSInterop.Invocations[WorkflowLiveChoiceStorage.REMOVE_FUNCTION]).Arguments);
	}

	[Fact]
	public async Task AnOldValueTheStoreDoesNotTake_StaysWhereItIs()
	{
		JSInterop.Setup<string?>(WorkflowLiveChoiceStorage.READ_FUNCTION, WorkflowLiveChoiceStorage.LEGACY_KEY).SetResult("10s");
		_preferences.FailWrites = true;
		await using WorkflowLiveService service = Create();

		await service.InitializeAsync(Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(WorkflowLiveChoice.Every(TimeSpan.FromSeconds(10)), service.State.Choice);
		Assert.Empty(JSInterop.Invocations[WorkflowLiveChoiceStorage.REMOVE_FUNCTION]);
	}

	// The store does not throw for full storage; it tells through its facet that nothing was kept.
	[Fact]
	public async Task AnOldValueAStoreSaysItDidNotKeep_StaysWhereItIs()
	{
		JSInterop.Setup<string?>(WorkflowLiveChoiceStorage.READ_FUNCTION, WorkflowLiveChoiceStorage.LEGACY_KEY).SetResult("10s");
		await using WorkflowLiveService service = Create(preferences: new RefusingUiPreferenceStore());

		await service.InitializeAsync(Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(WorkflowLiveChoice.Every(TimeSpan.FromSeconds(10)), service.State.Choice);
		Assert.Empty(JSInterop.Invocations[WorkflowLiveChoiceStorage.REMOVE_FUNCTION]);
	}

	[Fact]
	public async Task AStorageThatIsBlocked_LeavesLiveAndTheChoiceStillApplies()
	{
		JSInterop.Setup<string?>(WorkflowLiveChoiceStorage.READ_FUNCTION, WorkflowLiveChoiceStorage.LEGACY_KEY).SetException(new JSException("blocked"));
		_preferences.FailReads = true;
		_preferences.FailWrites = true;
		await using WorkflowLiveService service = Create();

		await service.InitializeAsync(Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.True(service.State.Choice.IsLive);

		await service.SetChoiceAsync(WorkflowLiveChoice.Off, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.True(service.State.Choice.IsOff);
	}

	[Fact]
	public async Task WithNoBrowserToAsk_TheChoiceIsKeptForTheScope()
	{
		// A page that is only rendered ahead has no browser: the store of the kit holds the value in memory.
		NoBrowser runtime = new();
		ServiceCollection services = new();
		services.AddSingleton<IJSRuntime>(runtime);
		services.AddUiPreferences();
		await using ServiceProvider provider = services.BuildServiceProvider();
		await using AsyncServiceScope scope = provider.CreateAsyncScope();
		IUiPreferenceStore preferences = scope.ServiceProvider.GetRequiredService<IUiPreferenceStore>();

		await using (WorkflowLiveService first = Create(preferences: preferences, runtime: runtime))
		{
			await first.SetChoiceAsync(WorkflowLiveChoice.Off, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
			Assert.True(first.State.Choice.IsOff);
		}

		await using WorkflowLiveService second = Create(preferences: preferences, runtime: runtime);
		await second.InitializeAsync(Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.True(second.State.Choice.IsOff);
	}

	[Fact]
	public async Task AChoice_IsKeptUnderOnePreference()
	{
		await using WorkflowLiveService service = Create();

		await service.SetChoiceAsync(WorkflowLiveChoice.Every(TimeSpan.FromSeconds(5)), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal((PREFERENCE, "\"5s\""), Assert.Single(_preferences.Writes));
	}
}
