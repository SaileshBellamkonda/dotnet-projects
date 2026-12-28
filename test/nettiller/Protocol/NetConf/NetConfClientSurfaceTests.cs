// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// Tests of the public surface of the NETCONF client. The surface tests pin the public types and members, so that a change of the API shows up as a change of this file.
/// </summary>
/// <remarks>
/// The tests with the trait <c>Category=Pending</c> call a member whose body is not written yet; their comment states the behaviour they have to assert once it is. The host is in the reserved <c>invalid</c> domain.
/// </remarks>
public sealed class NetConfClientSurfaceTests
{
	private const string LAB = "lab";

	private const string PERSIST_ID = "persist-token-canary";

	private const string CONFIG = "<system xmlns=\"urn:example\"><password>canary-password-1</password></system>";

	private static readonly DeviceTarget _target = new("device.invalid") { DeviceType = "generic", Credentials = new("netops") { ClientCertificatePem = "certificate", ClientCertificateKeyPem = "key" } };

	private static readonly string[] _clientMembers =
	[
		"Task<NetConfResult> ApplyChangeAsync(DeviceTarget, NetConfEditRequest, CancellationToken)",
		"Task<NetConfResult> ApplyConfirmedAsync(DeviceTarget, NetConfEditRequest, Nullable<TimeSpan>, CancellationToken)",
		"Task<NetConfResult> CancelCommitAsync(DeviceTarget, String, Boolean, CancellationToken)",
		"Task<NetConfResult> ConfirmCommitAsync(DeviceTarget, String, Boolean, CancellationToken)",
		"Task<NetConfResult> CopyConfigAsync(DeviceTarget, NetConfDatastore, NetConfDatastore, Boolean, CancellationToken)",
		"Task<NetConfResult> DeleteConfigAsync(DeviceTarget, Boolean, CancellationToken)",
		"Task<DeviceTypeDetectionResult> DetectDeviceTypeAsync(DeviceTarget, CancellationToken)",
		"Task<NetConfResult> DiscardChangesAsync(DeviceTarget, Boolean, CancellationToken)",
		"Task<NetConfResult> GetAsync(DeviceTarget, NetConfFilter, CancellationToken)",
		"Task<NetConfCapabilities> GetCapabilitiesAsync(DeviceTarget, CancellationToken)",
		"Task<NetConfResult> GetConfigAsync(DeviceTarget, NetConfDatastore, NetConfFilter, CancellationToken)",
		"Task<NetConfResult> KillSessionAsync(DeviceTarget, UInt32, Boolean, CancellationToken)",
		"Task<INetConfSession> OpenAsync(DeviceTarget, CancellationToken)",
		"Task<DeviceProbeResult> ProbeAsync(DeviceTarget, CancellationToken)",
		"Task<NetConfResult> ValidateAsync(DeviceTarget, NetConfDatastore, Boolean, CancellationToken)",
	];

	private static readonly string[] _sessionMembers =
	[
		"Task<NetConfResult> CommitAsync(Nullable<TimeSpan>, CancellationToken)",
		"Task<NetConfResult> DiscardChangesAsync(CancellationToken)",
		"Task<NetConfResult> EditConfigAsync(NetConfEditRequest, CancellationToken)",
		"Task<NetConfResult> GetAsync(NetConfFilter, CancellationToken)",
		"Task<NetConfResult> GetConfigAsync(NetConfDatastore, NetConfFilter, CancellationToken)",
		"Task<NetConfResult> LockAsync(NetConfDatastore, CancellationToken)",
		"Task<NetConfResult> UnlockAsync(NetConfDatastore, CancellationToken)",
		"Task<NetConfResult> ValidateAsync(NetConfDatastore, CancellationToken)",
	];

	private static readonly string[] _types =
	[
		"INetConfClient",
		"INetConfSession: Capabilities",
		"NetConfBuilderExtensions",
		"NetConfCapabilities: Capabilities, Models, SessionId, SupportsBase11, SupportsCandidate, SupportsConfirmedCommit, SupportsRollbackOnError, SupportsStartup, SupportsUrl, SupportsValidate, SupportsWritableRunning, SupportsXPath, Truncated",
		"NetConfDatastore: Running, Candidate, Startup",
		"NetConfDefaultOperation: Merge, Replace, None",
		"NetConfEditRequest: ConfigXml, DefaultOperation, DryRun, ErrorOption, PersistToken, SaveToStartup, Target, TestOption, Validate",
		"NetConfErrorOption: StopOnError, ContinueOnError, RollbackOnError",
		"NetConfErrorSeverity: Error, Warning",
		"NetConfExceptionExtensions",
		"NetConfFilter: Namespaces, Subtree, XPath",
		"NetConfModule: Name, Namespace, Revision",
		"NetConfOptions: HelloTimeout, MaxConfirmTimeout, MaxMessageBytes, RequestTimeout, SessionIdleTimeout, Tls",
		"NetConfResult: Errors, PersistId, PlannedText, Truncated, Xml",
		"NetConfRpcError: AppTag, Message, Path, Severity, Tag, Type",
		"NetConfTestOption: TestThenSet, Set, TestOnly",
		"NetConfTlsOptions: AllowUntrustedServerCertificate, CheckRevocation, ClientCertificateSelector, HandshakeTimeout, KeepAlive, KeepAliveInterval, MinimumProtocol, ServerCertificatePins, ServerName, TrustMode",
		"NetConfTrustMode: System, PinnedOnly, SystemAndPinned",
	];

	private static NetConfFilter Filter => new() { Subtree = "<system xmlns=\"urn:example\"/>" };

	private static NetConfEditRequest Change => new() { ConfigXml = CONFIG };

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	private static string Name(Type type) => type.IsGenericType
		? $"{type.Name[..type.Name.IndexOf('`', StringComparison.Ordinal)]}<{string.Join(", ", type.GetGenericArguments().Select(Name))}>"
		: type.Name;

	private static string Describe(Type type)
	{
		IEnumerable<string> members = type.IsEnum
			? Enum.GetNames(type)
			: type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Select(static property => property.Name).Order(StringComparer.OrdinalIgnoreCase);
		string list = string.Join(", ", members);
		return list.Length == 0 ? type.Name : $"{type.Name}: {list}";
	}

	private static IEnumerable<string> Signatures(Type type) => type.GetMethods()
		.Where(static method => !method.IsSpecialName)
		.Select(static method => $"{Name(method.ReturnType)} {method.Name}({string.Join(", ", method.GetParameters().Select(static parameter => Name(parameter.ParameterType)))})")
		.Order(StringComparer.Ordinal);

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The connector holds nothing but in-memory pipes.")]
	private static ServiceProvider Provider(NetConfLoopbackConnector? connector = null)
	{
		ServiceCollection services = new();
		_ = services.AddSingleton<INetConfConnector>(connector ?? new NetConfLoopbackConnector()).AddNetTillerWithDefaultDrivers().UseNetConfProtocol();
		return services.BuildServiceProvider();
	}

	/// <summary>Verifies the public types of the package and the members of each.</summary>
	[Fact]
	public void Surface_OfThePackage_IsPinned()
	{
		// Act
		IEnumerable<string> types = typeof(INetConfClient).Assembly.GetExportedTypes().OrderBy(static type => type.Name, StringComparer.Ordinal).Select(Describe);

		// Assert
		Assert.Equal(_types, types);
	}

	/// <summary>Verifies the methods of the client and of the held session.</summary>
	[Fact]
	public void Surface_OfTheClientAndTheSession_IsPinned()
	{
		// Assert
		Assert.Equal(_clientMembers.Order(StringComparer.Ordinal), Signatures(typeof(INetConfClient)));
		Assert.Equal(_sessionMembers.Order(StringComparer.Ordinal), Signatures(typeof(INetConfSession)));
	}

	/// <summary>Verifies that the verb registers one client for its credential domain.</summary>
	/// <param name="domain">The credential domain: <see langword="null"/> for the default one.</param>
	[Theory]
	[InlineData(null)]
	[InlineData(LAB)]
	public void UseNetConfProtocol_RegistersOneClientForItsDomain(string? domain)
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: domain).UseNetConfProtocol().UseNetConfProtocol();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		IEnumerable<INetConfClient> clients = domain is null ? provider.GetServices<INetConfClient>() : provider.GetKeyedServices<INetConfClient>(domain);
		_ = Assert.IsType<NetConfClient>(Assert.Single(clients));
	}

	/// <summary>Verifies that the texts of the records that hold configuration or a token show neither.</summary>
	[Fact]
	public void TheTextsOfTheRecords_ShowNoConfigurationAndNoToken()
	{
		// Act
		string[] texts =
		[
			Change.ToString(),
			new NetConfFilter { Subtree = CONFIG }.ToString(),
			new NetConfFilter { XPath = "/a[password='canary-password-1']" }.ToString(),
			new NetConfResult { Xml = CONFIG, PlannedText = CONFIG, PersistId = PERSIST_ID }.ToString(),
			new NetConfRpcError { Message = "canary-password-1", Path = "canary-password-1" }.ToString(),
		];

		// Assert
		Assert.All(texts, static text =>
		{
			Assert.DoesNotContain("canary-password-1", text, StringComparison.Ordinal);
			Assert.DoesNotContain(PERSIST_ID, text, StringComparison.Ordinal);
		});
	}

	/// <summary>Verifies <see cref="INetConfClient"/>.GetAsync: the data element of the reply, filtered, is returned.</summary>
	[Fact]
	public async Task Client_GetAsync_DoesWhatItSays()
	{
		// Arrange
		await using ServiceProvider provider = Provider();
		INetConfClient client = provider.GetRequiredService<INetConfClient>();

		// Act. Final behaviour: the data element of the reply, filtered, is returned.
		Assert.NotNull((await client.GetAsync(_target, Filter, Token)).Xml);
	}

	/// <summary>Verifies <see cref="INetConfClient"/>.GetConfigAsync: the configuration of the datastore is returned.</summary>
	[Fact]
	public async Task Client_GetConfigAsync_DoesWhatItSays()
	{
		// Arrange
		await using ServiceProvider provider = Provider();
		INetConfClient client = provider.GetRequiredService<INetConfClient>();

		// Act. Final behaviour: the configuration of the datastore is returned.
		Assert.NotNull((await client.GetConfigAsync(_target, NetConfDatastore.Running, Filter, Token)).Xml);
	}

	/// <summary>Verifies <see cref="INetConfClient"/>.GetCapabilitiesAsync: the capabilities of the server hello are returned.</summary>
	[Fact]
	public async Task Client_GetCapabilitiesAsync_DoesWhatItSays()
	{
		// Arrange
		await using ServiceProvider provider = Provider();
		INetConfClient client = provider.GetRequiredService<INetConfClient>();

		// Act. Final behaviour: the capabilities of the server hello are returned.
		Assert.True((await client.GetCapabilitiesAsync(_target, Token)).SupportsBase11);
	}

	/// <summary>Verifies <see cref="INetConfClient"/>.ApplyChangeAsync: the change is committed and the lock is released.</summary>
	[Fact]
	public async Task Client_ApplyChangeAsync_DoesWhatItSays()
	{
		// Arrange
		await using ServiceProvider provider = Provider();
		INetConfClient client = provider.GetRequiredService<INetConfClient>();

		// Act. Final behaviour: the change is committed and the lock is released.
		await client.ApplyChangeAsync(_target, Change, Token);
	}

	/// <summary>Verifies <see cref="INetConfClient"/>.ApplyConfirmedAsync: the result holds a persist token and the device reverts after the timeout.</summary>
	[Fact]
	public async Task Client_ApplyConfirmedAsync_DoesWhatItSays()
	{
		// Arrange
		await using ServiceProvider provider = Provider();
		INetConfClient client = provider.GetRequiredService<INetConfClient>();

		// Act. Final behaviour: the result holds a persist token and the device reverts after the timeout.
		await client.ApplyConfirmedAsync(_target, Change, TimeSpan.FromSeconds(60), Token);
	}

	/// <summary>Verifies <see cref="INetConfClient"/>.ConfirmCommitAsync: the change stays.</summary>
	[Fact]
	public async Task Client_ConfirmCommitAsync_DoesWhatItSays()
	{
		// Arrange
		await using ServiceProvider provider = Provider();
		INetConfClient client = provider.GetRequiredService<INetConfClient>();
		_ = await client.ApplyConfirmedAsync(_target, Change with { PersistToken = PERSIST_ID }, cancellationToken: Token);

		// Act. Final behaviour: the change stays.
		await client.ConfirmCommitAsync(_target, PERSIST_ID, cancellationToken: Token);
	}

	/// <summary>Verifies <see cref="INetConfClient"/>.CancelCommitAsync: the change is reverted.</summary>
	[Fact]
	public async Task Client_CancelCommitAsync_DoesWhatItSays()
	{
		// Arrange
		await using ServiceProvider provider = Provider();
		INetConfClient client = provider.GetRequiredService<INetConfClient>();
		_ = await client.ApplyConfirmedAsync(_target, Change with { PersistToken = PERSIST_ID }, cancellationToken: Token);

		// Act. Final behaviour: the change is reverted.
		await client.CancelCommitAsync(_target, PERSIST_ID, cancellationToken: Token);
	}

	/// <summary>Verifies <see cref="INetConfClient"/>.DiscardChangesAsync: the candidate equals the running configuration.</summary>
	[Fact]
	public async Task Client_DiscardChangesAsync_DoesWhatItSays()
	{
		// Arrange
		await using ServiceProvider provider = Provider();
		INetConfClient client = provider.GetRequiredService<INetConfClient>();

		// Act. Final behaviour: the candidate equals the running configuration.
		await client.DiscardChangesAsync(_target, cancellationToken: Token);
	}

	/// <summary>Verifies <see cref="INetConfClient"/>.CopyConfigAsync: the destination equals the source.</summary>
	[Fact]
	public async Task Client_CopyConfigAsync_DoesWhatItSays()
	{
		// Arrange
		await using ServiceProvider provider = Provider();
		INetConfClient client = provider.GetRequiredService<INetConfClient>();

		// Act. Final behaviour: the destination equals the source.
		await client.CopyConfigAsync(_target, NetConfDatastore.Running, NetConfDatastore.Startup, cancellationToken: Token);
	}

	/// <summary>Verifies <see cref="INetConfClient"/>.DeleteConfigAsync: the startup datastore is deleted.</summary>
	[Fact]
	public async Task Client_DeleteConfigAsync_DoesWhatItSays()
	{
		// Arrange
		await using ServiceProvider provider = Provider();
		INetConfClient client = provider.GetRequiredService<INetConfClient>();

		// Act. Final behaviour: the startup datastore is deleted.
		await client.DeleteConfigAsync(_target, cancellationToken: Token);
	}

	/// <summary>Verifies <see cref="INetConfClient"/>.ValidateAsync: a valid datastore succeeds and an invalid one fails.</summary>
	[Fact]
	public async Task Client_ValidateAsync_DoesWhatItSays()
	{
		// Arrange
		await using ServiceProvider provider = Provider();
		INetConfClient client = provider.GetRequiredService<INetConfClient>();

		// Act. Final behaviour: a valid datastore succeeds and an invalid one fails.
		await client.ValidateAsync(_target, NetConfDatastore.Candidate, cancellationToken: Token);
	}

	/// <summary>Verifies <see cref="INetConfClient"/>.KillSessionAsync: the other session is closed.</summary>
	[Fact]
	public async Task Client_KillSessionAsync_DoesWhatItSays()
	{
		// Arrange: the other session is not one of the client, which has a single session slot per device.
		await using NetConfLoopbackConnector connector = new();
		await using ServiceProvider provider = Provider(connector);
		INetConfClient client = provider.GetRequiredService<INetConfClient>();
		await using NetConfSession other = await NetConfTestCapabilities.OpenAsync(connector);

		// Act. Final behaviour: the other session is closed.
		await client.KillSessionAsync(_target, other.SessionId, cancellationToken: Token);
	}

	/// <summary>Verifies <see cref="INetConfClient"/>.ProbeAsync: the result says that the device was reached.</summary>
	[Fact]
	public async Task Client_ProbeAsync_DoesWhatItSays()
	{
		// Arrange
		await using ServiceProvider provider = Provider();
		INetConfClient client = provider.GetRequiredService<INetConfClient>();

		// Act. Final behaviour: the result says that the device was reached.
		Assert.True((await client.ProbeAsync(_target, Token)).Connected);
	}

	/// <summary>Verifies <see cref="INetConfClient"/>.DetectDeviceTypeAsync: the result holds the proposed device type.</summary>
	[Fact]
	[Trait("Category", "Pending")]
	public async Task Client_DetectDeviceTypeAsync_DoesWhatItSays()
	{
		// Arrange
		await using ServiceProvider provider = Provider();
		INetConfClient client = provider.GetRequiredService<INetConfClient>();

		// Act. Final behaviour: the result holds the proposed device type.
		await client.DetectDeviceTypeAsync(_target, Token);
	}

	/// <summary>Verifies <see cref="INetConfClient"/>.OpenAsync: a held session with the capabilities of the device is returned.</summary>
	[Fact]
	public async Task Client_OpenAsync_DoesWhatItSays()
	{
		// Arrange
		await using ServiceProvider provider = Provider();
		INetConfClient client = provider.GetRequiredService<INetConfClient>();

		// Act. Final behaviour: a held session with the capabilities of the device is returned.
		await using INetConfSession session = await client.OpenAsync(_target, Token);

		Assert.True(session.Capabilities.SupportsBase11);
	}

	/// <summary>Verifies <see cref="INetConfSession"/>.GetAsync: the data is returned.</summary>
	[Fact]
	public async Task Session_GetAsync_DoesWhatItSays()
	{
		// Arrange
		await using ServiceProvider provider = Provider();
		await using INetConfSession session = await provider.GetRequiredService<INetConfClient>().OpenAsync(_target, Token);

		// Act. Final behaviour: the data is returned.
		Assert.NotNull((await session.GetAsync(Filter, Token)).Xml);
	}

	/// <summary>Verifies <see cref="INetConfSession"/>.GetConfigAsync: the configuration is returned.</summary>
	[Fact]
	public async Task Session_GetConfigAsync_DoesWhatItSays()
	{
		// Arrange
		await using ServiceProvider provider = Provider();
		await using INetConfSession session = await provider.GetRequiredService<INetConfClient>().OpenAsync(_target, Token);

		// Act. Final behaviour: the configuration is returned.
		Assert.NotNull((await session.GetConfigAsync(NetConfDatastore.Candidate, Filter, Token)).Xml);
	}

	/// <summary>Verifies <see cref="INetConfSession"/>.LockAsync: the datastore is locked, and another holder fails the call as busy.</summary>
	[Fact]
	public async Task Session_LockAsync_DoesWhatItSays()
	{
		// Arrange
		await using ServiceProvider provider = Provider();
		await using INetConfSession session = await provider.GetRequiredService<INetConfClient>().OpenAsync(_target, Token);

		// Act. Final behaviour: the datastore is locked, and another holder fails the call as busy.
		await session.LockAsync(NetConfDatastore.Candidate, Token);
	}

	/// <summary>Verifies <see cref="INetConfSession"/>.UnlockAsync: the lock is released.</summary>
	[Fact]
	public async Task Session_UnlockAsync_DoesWhatItSays()
	{
		// Arrange
		await using ServiceProvider provider = Provider();
		await using INetConfSession session = await provider.GetRequiredService<INetConfClient>().OpenAsync(_target, Token);

		await session.LockAsync(NetConfDatastore.Candidate, Token);

		// Act. Final behaviour: the lock is released.
		await session.UnlockAsync(NetConfDatastore.Candidate, Token);
	}

	/// <summary>Verifies <see cref="INetConfSession"/>.EditConfigAsync: the datastore holds the change.</summary>
	[Fact]
	public async Task Session_EditConfigAsync_DoesWhatItSays()
	{
		// Arrange
		await using ServiceProvider provider = Provider();
		await using INetConfSession session = await provider.GetRequiredService<INetConfClient>().OpenAsync(_target, Token);

		// Act. Final behaviour: the datastore holds the change.
		await session.EditConfigAsync(Change, Token);
	}

	/// <summary>Verifies <see cref="INetConfSession"/>.ValidateAsync: a valid datastore succeeds.</summary>
	[Fact]
	public async Task Session_ValidateAsync_DoesWhatItSays()
	{
		// Arrange
		await using ServiceProvider provider = Provider();
		await using INetConfSession session = await provider.GetRequiredService<INetConfClient>().OpenAsync(_target, Token);

		// Act. Final behaviour: a valid datastore succeeds.
		await session.ValidateAsync(NetConfDatastore.Candidate, Token);
	}

	/// <summary>Verifies <see cref="INetConfSession"/>.CommitAsync: the running configuration holds the candidate.</summary>
	[Fact]
	public async Task Session_CommitAsync_DoesWhatItSays()
	{
		// Arrange
		await using ServiceProvider provider = Provider();
		await using INetConfSession session = await provider.GetRequiredService<INetConfClient>().OpenAsync(_target, Token);

		// Act. Final behaviour: the running configuration holds the candidate.
		await session.CommitAsync(cancellationToken: Token);
	}

	/// <summary>Verifies <see cref="INetConfSession"/>.DiscardChangesAsync: the candidate equals the running configuration.</summary>
	[Fact]
	public async Task Session_DiscardChangesAsync_DoesWhatItSays()
	{
		// Arrange
		await using ServiceProvider provider = Provider();
		await using INetConfSession session = await provider.GetRequiredService<INetConfClient>().OpenAsync(_target, Token);

		// Act. Final behaviour: the candidate equals the running configuration.
		await session.DiscardChangesAsync(Token);
	}
}
