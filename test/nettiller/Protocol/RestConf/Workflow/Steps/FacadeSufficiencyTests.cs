// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using TestKitTime = GoldBull.NetTiller.Testing.ManualTimeProvider;

namespace GoldBull.NetTiller.Protocol.RestConf.Workflow.Steps;

/// <summary>
/// Tests that the facade of <c>NetTiller.Workflow.Steps</c> is enough for the steps of the RESTCONF pack: the assemblies that the satellite references, and a package that exists only in the tests and is written against the public surface of the facade alone, in a
/// credential domain that has the RESTCONF protocol and no session protocol, gets the deadline, the scrubbing of the secrets of that domain, the failure reasons and the bound on the output.
/// </summary>
/// <remarks>
/// <para>
/// The probe package is registered with the pack <c>Probe</c> and the owner <c>Probe.Steps</c>, through the public call of the facade, and has no <c>InternalsVisibleTo</c> grant from the facade or from NetTiller.Core, so every case here is reached through the
/// public surface: that is what a package outside NetTiller has, and it is what the satellite of the RESTCONF pack was written with.
/// </para>
/// </remarks>
public sealed class FacadeSufficiencyTests
{
	private const string USERNAME = "operator";

	private const string PASSWORD = "Sup3rS3cret!";

	private static ServiceProvider Host(Func<DeviceStepContext, CancellationToken, Task<string>> behavior, TimeProvider? time = null)
	{
		ServiceCollection collection = new();
		if (time is not null)
		{
			_ = collection.AddSingleton(time);
		}

		_ = collection.AddNetTiller(options =>
		{
			options.Host = RestConfStepHost.HOST;
			options.Username = USERNAME;
			options.Password = PASSWORD;
		}).UseRestConfProtocol();
		_ = collection.AddWorkflowWorker(builder => builder.AddContributedSteps<IProbeSteps>("Probe", "Probe.Steps", null, context => new ProbeSteps(context, behavior)));
		return collection.BuildServiceProvider();
	}

	private static Task<string> Run(DeviceStepContext context, Func<CancellationToken, Task<string>> body, DeviceStepRunOptions options, CancellationToken token)
		=> context.Runner.RunAsync(ProbeSteps.NAME, context.Runner.ResolveTarget(null), body, options, token);

	/// <summary>
	/// Verifies that the satellite references the workflow, NetTiller and RESTCONF assemblies that its layout names and no other assembly of the product: no Durable Task layer, no other protocol package, and no assembly of an app.
	/// </summary>
	[Fact]
	public void TheSatellite_ReferencesOnlyTheAssembliesOfItsLayout()
	{
		// Act
		string[] referenced = [.. typeof(RestConfWorkflowStepsWorkerBuilderExtensions).Assembly.GetReferencedAssemblies().Select(static name => name.Name!).Where(static name => name.StartsWith("GoldBull.", StringComparison.Ordinal)).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(
			[
				"GoldBull.NetTiller.Core",
				"GoldBull.NetTiller.Protocol.RestConf",
				"GoldBull.NetTiller.Protocol.RestConf.Workflow.Abstractions",
				"GoldBull.NetTiller.Workflow.Abstractions",
				"GoldBull.NetTiller.Workflow.Steps",
				"GoldBull.Workflow",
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
			(context, token) => Run(
				context,
				async inner =>
				{
					await Task.Delay(Timeout.Infinite, inner).ConfigureAwait(true);
					return "never";
				},
				new DeviceStepRunOptions { ChangesDevice = false, Timeout = TimeSpan.FromSeconds(30) },
				token),
			time);
		IProbeSteps probe = provider.GetRequiredService<IProbeSteps>();

		// Act
		Task<string> running = probe.RunAsync(TestContext.Current.CancellationToken);
		time.Advance(TimeSpan.FromSeconds(30));
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => running.WaitAsync(TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal("[NT:Timeout] The step exceeded its timeout of 00:00:30.", failure.Message);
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
		await using ServiceProvider provider = Host((context, _) => Task.FromResult(context.Runner.Scrub($"password {PASSWORD} header Basic {basic} node eth0")));

		// Act
		string scrubbed = await provider.GetRequiredService<IProbeSteps>().RunAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.DoesNotContain(PASSWORD, scrubbed, StringComparison.Ordinal);
		Assert.DoesNotContain(basic, scrubbed, StringComparison.Ordinal);
		Assert.EndsWith("node eth0", scrubbed, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a failure that a package creates through the runner carries the code, the scrubbed message and, for a step that changes the device, the rollback token, and that the output is cut at the limit of the domain with the flag that says so.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task CreateFailureAndBoundOutput_GiveTheReasonAndTheCut()
	{
		// Arrange
		await using ServiceProvider provider = Host((context, _) =>
		{
			(string? cut, bool truncated) = context.Runner.BoundOutput(new string('x', 70_000));
			throw context.Runner.CreateFailure(ProbeSteps.NAME, null, DeviceErrorCodes.CONFIG_REJECTED, $"The device said {PASSWORD}; the answer had {cut!.Length} characters and was cut: {truncated}.", deviceMayHaveChanged: true);
		});

		// Act
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => provider.GetRequiredService<IProbeSteps>().RunAsync(TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal("[NT:ConfigRejected] [NT:Rollback=Unknown] The device said ***; the answer had 65536 characters and was cut: True.", failure.Message);
	}
}
