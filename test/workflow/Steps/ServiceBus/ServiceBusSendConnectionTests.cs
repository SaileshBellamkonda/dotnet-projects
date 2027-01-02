// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Azure.Core;

using GoldBull.Workflow.Steps.ServiceBus.Internal;

using Microsoft.Extensions.Configuration;

namespace GoldBull.Workflow.Steps.ServiceBus;

/// <summary>
/// What the send step reads from a connection, who may use it, and when it opens one. The settings are those <see cref="IServiceBusSteps"/>
/// documents.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ServiceBusSendConnectionTests
{
	private static readonly ServiceBusSendRequestV1 _request = new(ServiceBusStepsHost.NAME, "orders", "{}", "id-1");

	[Fact]
	public async Task SendV1Async_ConnectionStringFromASecret_IsRead()
	{
		FakeServiceBus bus = new();
		Dictionary<string, string?> settings = ServiceBusStepsHost.Connection("secret:config:Secrets:Bus");
		settings["Secrets:Bus"] = ServiceBusStepsHost.CONNECTION_STRING;
		await using ServiceProvider provider = Services(bus, settings);

		_ = await provider.SendAsync(_request).ConfigureAwait(true);

		ServiceBusConnectionSettings read = Assert.Single(bus.Connections);
		Assert.Equal((ServiceBusStepsHost.CONNECTION_STRING, null), (read.ConnectionString, read.Namespace));
	}

	[Fact]
	public async Task SendV1Async_Namespace_UsesTheCredentialOfTheConnection()
	{
		FakeServiceBus bus = new();
		StubCredential credential = new();
		await using ServiceProvider provider = Services(
			bus, Namespace("bus.example.test"), services => services.AddKeyedSingleton<TokenCredential>(ServiceBusStepsHost.NAME, credential));

		_ = await provider.SendAsync(_request).ConfigureAwait(true);

		ServiceBusConnectionSettings read = Assert.Single(bus.Connections);
		Assert.Equal(("bus.example.test", null), (read.Namespace, read.ConnectionString));
		Assert.Same(credential, read.Credential);
	}

	[Theory]
	[InlineData("bus.example.test", false)]
	[InlineData("sb://bus.example.test/", true)]
	[InlineData("bus.example.test/orders", true)]
	public async Task SendV1Async_UnusableNamespace_FailsBeforeAnyConnection(string space, bool registered)
	{
		FakeServiceBus bus = new();
		await using ServiceProvider provider = Services(
			bus, Namespace(space),
			registered ? static services => services.AddKeyedSingleton<TokenCredential>(ServiceBusStepsHost.NAME, new StubCredential()) : null);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => provider.SendAsync(_request)).ConfigureAwait(true);

		Assert.Contains(ServiceBusStepsHost.NAME, failure.Message, StringComparison.Ordinal);
		Assert.Empty(bus.Connections);
	}

	[Theory]
	[InlineData(";UseDevelopmentEmulator=true")]
	[InlineData("; usedevelopmentemulator = TRUE ;")]
	public async Task SendV1Async_PlaintextThatTheHostDoesNotAllow_FailsBeforeAnyConnection(string suffix)
	{
		FakeServiceBus bus = new();
		await using ServiceProvider provider = Services(bus, ServiceBusStepsHost.Connection(ServiceBusStepsHost.CONNECTION_STRING + suffix));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => provider.SendAsync(_request)).ConfigureAwait(true);

		Assert.Contains("AllowPlaintext", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(ServiceBusStepsHost.KEY, failure.Message, StringComparison.Ordinal);
		Assert.Empty(bus.Connections);
	}

	[Theory]
	[InlineData(";UseDevelopmentEmulator=true", true)]
	// Without the emulator flag the client uses TLS, so there is nothing to allow.
	[InlineData(";UseDevelopmentEmulator=false", false)]
	public async Task SendV1Async_ConnectionStringThatTheHostAllows_IsUsed(string suffix, bool allowPlaintext)
	{
		FakeServiceBus bus = new();
		await using ServiceProvider provider = ServiceBusStepsHost.Services(
			bus,
			options =>
			{
				options.AllowedDestinations.Add("*");
				options.AllowPlaintext = allowPlaintext;
			},
			ServiceBusStepsHost.Connection(ServiceBusStepsHost.CONNECTION_STRING + suffix));

		_ = await provider.SendAsync(_request).ConfigureAwait(true);

		_ = Assert.Single(bus.Connections);
	}

	[Theory]
	[InlineData(false, ConnectionFailureReason.RequestRefused)]
	[InlineData(true, ConnectionFailureReason.None)]
	public async Task SendConnectionTester_PlaintextConnection_FollowsTheHost(bool allowPlaintext, ConnectionFailureReason expected)
	{
		FakeServiceBus bus = new();
		await using ServiceProvider provider = ServiceBusStepsHost.Services(
			bus, options => options.AllowPlaintext = allowPlaintext,
			ServiceBusStepsHost.Connection(ServiceBusStepsHost.CONNECTION_STRING + ";UseDevelopmentEmulator=true"));
		IConnectionTester tester = provider.GetServices<IConnectionTester>().Single(static candidate => candidate.Type == "servicebus");
		ConnectionDefinition connection = await provider.GetRequiredService<IConnectionSource>()
			.GetAsync(ServiceBusStepsHost.NAME, TestContext.Current.CancellationToken).ConfigureAwait(true)
			?? throw new InvalidOperationException("The host configures the connection.");

		ConnectionTestResult result = await tester.TestAsync(connection, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(expected, result.Reason);
		Assert.Equal(allowPlaintext ? 1 : 0, bus.Connections.Count);
	}

	[Theory]
	[InlineData("Type", "ftp")]
	[InlineData("ConnectionString", null)]
	[InlineData("ConnectionString", "not a connection string")]
	// One of the two, not both.
	[InlineData("Namespace", "bus.example.test")]
	public async Task SendV1Async_UnusableSetting_FailsBeforeAnyConnection(string key, string? value)
	{
		FakeServiceBus bus = new();
		Dictionary<string, string?> settings = ServiceBusStepsHost.Connection();
		settings[$"Connections:{ServiceBusStepsHost.NAME}:{key}"] = value;
		await using ServiceProvider provider = Services(bus, settings);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => provider.SendAsync(_request)).ConfigureAwait(true);

		Assert.Contains(ServiceBusStepsHost.NAME, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(ServiceBusStepsHost.KEY, failure.Message, StringComparison.Ordinal);
		Assert.Empty(bus.Connections);
	}

	// The connection names the steps that may use it; without a list, only the library's own names may, as the guard of its type says.
	[Theory]
	[InlineData(null, "ServiceBus/Send", true)]
	[InlineData(null, "Http/Send", false)]
	[InlineData("Other/*", "ServiceBus/Send", false)]
	[InlineData("ServiceBus/*", "ServiceBus/Send", true)]
	public async Task SendV1Async_StepTheConnectionDoesNotAdmit_FailsBeforeAnyConnection(string? allowed, string stepName, bool admitted)
	{
		FakeServiceBus bus = new();
		Dictionary<string, string?> settings = ServiceBusStepsHost.Connection();
		if (allowed is not null)
		{
			settings[$"Connections:{ServiceBusStepsHost.NAME}:AllowedSteps:0"] = allowed;
		}

		await using ServiceProvider provider = Services(bus, settings);

		Exception? failure = await Record.ExceptionAsync(() => provider.GetRequiredService<IServiceBusSteps>().SendV1Async(
			_request, new() { Instance = new WorkflowInstanceId { InstanceId = "test" }, StepName = stepName },
			TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.Equal(admitted, failure is null);
		Assert.Equal(admitted ? 1 : 0, bus.Connections.Count);
	}

	[Fact]
	public async Task SendV1Async_TwiceOnOneConnection_OpensItOnce()
	{
		FakeServiceBus bus = new();
		await using ServiceProvider provider = Services(bus);

		_ = await provider.SendAsync(_request).ConfigureAwait(true);
		_ = await provider.SendAsync(_request).ConfigureAwait(true);

		_ = Assert.Single(bus.Connections);
		Assert.Equal(2, bus.Sent.Count);
	}

	[Fact]
	public async Task SendV1Async_AfterTheLinkIsLost_OpensANewOne()
	{
		FakeServiceBus bus = new();
		await using ServiceProvider provider = Services(bus);
		_ = await provider.SendAsync(_request).ConfigureAwait(true);

		bus.Closed = true;
		_ = await provider.SendAsync(_request).ConfigureAwait(true);

		Assert.Equal(2, bus.Connections.Count);
		Assert.Equal(1, bus.DisposedLinks);
	}

	// Another send may still be on the replaced link, so it closes only with the connector.
	[Fact]
	public async Task SendV1Async_AfterTheSettingsChanged_OpensANewLinkAndClosesTheOldOneLater()
	{
		FakeServiceBus bus = new();
		string rotated = ServiceBusStepsHost.CONNECTION_STRING.Replace("=send;", "=other;", StringComparison.Ordinal);
		Dictionary<string, string?> settings = ServiceBusStepsHost.Connection("secret:config:Secrets:Bus");
		settings["Secrets:Bus"] = ServiceBusStepsHost.CONNECTION_STRING;
		await using ServiceProvider provider = Services(bus, settings);
		_ = await provider.SendAsync(_request).ConfigureAwait(true);

		provider.GetRequiredService<IConfiguration>()["Secrets:Bus"] = rotated;
		_ = await provider.SendAsync(_request).ConfigureAwait(true);

		Assert.Equal([ServiceBusStepsHost.CONNECTION_STRING, rotated], bus.Connections.Select(static opened => opened.ConnectionString));
		Assert.Equal(0, bus.DisposedLinks);
		await provider.DisposeAsync().ConfigureAwait(true);
		Assert.Equal(2, bus.DisposedLinks);
	}

	[Fact]
	public async Task SendV1Async_AFailedConnection_IsTriedAgain()
	{
		FakeServiceBus bus = new() { ConnectFailure = new IOException("refused") };
		await using ServiceProvider provider = Services(bus);
		_ = await Assert.ThrowsAsync<StepFailureException>(() => provider.SendAsync(_request)).ConfigureAwait(true);

		bus.ConnectFailure = null;
		_ = await provider.SendAsync(_request).ConfigureAwait(true);

		Assert.Equal(2, bus.Connections.Count);
	}

	private static ServiceProvider Services(
		FakeServiceBus bus, Dictionary<string, string?>? settings = null, Action<IServiceCollection>? register = null)
		=> ServiceBusStepsHost.Services(bus, static options => options.AllowedDestinations.Add("*"), settings, register: register);

	private static Dictionary<string, string?> Namespace(string space) => new()
	{
		[$"Connections:{ServiceBusStepsHost.NAME}:Type"] = "servicebus",
		[$"Connections:{ServiceBusStepsHost.NAME}:Namespace"] = space,
	};

	private sealed class StubCredential : TokenCredential
	{
		public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken)
			=> throw new NotSupportedException();

		public override ValueTask<AccessToken> GetTokenAsync(TokenRequestContext requestContext, CancellationToken cancellationToken)
			=> throw new NotSupportedException();
	}
}
