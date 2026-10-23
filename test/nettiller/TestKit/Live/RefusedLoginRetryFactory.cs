// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GoldBull.NetTiller.TestKit.Live;

/// <summary>
/// Counts the logins that a <see cref="RefusedLoginRetryFactory"/> made, so that a test can report how many logins a scenario cost and how many of them the router refused.
/// </summary>
/// <remarks>The counters are updated from the threads of the engine under test and read from the thread of the test, so they are read with <see cref="Interlocked"/>.</remarks>
internal sealed class RefusedLoginCounter
{
	private long _attempts;

	private long _refusals;

	/// <summary>Gets the number of login attempts made, the first attempt of a connection and every retry after a refusal.</summary>
	public long Attempts => Interlocked.Read(ref _attempts);

	/// <summary>Gets the number of attempts the router refused with an authentication failure.</summary>
	public long Refusals => Interlocked.Read(ref _refusals);

	/// <summary>Describes the counters for a test's output.</summary>
	/// <returns>A sentence with both numbers.</returns>
	public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Attempts} login attempt(s), {Refusals} refused");

	/// <summary>Records one login attempt.</summary>
	internal void Attempted() => Interlocked.Increment(ref _attempts);

	/// <summary>Records one refused login.</summary>
	internal void Refused() => Interlocked.Increment(ref _refusals);
}

/// <summary>
/// A session factory for a router that refuses logins when it gets many of them: it retries a login that fails with <see cref="DeviceAuthenticationException"/> every few seconds for up to a minute and a half,
/// and reports each refusal to the diagnostic stream of the test, so that the run log shows the throttle.
/// </summary>
/// <remarks>
/// RouterOS 7 accepts a burst of about 20 SSH logins from one address and then about one every ten seconds, and answers the others like a wrong password (<c>Permission denied</c>) after the key exchange, with
/// nothing in its log. Only an authentication failure is retried, only for a router whose password the lab has already used successfully, and only for a bounded time: a wrong password fails once the time is up.
/// </remarks>
/// <param name="inner">The factory that opens the sessions.</param>
/// <param name="pause">The wait between two attempts.</param>
/// <param name="window">How long a connection is retried, counted from its first attempt.</param>
/// <param name="counter">Counts the attempts and the refusals; <see langword="null"/> to count nothing.</param>
internal sealed class RefusedLoginRetryFactory(IDeviceSessionFactory inner, TimeSpan pause, TimeSpan window, RefusedLoginCounter? counter = null) : IDeviceSessionFactory
{
	/// <summary>Initializes a new instance of the <see cref="RefusedLoginRetryFactory"/> class with the pause (five seconds) and the window (a minute and a half) of the live tier.</summary>
	/// <param name="inner">The factory that opens the sessions.</param>
	/// <param name="counter">Counts the attempts and the refusals; <see langword="null"/> to count nothing.</param>
	public RefusedLoginRetryFactory(IDeviceSessionFactory inner, RefusedLoginCounter? counter = null)
		: this(inner, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(90), counter)
	{
	}

	/// <inheritdoc/>
	public async Task<DeviceSession> ConnectAsync(DeviceConnectionOptions options, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(options);

		Stopwatch clock = Stopwatch.StartNew();
		int refusals = 0;
		while (true)
		{
			counter?.Attempted();
			try
			{
				return await inner.ConnectAsync(options, cancellationToken).ConfigureAwait(false);
			}
			catch (DeviceAuthenticationException) when (clock.Elapsed < window)
			{
				refusals++;
				counter?.Refused();
				string message = string.Create(CultureInfo.InvariantCulture, $"The node refused login attempt {refusals} of this connection after {clock.Elapsed.TotalSeconds:F0} s; trying again in {pause.TotalSeconds:F1} s.");
				TestContext.Current.TestOutputHelper?.WriteLine(message);
				TestContext.Current.SendDiagnosticMessage(message);
			}

			await Task.Delay(pause, cancellationToken).ConfigureAwait(false);
		}
	}
}

/// <summary>Registers <see cref="RefusedLoginRetryFactory"/> in a service collection that <c>AddNetTiller</c> has already filled.</summary>
internal static class RefusedLoginRetryServiceCollectionExtensions
{
	/// <summary>
	/// Wraps the unkeyed <see cref="IDeviceSessionFactory"/> of the collection in a <see cref="RefusedLoginRetryFactory"/>. <c>AddNetTiller</c> registers its factory with <c>TryAdd</c>, and the factory it registers
	/// is internal, so the retry wraps the registered one instead of replacing it and keeps its lifetime. The unkeyed factory also serves every credential domain that has none of its own once it is not the default implementation, which
	/// is what lets one wrapper cover all the domains of a host.
	/// </summary>
	/// <param name="services">The collection, after <c>AddNetTiller</c>.</param>
	/// <param name="counter">Counts the attempts and the refusals; <see langword="null"/> to count nothing.</param>
	/// <returns>The collection, for chaining.</returns>
	/// <exception cref="InvalidOperationException">The collection has no unkeyed factory registered by a factory delegate.</exception>
	public static IServiceCollection AddRefusedLoginRetry(this IServiceCollection services, RefusedLoginCounter? counter = null)
	{
		ArgumentNullException.ThrowIfNull(services);

		ServiceDescriptor? registered = services.LastOrDefault(static descriptor => descriptor.ServiceType == typeof(IDeviceSessionFactory) && !descriptor.IsKeyedService);
		Func<IServiceProvider, object>? create = registered?.ImplementationFactory;
		if (registered is null || create is null)
		{
			throw new InvalidOperationException("The collection has no unkeyed IDeviceSessionFactory registered by a factory; call AddNetTiller first.");
		}

		_ = services.Remove(registered);
		services.Add(ServiceDescriptor.Describe(typeof(IDeviceSessionFactory), provider => new RefusedLoginRetryFactory((IDeviceSessionFactory)create(provider), counter), registered.Lifetime));
		return services;
	}
}
