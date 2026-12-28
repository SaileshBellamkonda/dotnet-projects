// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

using GoldBull.NetTiller.Protocol.NetConf.Loopback;

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// Runs the code samples of the NETCONF chapter of the guide (<c>docs/guide/nettiller/22a-netconf.md</c> and <c>22b-netconf-governance-and-operations.md</c>) against the loopback server, in memory, or over a real TLS handshake where the sample is about TLS.
/// </summary>
/// <remarks>
/// Each sample is the text between a <c>// sample:&lt;name&gt;</c> line and the matching <c>// end:&lt;name&gt;</c> line of this file, and the chapter holds that text unchanged under a <c>&lt;!-- sample:&lt;name&gt; --&gt;</c> line, which
/// <see cref="NetConfGuideChapterTests"/> checks. A sample has no assertion of its own: the test that runs it says what the guide promises about it, with RFC 6241, RFC 7589 or the behaviour of the package as the source of the
/// expectation.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetConfGuideSamplesTests
{
	private const string RUNNING =
		"<interfaces xmlns=\"urn:ietf:params:xml:ns:yang:ietf-interfaces\"><interface><name>eth0</name><mtu>1500</mtu></interface></interfaces>";

	// A certificate without its key; the pin is what the openssl commands of the chapter print for it.
	private const string PIN_CERTIFICATE = """
		-----BEGIN CERTIFICATE-----
		MIIBqzCCAVCgAwIBAgIUGJQSBQDgYEX9dTIVQ539u8l4f9EwCgYIKoZIzj0EAwIw
		HDEaMBgGA1UEAwwRbmV0Y29uZi1ndWlkZS1waW4wIBcNMjYxMjI4MTQyODMxWhgP
		MjEyNjEyMDQxNDI4MzFaMBwxGjAYBgNVBAMMEW5ldGNvbmYtZ3VpZGUtcGluMFkw
		EwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAE5j6lsGDfAJS1DLFi3PpQoXM/scLr3W2F
		yblGrT+szTQk02V/akuZRkKgkr1MNtyH4sVCs+AN+XOwrtuKvG0IJKNuMGwwHQYD
		VR0OBBYEFKoXdW1rBGaA9wY5+DelYwNNVNZjMB8GA1UdIwQYMBaAFKoXdW1rBGaA
		9wY5+DelYwNNVNZjMA8GA1UdEwEB/wQFMAMBAf8wGQYDVR0RBBIwEIIOZGV2aWNl
		LmV4YW1wbGUwCgYIKoZIzj0EAwIDSQAwRgIhAPyqdf7hm1Lr4OPoYuzWo5rR1bdX
		iDcpMbEFyq5YUpiFAiEAzxBsE4KCKe2OFhfQhDXHEtxAnb9vVH2AXD3kd6LgFQw=
		-----END CERTIFICATE-----
		""";

	private const string PIN_OF_THE_CERTIFICATE = "ZURUNxnfzgpmh5GYxEGwDEPhKKViZJasa7Me1lU5g5A=";

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	private static NetConfLoopbackConnector Device(params string[] capabilities)
	{
		NetConfLoopbackConnector connector = new(capabilities);
		connector.Server.Datastores.Load("running", RUNNING);
		connector.Server.Datastores.Load("candidate", RUNNING);
		connector.Server.Datastores.Load("startup", RUNNING);
		return connector;
	}

	// A container as a host builds it, with the in-memory connector in place of the TLS one.
	private static ServiceProvider Host(NetConfLoopbackConnector connector, Action<ServiceCollection>? services = null, Action<NetTillerOptions>? core = null, Action<NetConfOptions>? netConf = null)
	{
		ServiceCollection collection = new();
		_ = collection.AddSingleton<INetConfConnector>(connector);
		services?.Invoke(collection);
		_ = collection.AddNetTiller(options =>
			{
				options.DeviceType = "endpoint_only";
				core?.Invoke(options);
			})
			.UseNetConfProtocol(netConf);
		return collection.BuildServiceProvider();
	}

	private static DeviceTarget Target(string host = "device.invalid") =>
		new(host) { Credentials = new DeviceCredentials { ClientCertificatePem = "certificate", ClientCertificateKeyPem = "key" } };

	private static INetConfClient Client(ServiceProvider provider) => provider.GetRequiredService<INetConfClient>();

	private static NetConfEditRequest Mtu(int mtu) => new()
	{
		ConfigXml = $"<interfaces xmlns=\"urn:ietf:params:xml:ns:yang:ietf-interfaces\"><interface><name>eth0</name><mtu>{mtu}</mtu></interface></interfaces>",
	};

	// sample:register-code
	private static ServiceProvider RegisterWithCode()
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller(options => options.DeviceType = "endpoint_only") // a device that has no command line
			.UseNetConfProtocol(options =>
			{
				options.RequestTimeout = TimeSpan.FromSeconds(60);
				options.MaxConfirmTimeout = TimeSpan.FromMinutes(30);
			});
		return services.BuildServiceProvider();
	}
	// end:register-code

	/// <summary>Verifies that the registration of the chapter gives the domain a client that reads the options that it sets.</summary>
	[Fact]
	public void RegisterWithCode_GivesTheDomainAClientAndItsOptions()
	{
		using ServiceProvider provider = RegisterWithCode();

		NetConfOptions options = provider.GetRequiredService<IOptionsMonitor<NetConfOptions>>().Get(Options.DefaultName);
		Assert.Equal((TimeSpan.FromSeconds(60), TimeSpan.FromMinutes(30)), (options.RequestTimeout, options.MaxConfirmTimeout));
		Assert.NotNull(Client(provider));
	}

	// sample:register-configuration
	private static ServiceProvider RegisterFromConfiguration(IConfiguration configuration)
	{
		ServiceCollection services = new();
		_ = services.AddSingleton(configuration);
		_ = services.AddNetTiller("NetTiller")
			.UseNetConfProtocol("NetTiller:NetConf", validateOptionsOnStart: true);
		return services.BuildServiceProvider();
	}
	// end:register-configuration

	/// <summary>Verifies that the section of the chapter binds, the get-only TLS settings included, and passes the validator.</summary>
	[Fact]
	public void RegisterFromConfiguration_BindsTheSection()
	{
		IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
		{
			["NetTiller:DeviceType"] = "endpoint_only",
			["NetTiller:NetConf:RequestTimeout"] = "00:01:00",
			["NetTiller:NetConf:Tls:TrustMode"] = "PinnedOnly",
			["NetTiller:NetConf:Tls:ServerCertificatePins:0"] = PIN_OF_THE_CERTIFICATE,
		}).Build();

		using ServiceProvider provider = RegisterFromConfiguration(configuration);

		NetConfOptions options = provider.GetRequiredService<IOptionsMonitor<NetConfOptions>>().Get(Options.DefaultName);
		Assert.Equal((TimeSpan.FromMinutes(1), NetConfTrustMode.PinnedOnly), (options.RequestTimeout, options.Tls.TrustMode));
		Assert.Equal([PIN_OF_THE_CERTIFICATE], options.Tls.ServerCertificatePins);
		Assert.True(options.Tls.CheckRevocation);
	}

	// sample:pin-code
	private static string PinOf(X509Certificate2 certificate) =>
		Convert.ToBase64String(SHA256.HashData(certificate.PublicKey.ExportSubjectPublicKeyInfo()));
	// end:pin-code

	// sample:pin-options
	private static void TrustOnlyThisKey(NetConfOptions options, string pin)
	{
		options.Tls.TrustMode = NetConfTrustMode.PinnedOnly;
		options.Tls.ServerCertificatePins.Add(pin);
	}
	// end:pin-options

	// sample:credentials
	private static DeviceTarget DeviceWithCertificate(string host, string certificatePem, string keyPem) =>
		new(host)
		{
			Credentials = new DeviceCredentials { ClientCertificatePem = certificatePem, ClientCertificateKeyPem = keyPem },
		};
	// end:credentials

	// sample:certificate-selector
	private static void UseAStoredCertificate(NetConfOptions options, X509Certificate2 certificate) =>
		options.Tls.ClientCertificateSelector = target =>
			target.Host.EndsWith(".lab.example", StringComparison.OrdinalIgnoreCase) ? certificate : null;
	// end:certificate-selector

	/// <summary>Verifies that the code of the chapter computes the pin that the openssl commands of the chapter print for the same certificate (RFC 7469 section 2.4: the SHA-256 of the SPKI).</summary>
	[Fact]
	public void PinOf_IsWhatTheOpenSslCommandsPrint()
	{
		using X509Certificate2 certificate = X509Certificate2.CreateFromPem(PIN_CERTIFICATE);

		Assert.Equal(PIN_OF_THE_CERTIFICATE, PinOf(certificate));
	}

	/// <summary>Verifies that the pin and the PEM credentials of the chapter reach a server over a real TLS handshake with client authentication (RFC 7589 sections 2 and 5).</summary>
	[Fact]
	public async Task PinAndCredentials_ReachTheServerOverTls()
	{
		using NetConfTestCertificates certificates = new();
		X509Certificate2 client = certificates.Client();
		await using NetConfTlsLoopbackFixture fixture = new(certificates.SelfSigned());
		fixture.Server.Datastores.Load("running", RUNNING);
		ServiceCollection services = new();
		_ = services.AddNetTiller(static options => options.DeviceType = "endpoint_only")
			.UseNetConfProtocol(options => TrustOnlyThisKey(options, PinOf(fixture.Certificate)));
		await using ServiceProvider provider = services.BuildServiceProvider();
		DeviceTarget target = DeviceWithCertificate("127.0.0.1", client.ExportCertificatePem(), NetConfTestCertificates.KeyPem(client)) with { Port = fixture.Port };

		NetConfResult result = await Client(provider).GetConfigAsync(target, NetConfDatastore.Running, cancellationToken: Token);

		Assert.Contains("eth0", result.Xml, StringComparison.Ordinal);
	}

	/// <summary>Verifies that a certificate of the selector authenticates the connection in place of PEM texts, and that a host outside it still needs them.</summary>
	[Fact]
	public async Task StoredCertificate_AuthenticatesTheHostsThatItIsFor()
	{
		using NetConfTestCertificates certificates = new();
		X509Certificate2 client = certificates.Client();
		await using NetConfTlsLoopbackFixture fixture = new(certificates.SelfSigned(["device.lab.example", "localhost"]));
		ServiceCollection services = new();
		_ = services.AddNetTiller(static options => options.DeviceType = "endpoint_only")
			.UseNetConfProtocol(options =>
			{
				UseAStoredCertificate(options, client);
				TrustOnlyThisKey(options, PinOf(fixture.Certificate));
			});
		await using ServiceProvider provider = services.BuildServiceProvider();
		Func<DeviceTarget, X509Certificate2?> selector = provider.GetRequiredService<IOptionsMonitor<NetConfOptions>>().Get(Options.DefaultName).Tls.ClientCertificateSelector!;

		Assert.Same(client, selector(new DeviceTarget("Device.LAB.example")));
		Assert.Null(selector(new DeviceTarget("localhost")));
		_ = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => Client(provider).GetAsync(new DeviceTarget("localhost") { Port = fixture.Port }, cancellationToken: Token));
	}

	// sample:get
	private static async Task<string?> ReadInterfaces(INetConfClient client, DeviceTarget target, CancellationToken cancellationToken)
	{
		NetConfFilter filter = new() { Subtree = "<interfaces xmlns=\"urn:ietf:params:xml:ns:yang:ietf-interfaces\"/>" };
		NetConfResult result = await client.GetAsync(target, filter, cancellationToken); // configuration and state
		return result.Xml; // the data element of the reply
	}
	// end:get

	// sample:get-config-xpath
	private static async Task<string?> ReadOneInterface(INetConfClient client, DeviceTarget target, CancellationToken cancellationToken)
	{
		NetConfFilter filter = new()
		{
			XPath = "/if:interfaces/if:interface[if:name='eth0']",
			Namespaces = new Dictionary<string, string> { ["if"] = "urn:ietf:params:xml:ns:yang:ietf-interfaces" },
		};

		// An XPath filter needs the :xpath capability.
		NetConfResult result = await client.GetConfigAsync(target, NetConfDatastore.Running, filter, cancellationToken);
		return result.Xml;
	}
	// end:get-config-xpath

	// sample:capabilities
	private static async Task<bool> CanConfirmCommits(INetConfClient client, DeviceTarget target, CancellationToken cancellationToken)
	{
		NetConfCapabilities capabilities = await client.GetCapabilitiesAsync(target, cancellationToken);
		return capabilities.SupportsCandidate && capabilities.SupportsConfirmedCommit;
	}
	// end:capabilities

	// sample:probe
	private static async Task<bool> AnswersOverNetConf(INetConfClient client, DeviceTarget target, CancellationToken cancellationToken)
	{
		DeviceProbeResult probe = await client.ProbeAsync(target, cancellationToken);
		return probe.Connected;
	}
	// end:probe

	/// <summary>Verifies the reads of the chapter (RFC 6241 sections 6, 7.1, 7.7 and 8.9) and the probe.</summary>
	[Fact]
	public async Task Reads_ReturnWhatTheDeviceHolds()
	{
		await using NetConfLoopbackConnector connector = Device();
		await using ServiceProvider provider = Host(connector);
		INetConfClient client = Client(provider);

		Assert.Contains("<mtu>1500</mtu>", await ReadInterfaces(client, Target(), Token), StringComparison.Ordinal);
		Assert.Contains("<name>eth0</name>", await ReadOneInterface(client, Target(), Token), StringComparison.Ordinal);
		Assert.True(await CanConfirmCommits(client, Target(), Token));
		Assert.True(await AnswersOverNetConf(client, Target(), Token));
	}

	// sample:apply-change
	private static async Task<NetConfResult> SetMtu(INetConfClient client, DeviceTarget target, CancellationToken cancellationToken)
	{
		NetConfEditRequest request = new()
		{
			ConfigXml = """
				<interfaces xmlns="urn:ietf:params:xml:ns:yang:ietf-interfaces">
					<interface><name>eth0</name><mtu>9000</mtu></interface>
				</interfaces>
				""",
			Validate = true, // needs :validate
			SaveToStartup = true, // needs :startup
		};

		// Lock, edit, validate, commit, unlock and copy to startup, all in one session.
		return await client.ApplyChangeAsync(target, request, cancellationToken);
	}
	// end:apply-change

	// sample:running-only
	// Running is edited directly, which needs :writable-running.
	private static Task<NetConfResult> SetMtuOnRunning(INetConfClient client, DeviceTarget target, NetConfEditRequest change, CancellationToken cancellationToken) =>
		client.ApplyChangeAsync(target, change with { Target = NetConfDatastore.Running }, cancellationToken);
	// end:running-only

	// sample:dry-run
	private static async Task<string?> Plan(INetConfClient client, DeviceTarget target, NetConfEditRequest change, CancellationToken cancellationToken)
	{
		NetConfResult plan = await client.ApplyChangeAsync(target, change with { DryRun = true }, cancellationToken);
		return plan.PlannedText; // nothing was sent, and no connection was opened
	}
	// end:dry-run

	/// <summary>Verifies the change of the chapter as one transaction (RFC 6241 sections 7.2, 7.5, 8.3 and 8.6), on running, and as a plan that sends nothing.</summary>
	[Fact]
	public async Task Changes_AreAppliedSavedAndPlanned()
	{
		await using NetConfLoopbackConnector connector = Device();
		await using ServiceProvider provider = Host(connector);
		INetConfClient client = Client(provider);

		string? plan = await Plan(client, Target(), Mtu(1400), Token);
		Assert.Empty(connector.Server.Log);
		Assert.StartsWith("lock candidate\nedit-config candidate <interfaces", plan, StringComparison.Ordinal);
		Assert.EndsWith("\ncommit\nunlock candidate", plan, StringComparison.Ordinal);

		_ = await SetMtu(client, Target(), Token);
		Assert.Contains("<mtu>9000</mtu>", connector.Server.Datastores.Read("running"), StringComparison.Ordinal);
		Assert.Contains("<mtu>9000</mtu>", connector.Server.Datastores.Read("startup"), StringComparison.Ordinal);

		_ = await SetMtuOnRunning(client, Target(), Mtu(1600), Token);
		Assert.Contains("<mtu>1600</mtu>", connector.Server.Datastores.Read("running"), StringComparison.Ordinal);
	}

	// sample:confirmed-commit
	private static async Task<bool> ApplyAndConfirm(
		INetConfClient client, DeviceTarget target, NetConfEditRequest change, Func<CancellationToken, Task<bool>> stillHealthy, CancellationToken cancellationToken)
	{
		// The device reverts the change unless it is confirmed within two minutes.
		NetConfResult pending = await client.ApplyConfirmedAsync(target, change, TimeSpan.FromMinutes(2), cancellationToken);
		if (await stillHealthy(cancellationToken))
		{
			_ = await client.ConfirmCommitAsync(target, pending.PersistId!, cancellationToken: cancellationToken);
			return true;
		}

		_ = await client.CancelCommitAsync(target, pending.PersistId!, cancellationToken: cancellationToken); // reverts at once
		return false;
	}
	// end:confirmed-commit

	// sample:continue-pending
	private static Task<NetConfResult> ApplyAgain(INetConfClient client, DeviceTarget target, NetConfEditRequest change, string token, CancellationToken cancellationToken) =>
		client.ApplyConfirmedAsync(
			target,
			change with { PersistToken = token, ContinuePending = true }, // the same token for every delivery of this one change
			TimeSpan.FromMinutes(2),
			cancellationToken);
	// end:continue-pending

	/// <summary>Verifies the confirmed commit with persist (RFC 6241 section 8.4): confirmed it stays, cancelled it is reverted, and a repeat with the same token continues it (section 8.4.1).</summary>
	[Theory]
	[InlineData(true, "<mtu>1400</mtu>")]
	[InlineData(false, "<mtu>1500</mtu>")]
	public async Task ConfirmedCommit_IsKeptOrReverted(bool healthy, string expected)
	{
		await using NetConfLoopbackConnector connector = Device();
		await using ServiceProvider provider = Host(connector);

		Assert.Equal(healthy, await ApplyAndConfirm(Client(provider), Target(), Mtu(1400), _ => Task.FromResult(healthy), Token));

		Assert.Contains(expected, connector.Server.Datastores.Read("running"), StringComparison.Ordinal);
	}

	/// <summary>Verifies that a second delivery of a change with the token of the first continues the pending commit (RFC 6241 section 8.4.1).</summary>
	[Fact]
	public async Task ApplyAgain_ContinuesThePendingCommit()
	{
		await using NetConfLoopbackConnector connector = Device();
		await using ServiceProvider provider = Host(connector);
		const string token = "change-4711-9c1e2b7a5d3f";

		NetConfResult first = await ApplyAgain(Client(provider), Target(), Mtu(1400), token, Token);
		NetConfResult second = await ApplyAgain(Client(provider), Target(), Mtu(1400), token, Token);

		Assert.Equal((token, token), (first.PersistId, second.PersistId));
	}

	// sample:held-session
	// A failure on the way disposes the session, and the device releases the lock.
	private static async Task EditByHand(INetConfClient client, DeviceTarget target, NetConfEditRequest change, CancellationToken cancellationToken)
	{
		await using INetConfSession session = await client.OpenAsync(target, cancellationToken); // holds the one slot of the device

		_ = await session.LockAsync(NetConfDatastore.Candidate, cancellationToken);
		_ = await session.EditConfigAsync(change, cancellationToken);
		_ = await session.ValidateAsync(NetConfDatastore.Candidate, cancellationToken);
		_ = await session.CommitAsync(cancellationToken: cancellationToken);
		_ = await session.UnlockAsync(NetConfDatastore.Candidate, cancellationToken);
	}
	// end:held-session

	// sample:datastores
	private static async Task TidyDatastores(INetConfClient client, DeviceTarget target, CancellationToken cancellationToken)
	{
		_ = await client.DiscardChangesAsync(target, cancellationToken: cancellationToken); // candidate becomes running again
		_ = await client.ValidateAsync(target, NetConfDatastore.Running, cancellationToken: cancellationToken);
		_ = await client.CopyConfigAsync(target, NetConfDatastore.Running, NetConfDatastore.Startup, cancellationToken: cancellationToken);
		_ = await client.DeleteConfigAsync(target, cancellationToken: cancellationToken); // deletes startup, the one that can be
	}
	// end:datastores

	// sample:kill-session
	// The device releases the locks of the session that it ends.
	private static Task<NetConfResult> EndTheLockHolder(INetConfClient client, DeviceTarget target, uint sessionId, CancellationToken cancellationToken) =>
		client.KillSessionAsync(target, sessionId, cancellationToken: cancellationToken);
	// end:kill-session

	/// <summary>Verifies the held session and the datastore operations of the chapter (RFC 6241 sections 7.3, 7.4, 7.9 and 8).</summary>
	[Fact]
	public async Task HeldSessionAndDatastoreOperations_ChangeTheDevice()
	{
		await using NetConfLoopbackConnector connector = Device();
		await using ServiceProvider provider = Host(connector);
		INetConfClient client = Client(provider);

		await EditByHand(client, Target(), Mtu(1400), Token);
		Assert.Contains("<mtu>1400</mtu>", connector.Server.Datastores.Read("running"), StringComparison.Ordinal);

		await TidyDatastores(client, Target(), Token);
		Assert.Empty(connector.Server.Datastores.Read("startup"));

		await using INetConfSession other = await client.OpenAsync(Target("other.invalid"), Token);
		_ = await other.LockAsync(NetConfDatastore.Candidate, Token);
		_ = await EndTheLockHolder(client, Target(), other.Capabilities.SessionId, Token);
		_ = await client.ApplyChangeAsync(Target(), Mtu(1600), Token);
		Assert.Contains("<mtu>1600</mtu>", connector.Server.Datastores.Read("running"), StringComparison.Ordinal);
	}

	// sample:write-gate
	private sealed class ConfirmedCommitsOnly : ISessionWriteGate
	{
		public List<string> Intents { get; } = [];

		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken)
		{
			Intents.AddRange(request.Writes.Select(static write => write.Text));

			// A plain commit is refused; "netconf commit confirmed timeout=120" passes.
			return ValueTask.FromResult(request.Writes.Any(static write => write.Text == "netconf commit")
				? CommandPolicyDecision.Deny()
				: CommandPolicyDecision.Allow());
		}
	}
	// end:write-gate

	/// <summary>Verifies that the gate is asked with every intent of a change before anything is sent, and reads the intent grammar of the chapter.</summary>
	[Fact]
	public async Task WriteGate_JudgesEveryIntentBeforeAnythingIsSent()
	{
		await using NetConfLoopbackConnector connector = Device();
		ConfirmedCommitsOnly gate = new();
		await using ServiceProvider provider = Host(connector, services => services.AddSingleton<ISessionWriteGate>(gate));
		INetConfClient client = Client(provider);

		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => SetMtu(client, Target(), Token));
		Assert.Empty(connector.Server.Log);
		Assert.Equal(["netconf edit-config candidate interfaces", "netconf commit", "netconf copy-config running startup"], gate.Intents);

		Assert.True(await ApplyAndConfirm(client, Target(), Mtu(1400), _ => Task.FromResult(true), Token));
		Assert.Contains("netconf commit confirmed timeout=120", gate.Intents);
		Assert.Contains("netconf confirm-commit", gate.Intents);
	}

	// sample:deny-dangerous
	private sealed class NoDangerousOperations : ISessionWriteGate
	{
		private static readonly string[] _refused = ["netconf.kill-session", "netconf.delete-config", "netconf.discard-changes", "netconf.copy-config"];

		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken) =>
			ValueTask.FromResult(request.Operation is { OperationName: { } name } && _refused.Contains(name, StringComparer.Ordinal)
				? CommandPolicyDecision.Deny()
				: CommandPolicyDecision.Allow());
	}
	// end:deny-dangerous

	/// <summary>Verifies that a gate on the operation name refuses the four operations before anything is sent, and leaves a change alone.</summary>
	[Fact]
	public async Task DangerousOperationGate_RefusesByName()
	{
		await using NetConfLoopbackConnector connector = Device();
		await using ServiceProvider provider = Host(connector, static services => services.AddSingleton<ISessionWriteGate>(new NoDangerousOperations()));
		INetConfClient client = Client(provider);

		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => client.KillSessionAsync(Target(), 7, cancellationToken: Token));
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => client.DeleteConfigAsync(Target(), cancellationToken: Token));
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => client.DiscardChangesAsync(Target(), cancellationToken: Token));
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => client.CopyConfigAsync(Target(), NetConfDatastore.Running, NetConfDatastore.Startup, cancellationToken: Token));
		Assert.Empty(connector.Server.Log);
		_ = await client.ApplyChangeAsync(Target(), Mtu(1400), Token);
	}

	// sample:capacity
	private static void TwoSlotsForNetConf(ServiceCollection services) =>
		services.Configure<EndpointPoolOptions>(pools => pools.Capacity[NetConfOptions.PROTOCOL_KEY] = 2);
	// end:capacity

	/// <summary>Verifies that with two slots a second call runs while a held session has one.</summary>
	[Fact]
	public async Task Capacity_LetsACallRunBesideAHeldSession()
	{
		await using NetConfLoopbackConnector connector = Device();
		await using ServiceProvider provider = Host(connector, TwoSlotsForNetConf, core: static options => options.SessionAcquireTimeout = TimeSpan.FromSeconds(5));
		await using INetConfSession held = await Client(provider).OpenAsync(Target(), Token);

		Assert.NotNull(await ReadInterfaces(Client(provider), Target(), Token));
	}

	// sample:lock-owner
	private static async Task<uint?> ApplyUnlessLocked(INetConfClient client, DeviceTarget target, NetConfEditRequest change, CancellationToken cancellationToken)
	{
		try
		{
			_ = await client.ApplyChangeAsync(target, change, cancellationToken);
			return null;
		}
		catch (DeviceBusyException busy) when (busy.GetNetConfLockOwner() is { } sessionId)
		{
			return sessionId; // nothing was changed; 0 means a holder that is not a NETCONF session
		}
	}
	// end:lock-owner

	// sample:unknown-outcome
	private static async Task<string?> ApplyConfirmedAndKeepTheToken(INetConfClient client, DeviceTarget target, NetConfEditRequest change, CancellationToken cancellationToken)
	{
		try
		{
			return (await client.ApplyConfirmedAsync(target, change, cancellationToken: cancellationToken)).PersistId;
		}
		catch (DeviceCommitOutcomeUnknownException unknown)
		{
			// The commit was sent and no usable reply came. Read the device, then confirm with this token or let the timer revert.
			return unknown.GetNetConfPersistId();
		}
	}
	// end:unknown-outcome

	/// <summary>Verifies that a denied lock names its holder (RFC 6241 section 7.5) and that a commit without a usable reply keeps its token.</summary>
	[Fact]
	public async Task Failures_NameTheLockOwnerAndKeepTheToken()
	{
		await using NetConfLoopbackConnector connector = Device();
		await using ServiceProvider provider = Host(connector);
		INetConfClient client = Client(provider);
		await using (INetConfSession other = await client.OpenAsync(Target("other.invalid"), Token))
		{
			_ = await other.LockAsync(NetConfDatastore.Candidate, Token);

			Assert.Equal(other.Capabilities.SessionId, await ApplyUnlessLocked(client, Target(), Mtu(1400), Token));
		}

		await connector.SessionsEndedAsync(Token);
		connector.Server.SetReply("commit", "<nothing xmlns=\"urn:example\"/>");

		Assert.NotNull(await ApplyConfirmedAndKeepTheToken(client, Target(), Mtu(1400), Token));
	}

	// sample:detection-row
	private static void DetectVendor(NetConfOptions options) =>
		options.DetectionModules["ex-vendor-system"] = "vendor_os";
	// end:detection-row

	// sample:detect
	private static async Task<string?> DetectDeviceType(INetConfClient client, DeviceTarget target, CancellationToken cancellationToken)
	{
		DeviceTypeDetectionResult detected = await client.DetectDeviceTypeAsync(target, cancellationToken);
		return detected.BestMatch; // "vendor_os", "endpoint_only" when no module matches, null when nothing could be read
	}
	// end:detect

	/// <summary>Verifies the detection by the modules of the hello (RFC 6020 section 5.6.4) with the row of the chapter, and without one.</summary>
	[Theory]
	[InlineData(true, "vendor_os")]
	[InlineData(false, "endpoint_only")]
	public async Task Detect_UsesTheRowsOfTheHost(bool row, string expected)
	{
		await using NetConfLoopbackConnector connector = Device("base:1.1", "ex:1.0?module=ex-vendor-system");
		await using ServiceProvider provider = Host(connector, netConf: row ? DetectVendor : null);

		Assert.Equal(expected, await DetectDeviceType(Client(provider), Target(), Token));
	}

	// sample:transcript
	private static void RecordTranscripts(NetTillerOptions options, DirectoryInfo directory) =>
		options.SessionLogDirectory = directory.FullName;
	// end:transcript

	/// <summary>Verifies that the transcript of the chapter records a confirmed commit without its token.</summary>
	[Fact]
	public async Task Transcript_HoldsNoPersistToken()
	{
		DirectoryInfo directory = Directory.CreateTempSubdirectory("netconf-guide-");
		try
		{
			await using NetConfLoopbackConnector connector = Device();
			string? token;
			await using (ServiceProvider provider = Host(connector, core: options => RecordTranscripts(options, directory)))
			{
				token = await ApplyConfirmedAndKeepTheToken(Client(provider), Target(), Mtu(1400), Token);
			}

			string text = string.Join('\n', directory.GetFiles("*", SearchOption.AllDirectories).Select(static file => File.ReadAllText(file.FullName)));
			Assert.Contains("persist", text, StringComparison.Ordinal);
			Assert.DoesNotContain(token!, text, StringComparison.Ordinal);
		}
		finally
		{
			directory.Delete(recursive: true);
		}
	}
}
