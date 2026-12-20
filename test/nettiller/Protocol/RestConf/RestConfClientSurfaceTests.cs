// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Tests of the public surface of the RESTCONF client. The surface tests pin the public types and members, so that a change of the API shows up as a change of this file. The behaviour tests here need no server: the host is in the reserved <c>invalid</c> domain, so whatever tries to reach it fails.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RestConfClientSurfaceTests
{
	private const string LAB = "lab";

	private const string PATH = "ietf-interfaces:interfaces";

	private static readonly DeviceTarget _target = new("device.invalid", Credentials: new DeviceCredentials("operator", "canary-password-1")) { DeviceType = "generic" };

	private static readonly string[] _clientMembers =
	[
		"Task<RestConfResponse> DeleteAsync(DeviceTarget, RestConfRequest, CancellationToken)",
		"Task<RestConfResponse> DeleteAsync(DeviceEndpointLease, RestConfRequest, CancellationToken)",
		"Task<DeviceTypeDetectionResult> DetectDeviceTypeAsync(DeviceTarget, CancellationToken)",
		"Task<RestConfResponse> GetAsync(DeviceTarget, RestConfRequest, CancellationToken)",
		"Task<RestConfResponse> GetAsync(DeviceEndpointLease, RestConfRequest, CancellationToken)",
		"Task<RestConfCapabilities> GetCapabilitiesAsync(DeviceTarget, CancellationToken)",
		"Task<RestConfResponse> InvokeOperationAsync(DeviceTarget, RestConfRequest, CancellationToken)",
		"Task<RestConfResponse> InvokeOperationAsync(DeviceEndpointLease, RestConfRequest, CancellationToken)",
		"Task<DeviceEndpointLease> OpenAsync(DeviceTarget, CancellationToken)",
		"Task<RestConfResponse> PatchAsync(DeviceTarget, RestConfRequest, CancellationToken)",
		"Task<RestConfResponse> PatchAsync(DeviceEndpointLease, RestConfRequest, CancellationToken)",
		"Task<RestConfResponse> PatchEditsAsync(DeviceTarget, RestConfRequest, CancellationToken)",
		"Task<RestConfResponse> PatchEditsAsync(DeviceEndpointLease, RestConfRequest, CancellationToken)",
		"Task<RestConfResponse> PostAsync(DeviceTarget, RestConfRequest, CancellationToken)",
		"Task<RestConfResponse> PostAsync(DeviceEndpointLease, RestConfRequest, CancellationToken)",
		"Task<DeviceProbeResult> ProbeAsync(DeviceTarget, CancellationToken)",
		"Task<RestConfResponse> PutAsync(DeviceTarget, RestConfRequest, CancellationToken)",
		"Task<RestConfResponse> PutAsync(DeviceEndpointLease, RestConfRequest, CancellationToken)",
	];

	private static readonly string[] _types =
	[
		"IRestConfClient",
		"RestConfAuthenticationMode: Auto, Certificate, Bearer, Basic",
		"RestConfBuilderExtensions",
		"RestConfCapabilities: Capabilities, Datastores, Modules, SupportsDepth, SupportsFields, SupportsNmda, SupportsYangPatch, Truncated, YangLibraryVersion",
		"RestConfContent: Config, NonConfig, All",
		"RestConfDefaultsMode: ReportAll, Trim, Explicit, ReportAllTagged",
		"RestConfEdit: EditId, Operation, Point, Target, Value, Where",
		"RestConfEditOperation: Create, Delete, Insert, Merge, Move, Replace, Remove",
		"RestConfEditStatus: EditId, ErrorTags, Succeeded",
		"RestConfEncoding: Json, Xml",
		"RestConfError: AppTag, Message, Path, Tag, Type",
		"RestConfExceptionExtensions",
		"RestConfInsertPosition: First, Last, Before, After",
		"RestConfModule: Name, Namespace, Revision",
		"RestConfOptions: AllowHttp2, AuthenticationMode, DetectionModules, MaxResponseBytes, PreferredEncoding, ReadOnlyOperations, RequestTimeout, RootPath, Tls, UseProxy",
		"RestConfPatchException: EditStatuses",
		"RestConfPayload: Content, Encoding",
		"RestConfQuery: Content, Depth, Fields, Insert, Point, WithDefaults",
		"RestConfRequest: AccessHint, Body, Comment, Datastore, DryRun, Edits, Encoding, IfMatch, IfUnmodifiedSince, PatchId, Path, Query",
		"RestConfResourcePath: Value",
		"RestConfResponse: EditStatuses, ETag, Found, LastModified, Location, Payload, PlannedText, StatusCode, Truncated",
		"RestConfTlsOptions: AllowUntrustedServerCertificate, CheckRevocation, ServerCertificatePins, TrustMode",
		"RestConfTrustMode: System, PinnedOnly, SystemAndPinned",
	];

	private static string Name(Type type) => type.IsGenericType
		? $"{type.Name[..type.Name.IndexOf('`', StringComparison.Ordinal)]}<{string.Join(", ", type.GetGenericArguments().Select(Name))}>"
		: type.Name;

	private static string Describe(Type type)
	{
		IEnumerable<string> members = type.IsEnum
			? Enum.GetNames(type)
			: type.IsInterface
				? []
				: type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Select(static property => property.Name).Order(StringComparer.OrdinalIgnoreCase);
		string list = string.Join(", ", members);
		return list.Length == 0 ? type.Name : $"{type.Name}: {list}";
	}

	private static ServiceProvider Provider()
	{
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseRestConfProtocol(static options => options.RootPath = "/restconf");
		return services.BuildServiceProvider();
	}

	private static async Task<T> CallAsync<T>(Func<IRestConfClient, CancellationToken, Task<T>> call)
	{
		await using ServiceProvider provider = Provider();
		return await call(provider.GetRequiredService<IRestConfClient>(), TestContext.Current.CancellationToken);
	}

	// A dry run that returns proves that nothing was sent: the host cannot be reached.
	private static async Task AssertDryRunAsync(Func<IRestConfClient, RestConfRequest, CancellationToken, Task<RestConfResponse>> call, string method, RestConfRequest request)
	{
		RestConfResponse response = await CallAsync((client, token) => call(client, request with { DryRun = true }, token));

		Assert.NotNull(response.PlannedText);
		Assert.Contains(method, response.PlannedText, StringComparison.Ordinal);
		Assert.Contains(request.Path, response.PlannedText, StringComparison.Ordinal);
	}

	private static RestConfRequest WriteRequest() => new() { Path = PATH, Body = new() { Encoding = RestConfEncoding.Json, Content = """{"ietf-interfaces:interfaces":{}}""" } };

	/// <summary>
	/// Verifies the members of the client interface.
	/// </summary>
	[Fact]
	public void TheClientInterface_HasExactlyThePinnedMembers()
	{
		// Act
		string[] members =
		[
			.. typeof(IRestConfClient).GetMethods()
				.OrderBy(static method => method.Name, StringComparer.Ordinal)
				.Select(static method => $"{Name(method.ReturnType)} {method.Name}({string.Join(", ", method.GetParameters().Select(static parameter => Name(parameter.ParameterType)))})"),
		];

		// Assert
		Assert.Equal(_clientMembers, members);
	}

	/// <summary>
	/// Verifies the public types of the package, their properties and their enum values.
	/// </summary>
	[Fact]
	public void ThePackage_ExportsExactlyThePinnedTypes()
	{
		// Act
		string[] types = [.. typeof(IRestConfClient).Assembly.GetExportedTypes().OrderBy(static type => type.Name, StringComparer.Ordinal).Select(Describe)];

		// Assert
		Assert.Equal(_types, types);
	}

	/// <summary>
	/// Verifies that the verb registers one client for each credential domain.
	/// </summary>
	/// <param name="domain">The credential domain: <see langword="null"/> for the default one.</param>
	[Theory]
	[InlineData(null)]
	[InlineData(LAB)]
	public void UseRestConfProtocol_RegistersOneClientForItsDomainOnly(string? domain)
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: domain).UseRestConfProtocol().UseRestConfProtocol();

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		IRestConfClient[] own = [.. domain is null ? provider.GetServices<IRestConfClient>() : provider.GetKeyedServices<IRestConfClient>(domain)];
		IRestConfClient[] other = [.. domain is null ? provider.GetKeyedServices<IRestConfClient>(LAB) : provider.GetServices<IRestConfClient>()];

		// Assert
		IRestConfClient client = Assert.Single(own);
		Assert.Same(client, domain is null ? provider.GetRequiredService<IRestConfClient>() : provider.GetRequiredKeyedService<IRestConfClient>(domain));
		Assert.Empty(other);
	}

	/// <summary>
	/// Verifies that the text of a payload, and of a request or response that holds one, does not show its content.
	/// </summary>
	[Fact]
	public void ToString_OfAPayload_DoesNotShowTheContent()
	{
		// Arrange
		RestConfPayload payload = new() { Encoding = RestConfEncoding.Json, Content = "canary-secret" };

		// Act
		string[] texts =
		[
			payload.ToString(),
			new RestConfRequest { Path = PATH, Body = payload }.ToString(),
			new RestConfResponse { Payload = payload }.ToString(),
			new RestConfEdit { EditId = "1", Operation = RestConfEditOperation.Merge, Target = "/", Value = payload }.ToString(),
		];

		// Assert
		Assert.All(texts, static text => Assert.DoesNotContain("canary-secret", text, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the text of a response shows the length of the planned text of a dry run and not the text, which holds the body that would be sent.
	/// </summary>
	[Fact]
	public void ToString_OfAResponse_DoesNotShowThePlannedText()
	{
		// Act
		string text = new RestConfResponse { PlannedText = "canary-secret" }.ToString();

		// Assert
		Assert.DoesNotContain("canary-secret", text, StringComparison.Ordinal);
		Assert.Contains("PlannedTextLength = 13", text, StringComparison.Ordinal);
	}

	/// <summary>
	/// A path with a dot segment is refused before anything is sent (a path is data, RFC 8040 section 3.5.3 encodes it segment by segment).
	/// </summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public async Task GetAsync_WithADotSegmentInThePath_IsRefused() =>
		await Assert.ThrowsAsync<ArgumentException>(() => CallAsync((client, token) => client.GetAsync(_target, new() { Path = "a:b/../c" }, token)));

	/// <summary>
	/// A dry run of a replace plans a <c>PUT</c> (RFC 8040 section 4.5) and sends nothing.
	/// </summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public Task PutAsync_AsADryRun_PlansAndSendsNothing() => AssertDryRunAsync((client, request, token) => client.PutAsync(_target, request, token), "PUT", WriteRequest());

	/// <summary>
	/// A dry run of a plain patch plans a <c>PATCH</c> (RFC 8040 section 4.6.1) and sends nothing.
	/// </summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public Task PatchAsync_AsADryRun_PlansAndSendsNothing() => AssertDryRunAsync((client, request, token) => client.PatchAsync(_target, request, token), "PATCH", WriteRequest());

	/// <summary>
	/// A dry run of a YANG Patch (RFC 8072 section 2) plans a <c>PATCH</c> and sends nothing.
	/// </summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public Task PatchEditsAsync_AsADryRun_PlansAndSendsNothing() => AssertDryRunAsync(
		(client, request, token) => client.PatchEditsAsync(_target, request, token),
		"PATCH",
		new() { Path = PATH, Edits = [new() { EditId = "1", Operation = RestConfEditOperation.Delete, Target = "/interface=eth0" }] });

	/// <summary>
	/// A dry run of a create plans a <c>POST</c> (RFC 8040 section 4.4.1) and sends nothing.
	/// </summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public Task PostAsync_AsADryRun_PlansAndSendsNothing() => AssertDryRunAsync((client, request, token) => client.PostAsync(_target, request, token), "POST", WriteRequest());

	/// <summary>
	/// A dry run of an operation invocation plans a <c>POST</c> (RFC 8040 section 4.4.2) and sends nothing.
	/// </summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public Task InvokeOperationAsync_AsADryRun_PlansAndSendsNothing() => AssertDryRunAsync(
		(client, request, token) => client.InvokeOperationAsync(_target, request, token), "POST", new() { Path = "example-ops:reboot" });

	/// <summary>
	/// A dry run of a delete plans a <c>DELETE</c> (RFC 8040 section 4.7) and sends nothing.
	/// </summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public Task DeleteAsync_AsADryRun_PlansAndSendsNothing() => AssertDryRunAsync((client, request, token) => client.DeleteAsync(_target, request, token), "DELETE", new() { Path = PATH });

	/// <summary>
	/// Reading the capabilities of a device that cannot be reached fails as a connection failure.
	/// </summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public async Task GetCapabilitiesAsync_OfAnUnreachableDevice_FailsAsAConnectionFailure() =>
		await Assert.ThrowsAsync<DeviceConnectionException>(() => CallAsync((client, token) => client.GetCapabilitiesAsync(_target, token)));

	/// <summary>
	/// A probe returns a failure as data and names the protocol.
	/// </summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public async Task ProbeAsync_OfAnUnreachableDevice_ReturnsNotConnected()
	{
		// Act
		DeviceProbeResult result = await CallAsync((client, token) => client.ProbeAsync(_target, token));

		// Assert
		Assert.False(result.Connected);
		Assert.Equal("restconf", result.Protocol);
	}

	/// <summary>
	/// A device whose library cannot be read gives an unknown result, not a failure.
	/// </summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public async Task DetectDeviceTypeAsync_OfAnUnreachableDevice_IsUnknown()
	{
		// Act
		DeviceTypeDetectionResult result = await CallAsync((client, token) => client.DetectDeviceTypeAsync(_target, token));

		// Assert
		Assert.Null(result.BestMatch);
	}

	/// <summary>
	/// Opening a lease on a device that cannot be reached fails as a connection failure.
	/// </summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public async Task OpenAsync_OfAnUnreachableDevice_FailsAsAConnectionFailure() =>
		await Assert.ThrowsAsync<DeviceConnectionException>(() => CallAsync((client, token) => client.OpenAsync(_target, token)));
}
