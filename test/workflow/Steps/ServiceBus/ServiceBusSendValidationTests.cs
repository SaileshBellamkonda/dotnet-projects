// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.ServiceBus;

/// <summary>
/// What the send step refuses before it opens a connection: an incomplete request, and a destination that the options do not list, as
/// <see cref="ServiceBusStepOptions.AllowedDestinations"/> documents.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ServiceBusSendValidationTests
{
	[Theory]
	[InlineData("", "orders", "id-1")]
	[InlineData("bus", "", "id-1")]
	[InlineData("bus", "orders", "")]
	[InlineData("bus", "orders", "  ")]
	public async Task SendV1Async_IncompleteRequest_FailsBeforeAnyConnection(string connection, string destination, string messageId)
	{
		FakeServiceBus bus = new();
		await using ServiceProvider provider = ServiceBusStepsHost.Services(bus, static options => options.AllowedDestinations.Add("*"));

		_ = await Assert.ThrowsAsync<StepFailureException>(() => provider.SendAsync(new ServiceBusSendRequestV1(connection, destination, "{}", messageId))).ConfigureAwait(true);

		Assert.Empty(bus.Connections);
	}

	[Theory]
	[InlineData(null, "orders")]
	[InlineData("billing", "orders")]
	[InlineData("orders", "orders-audit")]
	[InlineData("billing*", "orders")]
	public async Task SendV1Async_DestinationNotAllowed_FailsBeforeAnyConnection(string? allowed, string destination)
	{
		FakeServiceBus bus = new();
		await using ServiceProvider provider = ServiceBusStepsHost.Services(bus, options =>
		{
			if (allowed is not null)
			{
				options.AllowedDestinations.Add(allowed);
			}
		});

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => provider.SendAsync(new ServiceBusSendRequestV1(ServiceBusStepsHost.NAME, destination, "{}", "id-1"))).ConfigureAwait(true);

		Assert.Contains(destination, failure.Message, StringComparison.Ordinal);
		Assert.Empty(bus.Connections);
	}

	[Theory]
	[InlineData("orders")]
	[InlineData("ord*")]
	public async Task SendV1Async_AllowedDestination_SendsTheRequest(string allowed)
	{
		FakeServiceBus bus = new();
		await using ServiceProvider provider = ServiceBusStepsHost.Services(bus, options => options.AllowedDestinations.Add(allowed));
		ServiceBusSendRequestV1 request = new(ServiceBusStepsHost.NAME, "orders", "{}", "id-1");

		ServiceBusSendResultV1 result = await provider.SendAsync(request).ConfigureAwait(true);

		Assert.Equal(("orders", "id-1"), (result.Destination, result.MessageId));
		Assert.Same(request, Assert.Single(bus.Sent));
	}
}
