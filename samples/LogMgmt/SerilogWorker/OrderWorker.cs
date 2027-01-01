// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Compliance;

using Microsoft.Extensions.Compliance.Redaction;
using Microsoft.Extensions.Hosting;

namespace GoldBull.LogMgmt.SerilogWorker;

/// <summary>Processes a few made-up orders and logs what it does, then stops the application.</summary>
/// <remarks>A classified parameter is masked when the call is made, so no sink, local or remote, ever sees its value.</remarks>
internal sealed partial class OrderWorker(ILogger<OrderWorker> logger, IRedactorProvider redactors, IHostApplicationLifetime lifetime) : BackgroundService
{
	/// <inheritdoc/>
	protected override Task ExecuteAsync(CancellationToken stoppingToken)
	{
		OrderReceived(1001, "jane.doe@example.com", "+1 555 010 4477");
		PaymentTaken(1001, "4111111111111111", 42.50m);
		ConfirmationSent(1001, "jane.doe@example.com");
		lifetime.StopApplication();

		return Task.CompletedTask;
	}

	[LocalizedLoggerMessage(LogLevel.Information, "Order {OrderId} received from {Email}, phone {Phone}")]
	private partial void OrderReceived(int orderId, [EmailAddressData] string email, [PhoneNumberData] string phone);

	[LocalizedLoggerMessage(LogLevel.Information, "Order {OrderId}: card {Card} charged {Amount}")]
	private partial void PaymentTaken(int orderId, [IdentifierData] string card, decimal amount);

	[LocalizedLoggerMessage(LogLevel.Information, "Order {OrderId}: confirmation sent to {Email}")]
	private partial void ConfirmationSent(int orderId, [EmailAddressData] string email);
}
