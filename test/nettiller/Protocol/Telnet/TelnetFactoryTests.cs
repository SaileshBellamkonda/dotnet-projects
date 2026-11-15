// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GoldBull.NetTiller.Protocol.Telnet;

/// <summary>
/// A logger that keeps what was logged.
/// </summary>
internal sealed class RecordingLogger : ILogger
{
	private readonly ConcurrentQueue<(LogLevel Level, EventId Id, string Message)> _entries = new();

	/// <summary>Gets what was logged, in order.</summary>
	/// <value>The entries.</value>
	internal IReadOnlyList<(LogLevel Level, EventId Id, string Message)> Entries => [.. _entries];

	/// <inheritdoc/>
	public IDisposable? BeginScope<TState>(TState state)
		where TState : notnull => null;

	/// <inheritdoc/>
	public bool IsEnabled(LogLevel logLevel) => true;

	/// <inheritdoc/>
	public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
	{
		ArgumentNullException.ThrowIfNull(formatter);

		_entries.Enqueue((logLevel, eventId, formatter(state, exception)));
	}
}

/// <summary>
/// The opt-in: Telnet is refused before anything is opened unless it was switched on, and the factory reads the switch at every connect.
/// </summary>
public sealed class TelnetFactoryTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task NotAllowed_IsRefused_WithAFixedMessage_BeforeASocketIsOpened()
	{
		await using LoopbackDevice device = new();
		TelnetTransportFactory factory = new(static () => new TelnetOptions());

		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await factory.CreateAsync(TelnetHarness.Request(device.Port), Ct));

		Assert.Equal(TelnetTransportFactory.DISABLED_MESSAGE, failure.Message);
		Assert.Contains("TelnetOptions.Allow", failure.Message, StringComparison.Ordinal);
		await Task.Delay(200, Ct);
		Assert.False(device.HasPendingConnection);
	}

	[Fact]
	public async Task AConnectionWithoutAShell_IsRefused_BeforeASocketIsOpened()
	{
		await using LoopbackDevice device = new();
		TelnetTransportFactory factory = TelnetHarness.AllowedFactory();
		DeviceTransportRequest withoutShell = new()
		{
			Host = "127.0.0.1",
			Port = device.Port,
			DeviceType = "cisco_ios",
			OpenShell = false,
		};

		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await factory.CreateAsync(withoutShell, Ct));

		Assert.Contains("without one is not available", failure.Message, StringComparison.Ordinal);
		await Task.Delay(200, Ct);
		Assert.False(device.HasPendingConnection);
	}

	[Fact]
	public async Task AConnectionWithoutAShell_IsRefused_WithAdviceThatPointsAtTheProtocolVerbs()
	{
		await using LoopbackDevice device = new();
		TelnetTransportFactory factory = TelnetHarness.AllowedFactory();
		DeviceTransportRequest withoutShell = new()
		{
			Host = "127.0.0.1",
			Port = device.Port,
			DeviceType = "cisco_ios",
			OpenShell = false,
		};

		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await factory.CreateAsync(withoutShell, Ct));

		// A device type names a platform and no protocol, so the text cannot advise another device type.
		Assert.DoesNotContain("device type", failure.Message, StringComparison.OrdinalIgnoreCase);
		Assert.Contains("Use...Protocol", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void Allow_IsOff_ByDefault() => Assert.False(new TelnetOptions().Allow);

	[Fact]
	public async Task NotAllowed_IsCheckedBeforeTheRequest_SoNoOtherDetailLeaks()
	{
		TelnetTransportFactory factory = new(static () => new TelnetOptions());
		DeviceTransportRequest invalid = new() { Host = " ", Port = 0, DeviceType = "linux", Password = "hunter2-secret" };

		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await factory.CreateAsync(invalid, Ct));

		Assert.DoesNotContain("hunter2", failure.ToString(), StringComparison.Ordinal);
	}

	[Fact]
	public async Task Allowed_Connects_AndTheSwitchIsReadAtEveryConnect()
	{
		await using LoopbackDevice device = new();
		TelnetOptions options = new();
		TelnetTransportFactory factory = new(() => options);

		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await factory.CreateAsync(TelnetHarness.Request(device.Port), Ct));
		options.Allow = true;
		await using IDeviceTransport transport = await factory.CreateAsync(TelnetHarness.Request(device.Port), Ct);
		_ = await device.AcceptAsync(Ct);

		Assert.True(transport.IsAlive);
		Assert.Equal("telnet", factory.Name);
	}

	[Fact]
	public async Task InvalidRequest_IsRefused_BeforeASocketIsOpened()
	{
		await using LoopbackDevice device = new();
		DeviceTransportRequest invalid = TelnetHarness.Request(0);

		_ = await Assert.ThrowsAsync<ArgumentException>(async () => await TelnetHarness.AllowedFactory().CreateAsync(invalid, Ct));
		_ = await Assert.ThrowsAsync<ArgumentNullException>(async () => await TelnetHarness.AllowedFactory().CreateAsync(null!, Ct));
		Assert.False(device.HasPendingConnection);
	}

	[Fact]
	public async Task AlreadyCancelledToken_OpensNoSocket()
	{
		await using LoopbackDevice device = new();
		using CancellationTokenSource cancel = new();
		await cancel.CancelAsync();

		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await TelnetHarness.AllowedFactory().CreateAsync(TelnetHarness.Request(device.Port), cancel.Token));

		await Task.Delay(200, Ct);
		Assert.False(device.HasPendingConnection);
	}

	[Fact]
	public async Task ConnectionTimeout_IsATimeout_NotACancellation()
	{
		await using LoopbackDevice device = new();

		// A clock whose timers fire the moment they are created, so the connection timeout has elapsed before the connect starts.
		DeviceConnectTimeoutException failure = await Assert.ThrowsAsync<DeviceConnectTimeoutException>(
			async () => await TelnetHarness.AllowedFactory().CreateAsync(TelnetHarness.Request(device.Port, timeProvider: new ExpiredTimeProvider()), Ct));

		Assert.Contains($"127.0.0.1:{device.Port}", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void Factory_RefusesNullOptions() => _ = Assert.Throws<ArgumentNullException>(static () => new TelnetTransportFactory(null!));

	private sealed class ExpiredTimeProvider : TimeProvider
	{
		public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
		{
			callback(state);
			return new NoTimer();
		}

		private sealed class NoTimer : ITimer
		{
			public bool Change(TimeSpan dueTime, TimeSpan period) => true;

			public void Dispose()
			{
			}

			public ValueTask DisposeAsync() => ValueTask.CompletedTask;
		}
	}
}

/// <summary>
/// Registering the Telnet transport on a NetTiller builder.
/// </summary>
public sealed class TelnetRegistrationTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public void UseTelnetProtocol_RegistersTheFactory_ButDoesNotSwitchTelnetOn()
	{
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseTelnetProtocol();
		using ServiceProvider provider = services.BuildServiceProvider();

		IDeviceTransportFactory factory = Assert.Single(provider.GetServices<IDeviceTransportFactory>());

		Assert.Equal("telnet", factory.Name);
		Assert.False(provider.GetRequiredService<IOptionsMonitor<TelnetOptions>>().CurrentValue.Allow);
	}

	[Fact]
	public async Task RegisteredFactory_RefusesUntilTheOptInIsSet()
	{
		await using LoopbackDevice device = new();
		ServiceCollection refusing = new();
		_ = refusing.AddNetTillerWithDefaultDrivers().UseTelnetProtocol();
		ServiceCollection allowing = new();
		_ = allowing.AddNetTillerWithDefaultDrivers().UseTelnetProtocol(static options => options.Allow = true);
		using ServiceProvider refusingProvider = refusing.BuildServiceProvider();
		using ServiceProvider allowingProvider = allowing.BuildServiceProvider();

		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await refusingProvider.GetServices<IDeviceTransportFactory>().Single().CreateAsync(TelnetHarness.Request(device.Port), Ct));
		await using IDeviceTransport transport = await allowingProvider.GetServices<IDeviceTransportFactory>().Single().CreateAsync(TelnetHarness.Request(device.Port), Ct);
		_ = await device.AcceptAsync(Ct);

		Assert.True(transport.IsAlive);
	}

	[Fact]
	public void UseTelnetProtocol_Twice_AddsNoSecondFactory()
	{
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		_ = builder.UseTelnetProtocol();
		_ = builder.UseTelnetProtocol(static options => options.Allow = true);
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Single(provider.GetServices<IDeviceTransportFactory>());
		Assert.True(provider.GetRequiredService<IOptionsMonitor<TelnetOptions>>().CurrentValue.Allow);
	}

	[Fact]
	public void UseTelnetProtocol_ForAKeyedDomain_RegistersAKeyedFactory_WithOptionsOfThatName()
	{
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseTelnetProtocol();
		_ = services.AddNetTiller(serviceKey: "lab").UseTelnetProtocol(static options => options.Allow = true);
		using ServiceProvider provider = services.BuildServiceProvider();

		IDeviceTransportFactory unkeyed = Assert.Single(provider.GetServices<IDeviceTransportFactory>());
		IDeviceTransportFactory? keyed = provider.GetKeyedService<IDeviceTransportFactory>("lab");

		Assert.NotNull(keyed);
		Assert.NotSame(unkeyed, keyed);
		IOptionsMonitor<TelnetOptions> monitor = provider.GetRequiredService<IOptionsMonitor<TelnetOptions>>();
		Assert.False(monitor.CurrentValue.Allow);
		Assert.True(monitor.Get("lab").Allow);
	}

	[Fact]
	public void UseTelnetProtocol_FromConfiguration_BindsTheSwitch()
	{
		IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["NetTiller:Telnet:Allow"] = "true" }).Build();
		ServiceCollection services = new();
		_ = services.AddSingleton(configuration);
		_ = services.AddNetTillerWithDefaultDrivers().UseTelnetProtocol("NetTiller:Telnet");
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.True(provider.GetRequiredService<IOptionsMonitor<TelnetOptions>>().CurrentValue.Allow);
	}

	[Fact]
	public void UseTelnetProtocol_RefusesBadArguments()
	{
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();

		_ = Assert.Throws<ArgumentNullException>(static () => NetTillerTelnetBuilderExtensions.UseTelnetProtocol(null!));
		_ = Assert.Throws<ArgumentException>(() => builder.UseTelnetProtocol(" "));
	}
}
