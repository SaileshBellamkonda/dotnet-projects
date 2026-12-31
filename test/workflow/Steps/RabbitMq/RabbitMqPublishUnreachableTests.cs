// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;

namespace GoldBull.Workflow.Steps.RabbitMq;

/// <summary>The client library against a port that nothing listens on, which needs no broker.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RabbitMqPublishUnreachableTests
{
	[Fact]
	public async Task PublishV1Async_ToAnUnreachableBroker_FailsNamingTheConnection()
	{
		await using ServiceProvider provider = RabbitMqStepsHost.Services(
			broker: null,
			static options =>
			{
				options.AllowedDestinations.Add("*");
				options.AllowPlaintext = true;
			},
			RabbitMqStepsHost.Connection(("Host", "127.0.0.1"), ("Port", ClosedPort()), ("Tls", "false")));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => provider.PublishAsync(new RabbitMqPublishRequestV1(RabbitMqStepsHost.NAME, "", "orders", "{}", "id-1"))).ConfigureAwait(true);

		Assert.Contains(RabbitMqStepsHost.NAME, failure.Message, StringComparison.Ordinal);
		Assert.Contains("could not be reached", failure.Message, StringComparison.Ordinal);
	}

	// A port the system just gave out and took back.
	private static string ClosedPort()
	{
		using TcpListener listener = new(IPAddress.Loopback, 0);
		listener.Start();
		return ((IPEndPoint)listener.LocalEndpoint).Port.ToString(System.Globalization.CultureInfo.InvariantCulture);
	}
}
