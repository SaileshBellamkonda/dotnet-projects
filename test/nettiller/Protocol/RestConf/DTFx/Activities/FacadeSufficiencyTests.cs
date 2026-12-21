// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using TestKitTime = GoldBull.NetTiller.Testing.ManualTimeProvider;

namespace GoldBull.NetTiller.Protocol.RestConf.DTFx.Activities;

/// <summary>
/// Tests that the facade of <c>NetTiller.DTFx.Activities</c> is enough for the activities of the RESTCONF pack: the assemblies that the satellite references, and a package that exists only in the tests and is written against the public surface of the facade alone,
/// in a credential domain that has the RESTCONF protocol and no session protocol, gets the deadline, the scrubbing of the secrets of that domain, the failure reasons, the rollback token and the bound on the output.
/// </summary>
/// <remarks>
/// <para>
/// The probe package is registered with the pack <c>Probe</c> and the owner <c>Probe.Activities</c>, through the public call of the facade, and has no <c>InternalsVisibleTo</c> grant from the facade or from NetTiller.Core, so every case here is reached through the
/// public surface: that is what a package outside NetTiller has, and it is what the satellite of the RESTCONF pack was written with. The Durable Task worker passes an activity no cancellation token, so the deadline is the only bound on how long a body runs.
/// </para>
/// </remarks>
public sealed class FacadeSufficiencyTests
{
	private const string USERNAME = "operator";

	private const string PASSWORD = "Sup3rS3cret!";

	private static readonly DeviceActivityRunOptions _reads = new() { ChangesDevice = false };

	private static readonly DeviceActivityRunOptions _writes = new() { ChangesDevice = true };

	private static ServiceProvider Host(Func<DeviceActivityContext, Task<string>> behavior, TimeProvider? time = null, Action<ServiceCollection>? services = null, Action<NetTillerOptions>? configure = null)
	{
		ServiceCollection collection = new();
		if (time is not null)
		{
			_ = collection.AddSingleton(time);
		}

		_ = collection.AddNetTiller(options =>
		{
			options.Host = RestConfActivityHost.HOST;
			options.Username = USERNAME;
			options.Password = PASSWORD;
			configure?.Invoke(options);
		}).UseRestConfProtocol();
		services?.Invoke(collection);
		_ = collection.AddDurableTaskWorker(builder => builder.AddContributedActivities<IProbeActivities>("Probe", "Probe.Activities", null, context => new ProbeActivities(context, behavior)));
		return collection.BuildServiceProvider();
	}

	private static Task<string> Read(DeviceActivityContext context, Func<CancellationToken, Task<string>> body, DeviceActivityRunOptions options)
		=> context.Runner.RunAsync(ProbeActivities.NAME, context.Runner.ResolveTarget(null), body, options);

	private static Task<string> Run(ServiceProvider provider) => provider.GetRequiredService<IProbeActivities>().RunAsync("go");

	// A run completes on a continuation and not inside Advance, so a run that ended at the deadline is only seen to be complete once the scheduler has run its continuations: yield a bounded number of times, which takes no real time and stops as soon as the run completes.
	private static async Task<bool> CompletesWithinTheYieldsAsync(Task running)
	{
		for (int turn = 0; turn < 1_000 && !running.IsCompleted; turn++)
		{
			await Task.Yield();
		}

		return running.IsCompleted;
	}

	/// <summary>
	/// Verifies that the satellite references the Durable Task, NetTiller and RESTCONF assemblies that its layout names and no other assembly of the product: no workflow layer, no other protocol package, and no assembly of an app.
	/// </summary>
	[Fact]
	public void TheSatellite_ReferencesOnlyTheAssembliesOfItsLayout()
	{
		// Act
		string[] referenced = [.. typeof(RestConfDTFxActivitiesDurableTaskWorkerBuilderExtensions).Assembly.GetReferencedAssemblies().Select(static name => name.Name!).Where(static name => name.StartsWith("GoldBull.", StringComparison.Ordinal)).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(
			[
				"GoldBull.DTFx.Core",
				"GoldBull.NetTiller.Core",
				"GoldBull.NetTiller.DTFx.Abstractions",
				"GoldBull.NetTiller.DTFx.Activities",
				"GoldBull.NetTiller.Protocol.RestConf",
				"GoldBull.NetTiller.Protocol.RestConf.DTFx.Abstractions",
			],
			referenced);
	}

	/// <summary>
	/// Verifies that a body that honors its token is cut off at the deadline of the run on the clock of the host, in a domain that has only the RESTCONF protocol, with the fixed text of the deadline.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task RunAsync_WhenTheBodyHonorsItsToken_EndsAsTimeoutAtTheDeadline()
	{
		// Arrange
		TestKitTime time = new();
		await using ServiceProvider provider = Host(
			static context => Read(
				context,
				async inner =>
				{
					await Task.Delay(Timeout.Infinite, inner).ConfigureAwait(true);
					return "never";
				},
				new DeviceActivityRunOptions { ChangesDevice = false, Timeout = TimeSpan.FromSeconds(30) }),
			time);

		// Act
		IProbeActivities probe = provider.GetRequiredService<IProbeActivities>();
		Task<string> running = probe.RunAsync("go");
		time.Advance(TimeSpan.FromSeconds(30));
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => running.WaitAsync(TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal("[NT:Timeout] The activity exceeded its timeout of 00:00:30.", failure.Message);
	}

	/// <summary>
	/// Verifies that a body that ignores its token ends as <c>Timeout</c> too, once the deadline and the time that Core needs to close a connection have passed, and not before: a hung body cannot hold the activity.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task RunAsync_WhenTheBodyIgnoresItsToken_EndsAsTimeoutAfterTheDeadlineAndTheCloseTimeout()
	{
		// Arrange
		TestKitTime time = new();
		TaskCompletionSource<string> never = new(TaskCreationOptions.RunContinuationsAsynchronously);
		await using ServiceProvider provider = Host(
			context => Read(context, _ => never.Task, new DeviceActivityRunOptions { ChangesDevice = false, Timeout = TimeSpan.FromSeconds(30) }),
			time,
			configure: static options => options.SessionCloseTimeout = TimeSpan.FromSeconds(5));

		// Act
		IProbeActivities probe = provider.GetRequiredService<IProbeActivities>();
		Task<string> running = probe.RunAsync("go");
		time.Advance(TimeSpan.FromSeconds(30));
		bool endedAtTheDeadline = await CompletesWithinTheYieldsAsync(running).ConfigureAwait(true);
		time.Advance(TimeSpan.FromSeconds(5));
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => running.WaitAsync(TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.False(endedAtTheDeadline);
		Assert.Equal("[NT:Timeout] The activity exceeded its timeout of 00:00:30.", failure.Message);
	}

	/// <summary>
	/// Verifies that the runner removes from a text the password of the domain and the credential that the RESTCONF protocol contributes (the Base64 text of the user name and the password, which a device can echo from an <c>Authorization</c> header), and that a
	/// text of another kind is left as it is.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task Scrub_RemovesThePasswordAndTheCredentialOfTheRestConfProtocol()
	{
		// Arrange
		string basic = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{USERNAME}:{PASSWORD}"));
		await using ServiceProvider provider = Host(context => Task.FromResult(context.Runner.Scrub($"password {PASSWORD} header Basic {basic} node eth0")));

		// Act
		string scrubbed = await Run(provider).WaitAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.DoesNotContain(PASSWORD, scrubbed, StringComparison.Ordinal);
		Assert.DoesNotContain(basic, scrubbed, StringComparison.Ordinal);
		Assert.EndsWith("node eth0", scrubbed, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the reason of the failure that the facade raises for an exception of the body holds neither the password nor the credential of the RESTCONF protocol, and that no inner exception is kept.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task RunAsync_WhenTheBodyThrows_RaisesAReasonWithoutThePasswordAndTheCredential()
	{
		// Arrange
		string basic = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{USERNAME}:{PASSWORD}"));
		await using ServiceProvider provider = Host(context => Read(context, _ => throw new InvalidOperationException($"the device printed {PASSWORD} and {basic}"), _reads));

		// Act
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => Run(provider).WaitAsync(TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal("[NT:Unknown] the device printed *** and ***", failure.Message);
		Assert.Null(failure.InnerException);
	}

	/// <summary>
	/// Verifies that a failure that a package creates through the runner carries the code, the scrubbed message and, for a device that may have changed, the rollback token, and that the output is cut at the limit of the domain with the flag that says so.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task CreateFailureAndBoundOutput_GiveTheReasonAndTheCut()
	{
		// Arrange
		await using ServiceProvider provider = Host(context =>
		{
			(string? cut, bool truncated) = context.Runner.BoundOutput(new string('x', 70_000));
			throw context.Runner.CreateFailure(ProbeActivities.NAME, null, DeviceErrorCodes.CONFIG_REJECTED, $"The device said {PASSWORD}; the answer had {cut!.Length} characters and was cut: {truncated}.", deviceMayHaveChanged: true);
		});

		// Act
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => Run(provider).WaitAsync(TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal("[NT:ConfigRejected] [NT:Rollback=Unknown] The device said ***; the answer had 65536 characters and was cut: True.", failure.Message);
	}

	/// <summary>
	/// Verifies that the failure of a run of an activity that changes the device carries the rollback token, and the failure of a run of an activity that only reads carries none: the rule comes from the options of the run.
	/// </summary>
	/// <param name="changesDevice">Whether the activity changes the device.</param>
	/// <param name="expected">The reason of the failure.</param>
	[Theory(Timeout = 30_000)]
	[InlineData(true, "[NT:Unknown] [NT:Rollback=Unknown] boom")]
	[InlineData(false, "[NT:Unknown] boom")]
	public async Task RunAsync_WhenTheBodyFails_CarriesTheTokenOnlyForAnActivityThatChangesTheDevice(bool changesDevice, string expected)
	{
		// Arrange
		await using ServiceProvider provider = Host(context => Read(context, static _ => throw new InvalidOperationException("boom"), changesDevice ? _writes : _reads));

		// Act
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => Run(provider).WaitAsync(TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal(expected, failure.Message);
	}
}
