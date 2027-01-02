// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;

using Azure.Messaging.ServiceBus;

namespace GoldBull.Workflow.Steps.ServiceBus;

/// <summary>What the step and the tester make of a send that the service did not accept.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ServiceBusSendFailureTests
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Theory]
	[InlineData(ServiceBusFailureReason.MessagingEntityNotFound, "MessagingEntityNotFound")]
	[InlineData(ServiceBusFailureReason.QuotaExceeded, "QuotaExceeded")]
	[InlineData(ServiceBusFailureReason.ServiceCommunicationProblem, "could not be reached")]
	[InlineData(ServiceBusFailureReason.ServiceTimeout, "did not answer in time")]
	public async Task SendV1Async_RefusedByTheService_FailsSayingWhy(ServiceBusFailureReason reason, string expected)
	{
		FakeServiceBus bus = new() { SendFailure = new ServiceBusException("first line\nsecond line", reason) };
		await using ServiceProvider provider = ServiceBusStepsHost.Services(bus, static options => options.AllowedDestinations.Add("*"));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => provider.SendAsync(new ServiceBusSendRequestV1(ServiceBusStepsHost.NAME, "orders", "{}", "id-1"))).ConfigureAwait(true);

		Assert.Contains(ServiceBusStepsHost.NAME, failure.Message, StringComparison.Ordinal);
		Assert.Contains(expected, failure.Message, StringComparison.Ordinal);
		// A reply must not add lines to a log.
		Assert.DoesNotContain('\n', failure.Message);
	}

	// No broker is needed: nothing listens on the port.
	[Fact]
	public async Task SendV1Async_ToAnUnreachableService_FailsNamingTheConnection()
	{
		await using ServiceProvider provider = ServiceBusStepsHost.Services(
			bus: null,
			static options =>
			{
				options.AllowedDestinations.Add("*");
				options.AllowPlaintext = true;
			},
			ServiceBusStepsHost.Connection(
				$"Endpoint=sb://127.0.0.1:{ClosedPort()};SharedAccessKeyName=send;SharedAccessKey={ServiceBusStepsHost.KEY};UseDevelopmentEmulator=true"));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => provider.SendAsync(new ServiceBusSendRequestV1(ServiceBusStepsHost.NAME, "orders", "{}", "id-1"))).ConfigureAwait(true);

		Assert.Contains(ServiceBusStepsHost.NAME, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(ServiceBusStepsHost.KEY, failure.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(null, ConnectionFailureReason.None)]
	[InlineData("unauthorized", ConnectionFailureReason.Unauthorized)]
	[InlineData("unreachable", ConnectionFailureReason.Unreachable)]
	[InlineData("socket", ConnectionFailureReason.Unreachable)]
	[InlineData("timeout", ConnectionFailureReason.Timeout)]
	[InlineData("disabled", ConnectionFailureReason.Rejected)]
	public async Task SendConnectionTester_SaysWhetherTheServiceAnswers(string? failure, ConnectionFailureReason expected)
	{
		FakeServiceBus bus = new() { ProbeFailure = Failure(failure) };
		await using ServiceProvider provider = ServiceBusStepsHost.Services(bus);
		IConnectionTester tester = provider.GetServices<IConnectionTester>().Single(static candidate => candidate.Type == "servicebus");
		ConnectionDefinition connection = await provider.GetRequiredService<IConnectionSource>()
			.GetAsync(ServiceBusStepsHost.NAME, Token).ConfigureAwait(true)
			?? throw new InvalidOperationException("The host configures the connection.");

		ConnectionTestResult result = await tester.TestAsync(connection, Token).ConfigureAwait(true);

		Assert.Equal((expected == ConnectionFailureReason.None, expected), (result.Succeeded, result.Reason));
		Assert.Equal(1, bus.DisposedLinks);
		Assert.Empty(bus.Sent);
	}

	private static Exception? Failure(string? kind) => kind switch
	{
		null => null,
		"unauthorized" => new UnauthorizedAccessException("no"),
		"unreachable" => new ServiceBusException("no", ServiceBusFailureReason.ServiceCommunicationProblem),
		"socket" => new SocketException(),
		"timeout" => new ServiceBusException("no", ServiceBusFailureReason.ServiceTimeout),
		_ => new ServiceBusException("no", ServiceBusFailureReason.MessagingEntityDisabled),
	};

	// A port the system just gave out and took back.
	private static int ClosedPort()
	{
		using TcpListener listener = new(IPAddress.Loopback, 0);
		listener.Start();
		return ((IPEndPoint)listener.LocalEndpoint).Port;
	}
}
