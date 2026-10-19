// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

using Bunit.TestDoubles;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Ui.Live;

/// <summary>
/// Covers the live service over the real registration of the module: the client it reads through is the one the screens
/// use, built over the credential of the scope, so a sign-in that has ended stops the service as it stops every other call.
/// </summary>
/// <remarks>
/// In a Blazor Server circuit that credential comes from the circuit's authentication state and the server's token store at
/// the moment of each request, and not from the HTTP request that began the circuit, which the tests of the shell's sign-in
/// show; here the credential is a stand-in that answers that the user has to sign in again.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowLiveServiceSignInTests : BunitContext
{
	private readonly ManualClock _clock = new(new DateTimeOffset(2026, 1, 2, 10, 0, 0, TimeSpan.Zero));

	public WorkflowLiveServiceSignInTests()
	{
		JSInterop.Mode = JSRuntimeMode.Loose;
		AddAuthorization().SetAuthorized("operator");
		Services.AddSingleton<TimeProvider>(_clock);
		Services.AddSingleton<IApiCredentialProvider>(new SignInEnded());
		Services.AddWorkflowUi(WorkflowUiTestContext.Configuration());
	}

	[Fact]
	public async Task ASignInThatHasEnded_StopsTheServiceThroughTheClientsOwnReport()
	{
		IWorkflowLiveService service = Services.GetRequiredService<IWorkflowLiveService>();
		IWorkflowApiClient client = Services.GetRequiredService<IWorkflowApiClient>();
		int reads = 0;

		using IDisposable subscription = service.Subscribe("default", "i-1", async (_, token) =>
		{
			Interlocked.Increment(ref reads);

			// The read of a screen: refused by the client itself, which does not even send it.
			ApiResponse<WorkflowInstanceResponse> response = await client.GetWorkflowAsync("default", "i-1", token).ConfigureAwait(false);
			Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);

			return WorkflowLiveFollow.Continue;
		});

		// Reading what the API offers is the first call of the service, and it is refused the same way.
		await UntilAsync(() => service.State.Mode == WorkflowLiveMode.SignInRequired).ConfigureAwait(true);
		Assert.True(Services.GetRequiredService<UiSessionState>().SignInRequired);

		_clock.Advance(TimeSpan.FromMinutes(5));
		Assert.Equal(0, Volatile.Read(ref reads));
		Assert.Empty(_clock.DueTimes);
	}

	private static async Task UntilAsync(Func<bool> condition)
	{
		Stopwatch watch = Stopwatch.StartNew();

		while (!condition())
		{
			if (watch.Elapsed > TimeSpan.FromSeconds(15))
			{
				Assert.Fail("Timed out waiting for the service to stop.");
			}

			await Task.Delay(5, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
		}
	}

	private sealed class SignInEnded : IApiCredentialProvider
	{
		public ValueTask<ApiCredentialResult> GetCredentialAsync(UiDownstreamApi api, CancellationToken cancellationToken = default)
			=> ValueTask.FromResult(ApiCredentialResult.RequiresSignIn);
	}
}
