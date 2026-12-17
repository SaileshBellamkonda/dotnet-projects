// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Xunit.Sdk;

namespace GoldBull.Integration.NetTiller.Standalone;

public sealed partial class RouterLabTests
{
	/// <summary>Verifies that a login the node refuses is tried again, and that the retry stops at the first outcome that is not a refusal.</summary>
	[Fact]
	public async Task RefusedLoginRetry_WhenTheLoginIsRefusedTwice_TriesThreeTimesAndPassesOnTheOtherOutcome()
	{
		// Arrange
		ScriptedFactory inner = new(new DeviceAuthenticationException("refused"), new DeviceAuthenticationException("refused"), new DeviceConnectTimeoutException("another outcome"));
		RefusedLoginRetryFactory factory = new(inner, TimeSpan.FromMilliseconds(5), TimeSpan.FromSeconds(30));

		// Act
		DeviceConnectTimeoutException outcome = await Assert.ThrowsAsync<DeviceConnectTimeoutException>(() => factory.ConnectAsync(Connection(), TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal("another outcome", outcome.Message);
		Assert.Equal(3, inner.Attempts);
	}

	/// <summary>Verifies that a failure that is not a refused login is not retried.</summary>
	[Fact]
	public async Task RefusedLoginRetry_WhenTheFailureIsNotAnAuthenticationFailure_DoesNotTryAgain()
	{
		// Arrange
		ScriptedFactory inner = new(new DeviceConnectTimeoutException("no answer"));
		RefusedLoginRetryFactory factory = new(inner, TimeSpan.FromMilliseconds(5), TimeSpan.FromSeconds(30));

		// Act
		_ = await Assert.ThrowsAsync<DeviceConnectTimeoutException>(() => factory.ConnectAsync(Connection(), TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal(1, inner.Attempts);
	}

	/// <summary>Verifies that a login that stays refused fails with the authentication failure once the window is over, so that a wrong password is still reported.</summary>
	[Fact]
	public async Task RefusedLoginRetry_WhenTheLoginStaysRefused_FailsOnceTheWindowIsOver()
	{
		// Arrange
		ScriptedFactory inner = new(new DeviceAuthenticationException("refused"));
		RefusedLoginRetryFactory factory = new(inner, TimeSpan.FromMilliseconds(5), TimeSpan.FromMilliseconds(100));

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => factory.ConnectAsync(Connection(), TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal("refused", failure.Message);
		Assert.True(inner.Attempts > 1, $"The login was tried {inner.Attempts} time(s).");
	}

	/// <summary>Verifies that the counter of the retry factory counts every attempt, and the attempts the router refused apart from the others, so that a test can report what a scenario cost.</summary>
	[Fact]
	public async Task RefusedLoginRetry_CountsTheAttemptsAndTheRefusals()
	{
		// Arrange
		ScriptedFactory inner = new(new DeviceAuthenticationException("refused"), new DeviceAuthenticationException("refused"), new DeviceConnectTimeoutException("another outcome"));
		RefusedLoginCounter counter = new();
		RefusedLoginRetryFactory factory = new(inner, TimeSpan.FromMilliseconds(5), TimeSpan.FromSeconds(30), counter);

		// Act
		_ = await Assert.ThrowsAsync<DeviceConnectTimeoutException>(() => factory.ConnectAsync(Connection(), TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal(3, counter.Attempts);
		Assert.Equal(2, counter.Refusals);
		Assert.Equal("3 login attempt(s), 2 refused", counter.ToString());
	}

	/// <summary>Verifies that the registration wraps the session factory that <c>AddNetTiller</c> registered: a client resolves the retrying factory, and a login the router refuses is retried through it.</summary>
	[Fact]
	public async Task AddRefusedLoginRetry_WrapsTheRegisteredFactory()
	{
		// Arrange
		ScriptedFactory inner = new(new DeviceAuthenticationException("refused"), new DeviceConnectTimeoutException("another outcome"));
		RefusedLoginCounter counter = new();
		ServiceCollection services = new();
		_ = services.AddSingleton<IDeviceSessionFactory>(_ => inner);

		// Act
		_ = services.AddRefusedLoginRetry(counter);
		using ServiceProvider provider = services.BuildServiceProvider();
		IDeviceSessionFactory resolved = provider.GetRequiredService<IDeviceSessionFactory>();
		_ = await Assert.ThrowsAsync<DeviceConnectTimeoutException>(() => resolved.ConnectAsync(Connection(), TestContext.Current.CancellationToken));

		// Assert
		Assert.IsType<RefusedLoginRetryFactory>(resolved);
		Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IDeviceSessionFactory));
		Assert.Equal(2, inner.Attempts);
		Assert.Equal(1, counter.Refusals);
	}

	/// <summary>Verifies that the registration refuses a collection that has no factory to wrap, or one that a keyed registration alone provides, instead of silently doing nothing.</summary>
	[Fact]
	public void AddRefusedLoginRetry_WithoutAnUnkeyedFactory_Throws()
	{
		// Arrange
		ServiceCollection empty = new();
		ServiceCollection keyed = new();
		_ = keyed.AddKeyedSingleton<IDeviceSessionFactory>("domain", (_, _) => new ScriptedFactory());

		// Act / Assert
		_ = Assert.Throws<InvalidOperationException>(() => empty.AddRefusedLoginRetry());
		_ = Assert.Throws<InvalidOperationException>(() => keyed.AddRefusedLoginRetry());
	}

	/// <summary>A session factory that fails as told: the n-th attempt throws the n-th exception, and the last exception is thrown again for every attempt after that.</summary>
	/// <param name="failures">The exceptions to throw, in order.</param>
	private sealed class ScriptedFactory(params Exception[] failures) : IDeviceSessionFactory
	{
		private int _attempts;

		/// <summary>Gets how many times a session was asked for.</summary>
		public int Attempts => Volatile.Read(ref _attempts);

		/// <inheritdoc/>
		public Task<DeviceSession> ConnectAsync(DeviceConnectionOptions options, CancellationToken cancellationToken = default)
		{
			int attempt = Interlocked.Increment(ref _attempts);
			return Task.FromException<DeviceSession>(failures[Math.Min(attempt, failures.Length) - 1]);
		}
	}
}
