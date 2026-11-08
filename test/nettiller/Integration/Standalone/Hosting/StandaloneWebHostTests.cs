// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Json;

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// The standalone guarantee: the standalone NetTiller product in a real ASP.NET Core application, over real HTTP (Kestrel on a random loopback port) and real SSH (scripted Cisco IOS servers).
/// The application uses plain dependency injection, options bound from configuration and validated on start, a keyed credential domain and the bundled templates, and
/// no workflow engine; this class is the proof, and it replaces the Web sample.
/// </summary>
/// <param name="fixture">The running application.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class StandaloneWebHostTests(StandaloneWebHostFixture fixture) : IClassFixture<StandaloneWebHostFixture>
{
	private const int TIMEOUT_MILLISECONDS = 120_000;

	/// <summary>Name fragments of the assemblies of the workflow engine and of the Durable Task engine, none of which a standalone NetTiller process may load.</summary>
	private static readonly string[] _forbiddenAssemblyMarkers = ["GoldBull.Workflow", "DurableTask", "LLL.", "GoldBull.DTFx"];

	#region Endpoints

	/// <summary>
	/// Verifies that the application answers on the address Kestrel bound and that its health check is healthy.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Health_OverRealHttp_IsHealthy()
	{
		// Arrange
		CancellationToken testToken = TestContext.Current.CancellationToken;

		// Act
		using HttpResponseMessage response = await fixture.Client.GetAsync(new Uri("/health", UriKind.Relative), testToken);

		// Assert
		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal("Healthy", await response.Content.ReadAsStringAsync(testToken));
		Assert.Equal("127.0.0.1", fixture.BaseAddress.Host);
		Assert.NotEqual(0, fixture.BaseAddress.Port);
	}

	/// <summary>
	/// Verifies that the driver list served by the application is the registry of the library, SSH families and Telnet keys alike.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Drivers_ListsEveryDeviceTypeOfTheRegistry()
	{
		// Arrange
		CancellationToken testToken = TestContext.Current.CancellationToken;

		// Act
		string[]? served = await fixture.Client.GetFromJsonAsync<string[]>(new Uri("/drivers", UriKind.Relative), testToken);

		// Assert
		Assert.Equal(AllDrivers.Registry.DeviceTypes, served);
		Assert.Contains("cisco_ios", served!);
		Assert.Contains("juniper_junos", served!);
	}

	/// <summary>
	/// Verifies the whole chain of the standalone product: HTTP request, the injected client, the real SSH session to the scripted IOS device, and the bundled
	/// templates parsing the <c>show version</c> output into records.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Show_WithParse_ReturnsTheIosShowVersionParsedByTheBundledTemplate()
	{
		// Arrange
		CancellationToken testToken = TestContext.Current.CancellationToken;

		// Act
		JsonElement body = await PostShowAsync("/devices", fixture.DefaultServer, "show version", parse: true, testToken);

		// Assert
		Assert.Contains(RealisticShowVersion.VERSION, body.GetProperty("output").GetString(), StringComparison.Ordinal);
		Assert.Equal(JsonValueKind.Null, body.GetProperty("parseError").ValueKind);
		JsonElement record = Assert.Single(body.GetProperty("parsed").EnumerateArray());
		Assert.Equal(RealisticShowVersion.VERSION, record.GetProperty("version").GetString());
		Assert.Equal(RealisticShowVersion.HOSTNAME, record.GetProperty("hostname").GetString());
		Assert.Equal("0x2102", record.GetProperty("config_register").GetString());
		Assert.Equal(RealisticShowVersion.SERIAL, Assert.Single(body.GetProperty("parsedLists")[0].GetProperty("serial").EnumerateArray()).GetString());
	}

	/// <summary>
	/// Verifies that without the parse flag the same call returns the raw output and no records.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Show_WithoutParse_ReturnsTheRawOutputOnly()
	{
		// Arrange
		CancellationToken testToken = TestContext.Current.CancellationToken;

		// Act
		JsonElement body = await PostShowAsync("/devices", fixture.DefaultServer, "show version", parse: false, testToken);

		// Assert
		Assert.Contains(RealisticShowVersion.SERIAL, body.GetProperty("output").GetString(), StringComparison.Ordinal);
		Assert.Equal(JsonValueKind.Null, body.GetProperty("parsed").ValueKind);
	}

	/// <summary>
	/// Verifies that the probe endpoint reports the host key the client pinned, taken from the configuration.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Probe_ReportsThePinnedHostKeyFromConfiguration()
	{
		// Arrange
		CancellationToken testToken = TestContext.Current.CancellationToken;

		// Act
		JsonElement probe = (await fixture.Client.GetFromJsonAsync<JsonElement>(new Uri($"/devices/127.0.0.1/probe?port={fixture.DefaultServer.Port}", UriKind.Relative), testToken));

		// Assert
		Assert.True(probe.GetProperty("connected").GetBoolean());
		Assert.Equal(ScriptedSshServer.HostKeyFingerprintSha256, probe.GetProperty("fingerprint").GetString());
		Assert.StartsWith("SSH-2.0-", probe.GetProperty("serverVersion").GetString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the configuration snapshot endpoint returns the running configuration with its secrets masked, flagged as redacted, with the hash of the raw text.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Config_ReturnsARedactedSnapshot()
	{
		// Arrange
		CancellationToken testToken = TestContext.Current.CancellationToken;

		// Act
		JsonElement snapshot = await fixture.Client.GetFromJsonAsync<JsonElement>(new Uri($"/devices/127.0.0.1/config?port={fixture.DefaultServer.Port}", UriKind.Relative), testToken);

		// Assert
		string text = snapshot.GetProperty("text").GetString()!;
		Assert.True(snapshot.GetProperty("isRedacted").GetBoolean());
		Assert.Contains("<redacted>", text, StringComparison.Ordinal);
		Assert.DoesNotContain("hunter2pass", text, StringComparison.Ordinal);
		Assert.DoesNotContain("S3cretComm", text, StringComparison.Ordinal);
		Assert.Equal(64, snapshot.GetProperty("sha256").GetString()!.Length);
		Assert.Equal("Running", snapshot.GetProperty("source").GetString());
		Assert.Equal("cisco_ios", snapshot.GetProperty("deviceType").GetString());
	}

	#endregion

	#region Credential domains

	/// <summary>
	/// Verifies the keyed credential domain through HTTP: the default route logs in to the default server with the default account, the <c>lab</c> route logs in to the lab
	/// server with its own account (resolved with <c>[FromKeyedServices("lab")]</c>), and each domain is refused by the other's server.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task KeyedRoute_UsesTheLabAccountAndTheDomainsAreIsolated()
	{
		// Arrange
		CancellationToken testToken = TestContext.Current.CancellationToken;
		int defaultLoginsBefore = fixture.DefaultServer.Logins.Count;
		int labLoginsBefore = fixture.LabServer.Logins.Count;

		// Act
		JsonElement fromDefault = await PostShowAsync("/devices", fixture.DefaultServer, "show version", parse: false, testToken);
		JsonElement fromLab = await PostShowAsync("/lab/devices", fixture.LabServer, "show version", parse: false, testToken);
		using HttpResponseMessage defaultToLab = await PostShowResponseAsync("/devices", fixture.LabServer, "show version", testToken);
		using HttpResponseMessage labToDefault = await PostShowResponseAsync("/lab/devices", fixture.DefaultServer, "show version", testToken);

		// Assert
		Assert.Contains(RealisticShowVersion.SERIAL, fromDefault.GetProperty("output").GetString(), StringComparison.Ordinal);
		Assert.Contains(RealisticShowVersion.SERIAL, fromLab.GetProperty("output").GetString(), StringComparison.Ordinal);
		Assert.Equal(HttpStatusCode.BadGateway, defaultToLab.StatusCode);
		Assert.Equal(nameof(DeviceAuthenticationException), (await defaultToLab.Content.ReadFromJsonAsync<JsonElement>(testToken)).GetProperty("error").GetString());
		Assert.Equal(HttpStatusCode.BadGateway, labToDefault.StatusCode);
		Assert.Equal(nameof(DeviceAuthenticationException), (await labToDefault.Content.ReadFromJsonAsync<JsonElement>(testToken)).GetProperty("error").GetString());
		Assert.Equal(defaultLoginsBefore + 1, fixture.DefaultServer.Logins.Count);
		Assert.Equal(labLoginsBefore + 1, fixture.LabServer.Logins.Count);
		Assert.All(fixture.DefaultServer.Logins, user => Assert.Equal(ScriptedCredentials.USER, user));
		Assert.All(fixture.LabServer.Logins, user => Assert.Equal(ScriptedCredentials.LAB_USER, user));
	}

	/// <summary>
	/// Verifies that the options of each domain were bound from the in-memory configuration, the SSH options from the <c>Ssh</c> section of the domain, including the host-key pins
	/// written as <c>host@port</c> (the form a configuration key can take), and that the default and the keyed client are different instances.
	/// </summary>
	[Fact]
	public void Services_BindEachDomainFromConfiguration()
	{
		// Arrange
		IServiceProvider services = fixture.Services;

		// Act
		IOptionsMonitor<NetTillerOptions> monitor = services.GetRequiredService<IOptionsMonitor<NetTillerOptions>>();
		NetTillerOptions defaults = monitor.CurrentValue;
		NetTillerOptions lab = monitor.Get(StandaloneApp.LAB_KEY);
		IOptionsMonitor<SshOptions> sshMonitor = services.GetRequiredService<IOptionsMonitor<SshOptions>>();
		SshOptions defaultSsh = sshMonitor.CurrentValue;
		SshOptions labSsh = sshMonitor.Get(StandaloneApp.LAB_KEY);

		// Assert
		Assert.Equal(ScriptedCredentials.USER, defaults.Username);
		Assert.Equal(ScriptedCredentials.LAB_USER, lab.Username);
		Assert.Equal(TimeSpan.FromSeconds(15), lab.ReadTimeout);
		Assert.Equal(SshHostKeyVerificationMode.Strict, defaultSsh.HostKeyVerification);
		Assert.Equal(SshHostKeyVerificationMode.Strict, labSsh.HostKeyVerification);
		Assert.Equal(ScriptedSshServer.HostKeyFingerprintSha256, defaultSsh.HostKeyFingerprints[$"127.0.0.1@{fixture.LabServer.Port}"]);
		Assert.Equal(ScriptedSshServer.HostKeyFingerprintSha256, labSsh.HostKeyFingerprints[$"127.0.0.1@{fixture.DefaultServer.Port}"]);
		Assert.NotSame(services.GetRequiredService<INetTillerClient>(), services.GetRequiredKeyedService<INetTillerClient>(StandaloneApp.LAB_KEY));
	}

	#endregion

	#region Request abort

	/// <summary>
	/// Verifies that aborting the HTTP request cancels the NetTiller operation that serves it (<c>HttpContext.RequestAborted</c> is the token passed to the client), that the
	/// per-device slot is released, and that the same device works for the next request.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Stall_WhenTheHttpRequestIsAborted_CancelsTheOperationAndReleasesTheSlot()
	{
		// Arrange
		CancellationToken testToken = TestContext.Current.CancellationToken;
		int abortsBefore = fixture.Aborts.Count;
		int stalledBefore = fixture.DefaultServer.StalledLines.Count;
		using CancellationTokenSource abort = CancellationTokenSource.CreateLinkedTokenSource(testToken);
		Uri stall = new($"/stall/127.0.0.1?port={fixture.DefaultServer.Port}", UriKind.Relative);

		// Act
		Task<HttpResponseMessage> request = fixture.Client.GetAsync(stall, abort.Token);
		await WaitForAsync(() => fixture.DefaultServer.StalledLines.Count > stalledBefore, "the command reached the device", testToken);
		await abort.CancelAsync();
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request);
		await WaitForAsync(() => fixture.Aborts.Count > abortsBefore, "the endpoint observed the abort", testToken);
		JsonElement next = await PostShowAsync("/devices", fixture.DefaultServer, "show version", parse: false, testToken);

		// Assert
		Assert.Contains(RealisticShowVersion.SERIAL, next.GetProperty("output").GetString(), StringComparison.Ordinal);
	}

	#endregion

	#region No Workflow Engine

	/// <summary>
	/// Verifies that after the application served every kind of request no assembly of the workflow engine was loaded
	/// into the process: the standalone product needs none of it.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task AfterServingRequests_NoWorkflowOrDurableTaskEngineAssemblyIsLoaded()
	{
		// Arrange
		CancellationToken testToken = TestContext.Current.CancellationToken;
		_ = await PostShowAsync("/devices", fixture.DefaultServer, "show version", parse: true, testToken);
		_ = await PostShowAsync("/lab/devices", fixture.LabServer, "show version", parse: true, testToken);

		// Act
		List<string> loaded =
		[
			.. AppDomain.CurrentDomain.GetAssemblies()
				.Select(static assembly => assembly.GetName().Name ?? string.Empty)
				.Where(static name => _forbiddenAssemblyMarkers.Any(marker => name.Contains(marker, StringComparison.OrdinalIgnoreCase)))
		];

		// Assert
		Assert.True(loaded.Count == 0, "Loaded assemblies that a standalone NetTiller process must not need: " + string.Join(", ", loaded));
		Assert.Contains(AppDomain.CurrentDomain.GetAssemblies(), static assembly => string.Equals(assembly.GetName().Name, "GoldBull.NetTiller.Core", StringComparison.Ordinal));
	}

	#endregion

	private static async Task WaitForAsync(Func<bool> condition, string what, CancellationToken cancellationToken)
	{
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		limit.CancelAfter(TestTime.Soon);
		try
		{
			while (!condition())
			{
				await Task.Delay(TimeSpan.FromMilliseconds(50), limit.Token);
			}
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			Assert.Fail($"Timed out waiting until {what}.");
		}
	}

	private async Task<HttpResponseMessage> PostShowResponseAsync(string prefix, ScriptedSshServer server, string command, CancellationToken cancellationToken) =>
		await fixture.Client.PostAsJsonAsync(new Uri($"{prefix}/127.0.0.1/show?port={server.Port}", UriKind.Relative), new { command, parse = false }, cancellationToken);

	private async Task<JsonElement> PostShowAsync(string prefix, ScriptedSshServer server, string command, bool parse, CancellationToken cancellationToken)
	{
		using HttpResponseMessage response = await fixture.Client.PostAsJsonAsync(
			new Uri($"{prefix}/127.0.0.1/show?port={server.Port}", UriKind.Relative),
			new { command, parse },
			cancellationToken);
		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		return await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
	}
}
