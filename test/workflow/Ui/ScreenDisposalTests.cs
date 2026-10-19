// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Covers a screen that is left while it still reads what it shows: what it was waiting for ends, and nothing of it throws
/// or renders afterwards. A screen that is left is disposed, and what it reads on after that must not ask the token of its
/// lifetime, which its disposed source no longer gives out.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ScreenDisposalTests : WorkflowUiTestContext
{
	private static readonly TimeSpan _busyLimit = TimeSpan.FromSeconds(10);

	[Fact]
	public async Task TheDashboard_LeftAsItsPermissionsArrive_ThrowsNothing()
	{
		HeldAuthentication permissions = HoldThePermissions();
		Render<DashboardView>();

		await LeaveAsThePermissionsArriveAsync(permissions).ConfigureAwait(true);

		await AssertNoExceptionAsync().ConfigureAwait(true);
	}

	[Fact]
	public async Task TheHubSwitcher_LeftAsItsPermissionsArrive_ThrowsNothing()
	{
		HeldAuthentication permissions = HoldThePermissions();
		Render<WorkflowHubSwitcher>();

		await LeaveAsThePermissionsArriveAsync(permissions).ConfigureAwait(true);

		await AssertNoExceptionAsync().ConfigureAwait(true);
	}

	[Fact]
	public async Task TheInstance_LeftAsItsPermissionsArrive_ThrowsNothing()
	{
		HeldAuthentication permissions = HoldThePermissions();
		Render<InstanceDetailView>(parameters => parameters.Add(view => view.InstanceId, "i-1"));

		await LeaveAsThePermissionsArriveAsync(permissions).ConfigureAwait(true);

		await AssertNoExceptionAsync().ConfigureAwait(true);
	}

	[Fact]
	public async Task TheInstance_LeftWhileItIsRead_ThrowsNothing()
	{
		TaskCompletionSource<ApiResponse<WorkflowInstanceResponse>> instance = new();
		ApiClient.GetWorkflowPending = instance.Task;
		IRenderedComponent<InstanceDetailView> cut = Render<InstanceDetailView>(parameters => parameters.Add(view => view.InstanceId, "i-1"));
		cut.WaitForAssertion(() => Assert.Contains("get:default:i-1", ApiClient.Calls));

		await DisposeComponentsAsync().ConfigureAwait(true);
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(new WorkflowInstanceResponse
		{
			InstanceId = "i-1",
			ExecutionId = "e-1",
			Name = "Sample",
			Status = "Running",
			CreatedTime = DateTimeOffset.UtcNow,
			LastUpdatedTime = DateTimeOffset.UtcNow,
		});
		instance.SetResult(ApiClient.GetWorkflowResponse);

		await AssertNoExceptionAsync().ConfigureAwait(true);
	}

	[Fact]
	public async Task TheWorkers_LeftAsTheirPermissionsArrive_ThrowsNothing()
	{
		HeldAuthentication permissions = HoldThePermissions();
		Render<WorkerListView>();

		await LeaveAsThePermissionsArriveAsync(permissions).ConfigureAwait(true);

		await AssertNoExceptionAsync().ConfigureAwait(true);
	}

	[Fact]
	public async Task TheEntities_LeftAsTheirPermissionsArrive_ThrowsNothing()
	{
		HeldAuthentication permissions = HoldThePermissions();
		Render<EntityListView>();

		await LeaveAsThePermissionsArriveAsync(permissions).ConfigureAwait(true);

		await AssertNoExceptionAsync().ConfigureAwait(true);
	}

	[Fact]
	public async Task TheEntity_LeftAsItsPermissionsArrive_ThrowsNothing()
	{
		HeldAuthentication permissions = HoldThePermissions();
		Render<EntityDetailView>(parameters => parameters
			.Add(view => view.EntityName, "counter")
			.Add(view => view.EntityKey, "key"));

		await LeaveAsThePermissionsArriveAsync(permissions).ConfigureAwait(true);

		await AssertNoExceptionAsync().ConfigureAwait(true);
	}

	// A screen that is left can still be waiting when the services of its circuit are disposed, and Blazor sets its parameters
	// all the same once what it waited for ends. The clock here is refused from the moment the screen is left, as a disposed
	// provider refuses it.
	[Fact]
	public async Task TheInstanceList_LeftAsItsPermissionsArrive_AsksNothingOfItsServices()
	{
		bool gone = false;
		Services.AddTransient<TimeProvider>(_ => gone ? throw new ObjectDisposedException(nameof(IServiceProvider)) : TimeProvider.System);
		HeldAuthentication permissions = HoldThePermissions();
		Render<InstanceListView>();

		gone = true;
		await LeaveAsThePermissionsArriveAsync(permissions).ConfigureAwait(true);

		await AssertNoExceptionAsync().ConfigureAwait(true);
	}

	// The switcher takes its client from the services only once the user is known, so the client is refused in the same way.
	[Fact]
	public async Task TheHubSwitcher_LeftAsItsPermissionsArrive_AsksNothingOfItsServices()
	{
		bool gone = false;
		Services.AddTransient<IWorkflowApiClient>(_ => gone ? throw new ObjectDisposedException(nameof(IServiceProvider)) : ApiClient);
		HeldAuthentication permissions = HoldThePermissions();
		Render<WorkflowHubSwitcher>();

		gone = true;
		await LeaveAsThePermissionsArriveAsync(permissions).ConfigureAwait(true);

		await AssertNoExceptionAsync().ConfigureAwait(true);
	}

	// Every question about a permission first asks who the user is, which is answered when the test says so; the discovery
	// document is there at once. It offers every feature, so that a screen goes through every one of its questions.
	private HeldAuthentication HoldThePermissions()
	{
		OfferFeatures([.. typeof(WorkflowApiFeatureNames)
			.GetFields(BindingFlags.Public | BindingFlags.Static)
			.Where(static field => field.IsLiteral)
			.Select(static field => (string)field.GetRawConstantValue()!)]);
		HeldAuthentication authentication = new();
		Services.AddSingleton<AuthenticationStateProvider>(authentication);

		return authentication;
	}

	/// <summary>
	/// Lets the permissions arrive while the screen is still there, and disposes the screen before it goes on: the renderer
	/// is kept busy, the disposal is queued behind that, and the user is then named, so that what the screen resumes with is
	/// queued behind the disposal.
	/// </summary>
	private async Task LeaveAsThePermissionsArriveAsync(HeldAuthentication authentication)
	{
		Assert.True(authentication.IsAsked, "The screen waits for no permission.");

		CancellationToken cancellationToken = Xunit.TestContext.Current.CancellationToken;
		using ManualResetEventSlim gate = new();
		TaskCompletionSource busy = new(TaskCreationOptions.RunContinuationsAsynchronously);

		// The renderer runs what is handed to it at once, on the thread that hands it over, while it is idle. Keeping it busy
		// takes a thread that waits, so it gets one of its own rather than one of the pool.
		Task blocked = Task.Factory.StartNew(
			() => Renderer.Dispatcher.InvokeAsync(() =>
			{
				busy.SetResult();
				gate.Wait(_busyLimit, cancellationToken);
			}),
			cancellationToken,
			TaskCreationOptions.LongRunning,
			TaskScheduler.Default).Unwrap();
		await busy.Task.WaitAsync(_busyLimit, cancellationToken).ConfigureAwait(true);
		Task disposal = Renderer.Dispatcher.InvokeAsync(DisposeComponentsAsync);

		// Answered on a thread without a synchronization context: everything that waits runs there, up to where the screen
		// queues for the renderer. So the screen has queued once this task is done.
		await Task.Run(authentication.Answer, cancellationToken).ConfigureAwait(true);
		gate.Set();
		await blocked.ConfigureAwait(true);
		await disposal.ConfigureAwait(true);
	}

	// What the screen resumes with has run once the renderer has run something that was queued after it.
	private async Task AssertNoExceptionAsync()
	{
		await Renderer.Dispatcher.InvokeAsync(static () => { }).ConfigureAwait(true);

		if (Renderer.UnhandledException.IsCompleted)
		{
			Exception exception = await Renderer.UnhandledException.ConfigureAwait(true);

			Assert.Fail($"The screen threw after it was left: {exception}");
		}
	}

	/// <summary>Names the user only when the test says so.</summary>
	private sealed class HeldAuthentication : AuthenticationStateProvider
	{
		// Without RunContinuationsAsynchronously, so that what waits runs on the thread that answers.
		private readonly TaskCompletionSource<AuthenticationState> _state = new();

		public bool IsAsked { get; private set; }

		public override Task<AuthenticationState> GetAuthenticationStateAsync()
		{
			IsAsked = true;
			return _state.Task;
		}

		public void Answer() => _state.SetResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "operator")], "test"))));
	}
}
