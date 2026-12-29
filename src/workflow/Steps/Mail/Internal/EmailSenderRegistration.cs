// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Mail.Internal;

/// <summary>Which method registered the sender of the email steps under one service key.</summary>
/// <param name="ServiceKey">The service key, or <see langword="null"/> for the default registration.</param>
/// <param name="Method">The name of the registration method.</param>
/// <remarks>
/// Every sender publishes the same step names, and the container would keep the one registered first without a word.
/// </remarks>
internal sealed record EmailSenderRegistration(string? ServiceKey, string Method)
{
	/// <summary>Records the sender of one key, before anything else of it is registered.</summary>
	/// <param name="services">The services of the worker.</param>
	/// <param name="serviceKey">The service key of the registration, or <see langword="null"/> or blank for the default one.</param>
	/// <param name="method">The name of the registration method that was called.</param>
	/// <exception cref="InvalidOperationException">Another method registered the email steps under the key already.</exception>
	public static void Claim(IServiceCollection services, string? serviceKey, string method)
	{
		string? key = string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey;
		foreach (ServiceDescriptor descriptor in services)
		{
			if (descriptor.ServiceType == typeof(EmailSenderRegistration) && descriptor.ImplementationInstance is EmailSenderRegistration claimed
				&& string.Equals(claimed.ServiceKey, key, StringComparison.Ordinal))
			{
				if (claimed.Method == method)
				{
					return;
				}

				string under = key is null ? "without a service key" : $"under the service key '{key}'";
				throw new InvalidOperationException(
					$"{claimed.Method} registered the email steps {under} already, so {method} cannot register them there too: "
					+ "call one of the two for a key.");
			}
		}

		services.AddSingleton(new EmailSenderRegistration(key, method));
	}
}
