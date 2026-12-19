// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests exercise the experimental runner and payload redaction

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>
/// The runner while the output of the container is redacted: it opens only an endpoint whose protocol redacts typed payloads, and gives each open the redactor of its protocol.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceOperationRunnerRedactionTests
{
	private static readonly DeviceEndpointDescriptor _redacting = new() { Key = "echo", DefaultPort = 7, AcceptedSecrets = TransportSecretKinds.Token, PayloadRedaction = true };

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that every call that connects refuses an endpoint without payload redaction while the output is redacted, before governance is asked, a lease is claimed or anything is sent.
	/// </summary>
	/// <param name="call">The call.</param>
	[Theory]
	[InlineData("open")]
	[InlineData("run")]
	[InlineData("dry-run")]
	[InlineData("probe")]
	public async Task RedactedOutput_AndAProtocolThatDoesNotRedact_IsRefusedBeforeAnything(string call)
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		IDeviceOperationRunner runner = Redacted(rig);
		DeviceEndpointRequest request = rig.NewRequest("secret-host.example");
		DeviceOperationSpec spec = call == "dry-run" ? OperationRunnerRig.Write with { DryRun = true } : OperationRunnerRig.Read;

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(
			async () =>
			{
				switch (call)
				{
					case "open":
						_ = await runner.OpenEndpointAsync(request, Ct);
						break;
					case "probe":
						_ = await runner.ProbeAsync(request, Ct);
						break;
					default:
						_ = await runner.RunAsync(request, spec, OperationRunnerRig.ReadWork, Ct);
						break;
				}
			});

		// Assert
		Assert.Equal("This endpoint cannot be opened while the output of the container is redacted: its protocol does not redact typed payloads.", refusal.Message);
		Assert.DoesNotContain("secret-host.example", refusal.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain("token-fake", refusal.ToString(), StringComparison.Ordinal);
		Assert.Empty(rig.Leases.Requests);
		Assert.Equal((0, 0L), (rig.Device.ConnectionsOpened, rig.Device.BytesReceived));
		Assert.Empty(rig.Sinks.GuardCalls);
		Assert.Empty(rig.Sinks.PolicyCalls);
	}

	/// <summary>
	/// Verifies that a protocol that redacts its payloads is opened while the output is redacted.
	/// </summary>
	[Fact]
	public async Task RedactedOutput_AndAProtocolThatRedacts_IsOpened()
	{
		// Arrange
		await using OperationRunnerRig rig = new() { Descriptor = _redacting };
		IDeviceOperationRunner runner = Redacted(rig);

		// Act
		DeviceOperationOutcome<string> outcome = await runner.RunAsync(rig.NewRequest(), OperationRunnerRig.Read, OperationRunnerRig.ReadWork, Ct);
		DeviceProbeResult probe = await runner.ProbeAsync(rig.NewRequest(), Ct);
		await using DeviceEndpointLease lease = await runner.OpenEndpointAsync(rig.NewRequest(), Ct);

		// Assert
		Assert.Equal("reply-fake", outcome.Value);
		Assert.True(probe.Connected);
		Assert.IsType<NameBasedPayloadRedactor>(lease.PayloadRedactor);
	}

	/// <summary>
	/// Verifies that with the output not redacted a protocol is opened whether it redacts or not.
	/// </summary>
	/// <param name="redacts">Whether the protocol redacts.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task OutputNotRedacted_OpensEitherProtocol(bool redacts)
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		if (redacts)
		{
			rig.Descriptor = _redacting;
		}

		// Act
		await using DeviceEndpointLease lease = await rig.Runner.OpenEndpointAsync(rig.NewRequest(), Ct);

		// Assert
		Assert.IsType<NameBasedPayloadRedactor>(lease.PayloadRedactor);
	}

	/// <summary>
	/// Verifies that the first registered redactor that handles the protocol is used, and the one by name when none does.
	/// </summary>
	[Fact]
	public async Task Redactor_IsTheFirstRegisteredThatHandlesTheProtocol()
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		PackageRedactor other = new("another-protocol");
		PackageRedactor first = new("echo");
		PackageRedactor second = new("echo");
		IDeviceOperationRunner runner = Build(rig, services => services.AddSingleton<IPayloadRedactor>(other).AddSingleton<IPayloadRedactor>(first).AddSingleton<IPayloadRedactor>(second));
		IDeviceOperationRunner unclaimed = Build(rig, services => services.AddSingleton<IPayloadRedactor>(other));

		// Act
		await using DeviceEndpointLease lease = await runner.OpenEndpointAsync(rig.NewRequest(), Ct);
		await using DeviceEndpointLease byName = await unclaimed.OpenEndpointAsync(rig.NewRequest("dev-2"), Ct);

		// Assert
		Assert.Same(first, lease.PayloadRedactor);
		Assert.IsType<NameBasedPayloadRedactor>(byName.PayloadRedactor);
		Assert.Equal((1, 0), (first.Asked, second.Asked));
	}

	/// <summary>
	/// Verifies that each open, also a one-shot one, asks for the redactor of its protocol once.
	/// </summary>
	[Fact]
	public async Task Redactor_IsResolvedOncePerOpen()
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		PackageRedactor redactor = new("echo");
		IDeviceOperationRunner runner = Build(rig, services => services.AddSingleton<IPayloadRedactor>(redactor));

		// Act
		_ = await runner.RunAsync(rig.NewRequest(), OperationRunnerRig.Read, OperationRunnerRig.ReadWork, Ct);
		await using DeviceEndpointLease lease = await runner.OpenEndpointAsync(rig.NewRequest(), Ct);
		_ = await runner.RunAsync(lease, OperationRunnerRig.Read, OperationRunnerRig.ReadWork, Ct);

		// Assert
		Assert.Equal(2, redactor.Asked);
	}

	/// <summary>
	/// Verifies that a redactor that fails while it is asked stops the open before anything is claimed or connected.
	/// </summary>
	[Fact]
	public async Task Redactor_ThatFailsWhileItIsAsked_StopsTheOpen()
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		IDeviceOperationRunner runner = Build(rig, static services => services.AddSingleton<IPayloadRedactor>(new PackageRedactor(protocol: null)));

		// Act
		_ = await Assert.ThrowsAsync<InvalidOperationException>(async () => await runner.RunAsync(rig.NewRequest(), OperationRunnerRig.Read, OperationRunnerRig.ReadWork, Ct));

		// Assert
		Assert.Empty(rig.Leases.Requests);
		Assert.Equal(0, rig.Device.ConnectionsOpened);
	}

	/// <summary>
	/// Verifies that the default redactor of a credential domain has the names of that domain and masks the secrets that its contributors register.
	/// </summary>
	[Fact]
	public async Task DefaultRedactor_IsThatOfTheCredentialDomain()
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		ServiceProvider services = rig.Build(
			collection => collection
				.AddKeyedSingleton<ISecretsContributor>("lab", new Secrets("registered-fake"))
				.Configure<PayloadRedactionOptions>("lab", static options => options.RedactedNames.Add("pin")),
			serviceKey: "lab");
		await using DeviceEndpointLease lease = await services.GetRequiredKeyedService<IDeviceOperationRunner>("lab").OpenEndpointAsync(rig.NewRequest(), Ct);

		// Act
		OperationPayload redacted = lease.PayloadRedactor!.Redact(
			new OperationPayload(PayloadFormat.Json, """{"pin":"1234","note":"registered-fake"}"""), new PayloadRedactionContext("echo", "echo.get", IsRequest: true));

		// Assert
		Assert.DoesNotContain("1234", redacted.Content, StringComparison.Ordinal);
		Assert.DoesNotContain("registered-fake", redacted.Content, StringComparison.Ordinal);
		Assert.Contains("note", redacted.Content, StringComparison.Ordinal);
	}

	private static IDeviceOperationRunner Redacted(OperationRunnerRig rig) =>
		rig.Build(configure: static options => options.RedactCommandOutput = true).GetRequiredService<IDeviceOperationRunner>();

	private static IDeviceOperationRunner Build(OperationRunnerRig rig, Action<IServiceCollection> services) => rig.Build(services).GetRequiredService<IDeviceOperationRunner>();

	// A redactor of one protocol; without a protocol it fails when it is asked.
	private sealed class PackageRedactor(string? protocol) : IPayloadRedactor
	{
		public int Asked { get; private set; }

		public bool Handles(string key)
		{
			Asked++;
			return protocol is null ? throw new InvalidOperationException("failure-fake") : string.Equals(key, protocol, StringComparison.Ordinal);
		}

		public OperationPayload Redact(OperationPayload payload, PayloadRedactionContext context) => payload;
	}

	private sealed class Secrets(string secret) : ISecretsContributor
	{
		public IEnumerable<string?> GetSecrets() => [secret];
	}
}
