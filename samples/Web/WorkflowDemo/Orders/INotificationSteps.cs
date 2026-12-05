// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Web.WorkflowDemo.Orders;

/// <summary>A message to a customer about an order or a return.</summary>
/// <param name="OrderId">What it is about.</param>
/// <param name="Message">What it says.</param>
/// <param name="Fingerprint">The fingerprint of the order, on the confirmation of an order; otherwise <see langword="null"/>.</param>
internal sealed record CustomerNotice(string OrderId, string Message, string? Fingerprint = null);

/// <summary>Messages to customers.</summary>
internal interface INotificationSteps
{
	/// <summary>Tells the customer.</summary>
	/// <param name="notice">The message.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the message that was sent.</returns>
	[Step(Name = "Notifications.Customer", Version = "V1")]
	Task<string> NotifyCustomerAsync(CustomerNotice notice, CancellationToken cancellationToken = default);
}

/// <summary>A mailer that only writes down what it was asked.</summary>
/// <param name="logger">Where it writes.</param>
internal sealed class NotificationSteps(ILogger<NotificationSteps> logger) : INotificationSteps
{
	/// <inheritdoc/>
	public Task<string> NotifyCustomerAsync(CustomerNotice notice, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(notice);

		DemoLog.FakeCall(logger, "customer told", notice.OrderId);
		return Task.FromResult(notice.Message);
	}
}
