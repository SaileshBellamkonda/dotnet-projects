// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;

using GoldBull.Connections.Pipeline;
using GoldBull.Http;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Connections;

/// <summary>
/// Listens to every activity, measurement and log record while a connection with a secret in its address is used. Listeners see the whole process,
/// so each test looks for a marker of its own and, for what carries no address, for the port of its own server.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TelemetryLeakTests : IDisposable
{
	private readonly string _marker = "Zq9" + Guid.NewGuid().ToString("N");
	private readonly CancellationTokenSource _limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly ConcurrentQueue<(string Source, string Text)> _activities = new();
	private readonly ConcurrentQueue<(string Meter, string Text)> _measurements = new();
	private readonly CapturingLoggers _logs = new();
	private readonly ActivityListener _activityListener;
	private readonly MeterListener _meterListener = new();

	public TelemetryLeakTests()
	{
		_limit.CancelAfter(TimeSpan.FromSeconds(20));
		_activityListener = new ActivityListener
		{
			ShouldListenTo = static _ => true,
			Sample = static (ref _) => ActivitySamplingResult.AllDataAndRecorded,
			SampleUsingParentId = static (ref _) => ActivitySamplingResult.AllDataAndRecorded,
			ActivityStopped = activity => _activities.Enqueue((activity.Source.Name, Describe(activity))),
		};
		ActivitySource.AddActivityListener(_activityListener);

		_meterListener.InstrumentPublished = static (instrument, listener) => listener.EnableMeasurementEvents(instrument);
		_meterListener.SetMeasurementEventCallback<long>((instrument, value, tags, _) => Measured(instrument, value, tags));
		_meterListener.SetMeasurementEventCallback<int>((instrument, value, tags, _) => Measured(instrument, value, tags));
		_meterListener.SetMeasurementEventCallback<double>((instrument, value, tags, _) => Measured(instrument, value, tags));
		_meterListener.Start();
	}

	public void Dispose()
	{
		_activityListener.Dispose();
		_meterListener.Dispose();
		_logs.Dispose();
		_limit.Dispose();
	}

	// Shows that the listeners hear what a client says of a request, without which the other tests would pass on silence.
	[Fact]
	public async Task Send_ToALiteralAddress_IsInTheTelemetry()
	{
		using TokenServer server = new(static (_, _) => TokenServer.Response("200 OK", "{}"));
		using ConnectionHost host = Host(Address(server.Address.Port));

		using HttpResponseMessage response = await SendAsync(host);

		Assert.Contains(_activities, activity => activity.Source == "System.Net.Http" && activity.Text.Contains(_marker, StringComparison.Ordinal));
		Assert.Contains(_measurements, measurement => measurement.Meter == "System.Net.Http" && measurement.Text.Contains(PortTag(server.Address.Port), StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("200 OK")]
	[InlineData("500 Internal Server Error")]
	public async Task Send_ToASecretAddressThatAnswers_LeavesNoTraceOfIt(string status)
	{
		using TokenServer server = new((_, _) => TokenServer.Response(status, "{}"));
		string address = Address(server.Address.Port);
		using ConnectionHost host = Host("secret:config:Vault:Address", ("Vault:Address", address), ("Connections:crm:Retry:MaxRetries", "1"));

		using HttpResponseMessage response = await SendAsync(host);
		HttpRequestException? failure = response.IsSuccessStatusCode ? null : Assert.Throws<HttpRequestException>(response.EnsureSuccessStatusCode);

		Assert.NotEmpty(server.Requests);
		AssertHidden(address, server.Address.Port, failure);
	}

	[Fact]
	public async Task Send_ToASecretAddressThatRefusesTheConnection_FailsWithoutNamingIt()
	{
		int port = ClosedPort();
		string address = Address(port);
		using ConnectionHost host = Host("secret:config:Vault:Address", ("Vault:Address", address), ("Connections:crm:Retry:MaxRetries", "1"));

		ConnectionException exception = await Assert.ThrowsAsync<ConnectionException>(() => SendAsync(host));

		Assert.Equal(ConnectionFailureReason.Unreachable, exception.Reason);
		Assert.Null(exception.InnerException);
		AssertHidden(address, port, exception);
	}

	[Fact]
	public async Task Send_ToASecretAddressThatDoesNotAnswer_FailsWithoutNamingIt()
	{
		using TokenServer server = new();
		server.Hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously).Task;
		string address = Address(server.Address.Port);
		using ConnectionHost host = Host(
			"secret:config:Vault:Address",
			("Vault:Address", address), ("Connections:crm:Retry:MaxRetries", "0"), ("Connections:crm:Timeout", "00:00:00.5"));

		ConnectionException exception = await Assert.ThrowsAsync<ConnectionException>(() => SendAsync(host));

		Assert.Equal(ConnectionFailureReason.Timeout, exception.Reason);
		AssertHidden(address, server.Address.Port, exception);
	}

	// The transport ends the response early, which it reports with a failure of its own.
	[Fact]
	public async Task Send_ToASecretAddressThatBreaksOff_FailsWithoutNamingIt()
	{
		using TokenServer server = new(static (_, _) => "HTTP/1.1 200 OK\r\nContent-Length: 100\r\nConnection: close\r\n\r\n{");
		string address = Address(server.Address.Port);
		using ConnectionHost host = Host("secret:config:Vault:Address", ("Vault:Address", address), ("Connections:crm:Retry:MaxRetries", "0"));

		ConnectionException exception = await Assert.ThrowsAsync<ConnectionException>(() => SendAsync(host));

		Assert.Null(exception.InnerException);
		AssertHidden(address, server.Address.Port, exception);
	}

	[Theory]
	[InlineData("200 OK")]
	[InlineData("500 Internal Server Error")]
	public async Task Send_WithAnApiKeyInTheQuery_LeavesNoTraceOfTheKey(string status)
	{
		using TokenServer server = new((_, _) => TokenServer.Response(status, "{}"));
		using ConnectionHost host = Host(
			$"http://127.0.0.1:{Port(server.Address.Port)}/api/",
			("Connections:crm:Auth:Kind", "ApiKey"), ("Connections:crm:Auth:QueryParameter", "api_key"), ("Connections:crm:Auth:Key", _marker),
			("Connections:crm:Retry:MaxRetries", "0"));

		using HttpResponseMessage response = await SendAsync(host);

		Assert.Contains("api_key=" + _marker, Assert.Single(server.Requests), StringComparison.Ordinal);
		// The metrics of .NET name the host and the port, which are no secret here
		Assert.DoesNotContain(_activities, activity => activity.Text.Contains(_marker, StringComparison.Ordinal));
		Assert.DoesNotContain(_activities, activity => activity.Source == "System.Net.Http" && activity.Text.Contains(PortTag(server.Address.Port), StringComparison.Ordinal));
		Assert.DoesNotContain(_measurements, entry => entry.Text.Contains(_marker, StringComparison.Ordinal));
		Assert.DoesNotContain(_logs.Entries, entry => entry.Contains(_marker, StringComparison.Ordinal));
	}

	[Fact]
	public async Task Send_WithASecretTokenAddress_LeavesNoTraceOfIt()
	{
		using TokenServer tokens = new();
		using TokenServer server = new(static (_, _) => TokenServer.Response("200 OK", "{}"));
		string tokenAddress = $"http://127.0.0.1:{Port(tokens.Address.Port)}/{_marker}/token";
		using ConnectionHost host = Host(
			$"http://127.0.0.1:{Port(server.Address.Port)}/api/",
			("Connections:crm:Auth:Kind", "OAuth2"), ("Connections:crm:Auth:ClientId", "client"), ("Connections:crm:Auth:ClientSecret", "secret"),
			("Connections:crm:Auth:TokenUrl", "secret:config:Vault:TokenUrl"), ("Vault:TokenUrl", tokenAddress));

		using HttpResponseMessage response = await SendAsync(host);

		Assert.Single(tokens.Requests);
		AssertHidden(tokenAddress, tokens.Address.Port, failure: null);
	}

	// The transport of the guarded handler is changed to silence it, so what the guard rests on is checked afterwards: the handler as a whole and,
	// past its check of names and literals, the check that the transport makes when it connects.
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Apply_ToAGuardedHandler_LeavesTheGuardRefusing(bool address)
	{
		using TcpListener listener = new(IPAddress.Loopback, 0);
		listener.Start();
		Uri target = new($"http://127.0.0.1:{Port(((IPEndPoint)listener.LocalEndpoint).Port)}/");
		using HttpMessageHandler guarded = OutboundAddressGuard.CreateHandler(new OutboundAddressGuardOptions());
		SocketsHttpHandler transport = Assert.IsType<SocketsHttpHandler>(Assert.IsAssignableFrom<DelegatingHandler>(guarded).InnerHandler);
		Func<SocketsHttpConnectionContext, CancellationToken, ValueTask<Stream>>? connect = transport.ConnectCallback;

		HiddenTelemetry.Apply(guarded, address);

		Assert.Same(connect, transport.ConnectCallback);
		Assert.Null(transport.PlaintextStreamFilter);
		Assert.False(transport.AllowAutoRedirect);
		Assert.False(transport.UseCookies);
		Assert.False(transport.UseProxy);
		using HttpMessageInvoker whole = new(guarded, disposeHandler: false);
		using HttpRequestMessage first = new(HttpMethod.Get, target);
		_ = await Assert.ThrowsAsync<OutboundAddressBlockedException>(() => whole.SendAsync(first, _limit.Token));
		using HttpMessageInvoker alone = new(transport, disposeHandler: false);
		using HttpRequestMessage second = new(HttpMethod.Get, target);
		HttpRequestException refused = await Assert.ThrowsAsync<HttpRequestException>(() => alone.SendAsync(second, _limit.Token));
		Assert.IsType<OutboundAddressBlockedException>(refused.InnerException);
		Assert.False(listener.Pending());
	}

	private static string Port(int port) => port.ToString(CultureInfo.InvariantCulture);

	private static string PortTag(int port) => $"server.port={Port(port)} ";

	private static string Describe(Activity activity) => string.Join(
		' ',
		[
			activity.OperationName,
			activity.DisplayName,
			activity.StatusDescription,
			.. activity.TagObjects.Select(static tag => $"{tag.Key}={tag.Value}"),
			.. activity.Baggage.Select(static entry => $"{entry.Key}={entry.Value}"),
			.. activity.Events.SelectMany(static happened => happened.Tags.Select(tag => $"{happened.Name}:{tag.Key}={tag.Value}")),
			string.Empty,
		]);

	private static int ClosedPort()
	{
		using TcpListener listener = new(IPAddress.Loopback, 0);
		listener.Start();
		int port = ((IPEndPoint)listener.LocalEndpoint).Port;
		listener.Stop();
		return port;
	}

	private string Address(int port) => $"http://127.0.0.1:{Port(port)}/hooks/{_marker}/?sig={_marker}query";

	private void Measured<T>(Instrument instrument, T value, ReadOnlySpan<KeyValuePair<string, object?>> tags)
	{
		StringBuilder text = new($"{instrument.Name}={value}");
		foreach (KeyValuePair<string, object?> tag in tags)
		{
			_ = text.Append(CultureInfo.InvariantCulture, $" {tag.Key}={tag.Value}");
		}

		_measurements.Enqueue((instrument.Meter.Name, text.Append(' ').ToString()));
	}

	private ConnectionHost Host(string baseAddress, params (string Key, string Value)[] more)
	{
		Dictionary<string, string?> settings = new(StringComparer.Ordinal)
		{
			["Connections:crm:Type"] = "http",
			["Connections:crm:BaseAddress"] = baseAddress,
			["Connections:crm:Network:AllowLoopback"] = "true",
		};
		foreach ((string key, string value) in more)
		{
			settings[key] = value;
		}

		return new ConnectionHost(settings, _logs.AddTo);
	}

	private async Task<HttpResponseMessage> SendAsync(ConnectionHost host)
	{
		HttpClient client = await host.Services.GetRequiredService<IConnectionHttpClientProvider>()
			.GetClientAsync("crm", "Step", _limit.Token)
			.ConfigureAwait(false);
		return await client.GetAsync(new Uri(string.Empty, UriKind.Relative), _limit.Token).ConfigureAwait(false);
	}

	// Neither the marker nor the address is anywhere, and the client has said nothing of its requests under the names that .NET uses
	private void AssertHidden(string address, int port, Exception? failure)
	{
		_meterListener.RecordObservableInstruments();
		string[] heard = [.. _activities.Select(static activity => activity.Text), .. _measurements.Select(static entry => entry.Text), .. _logs.Entries, failure?.ToString() ?? string.Empty];

		Assert.DoesNotContain(heard, text => text.Contains(_marker, StringComparison.Ordinal));
		Assert.DoesNotContain(heard, text => text.Contains(address, StringComparison.Ordinal));

		Assert.DoesNotContain(_activities, activity => activity.Source == "System.Net.Http" && activity.Text.Contains(PortTag(port), StringComparison.Ordinal));
		Assert.DoesNotContain(_measurements, entry => entry.Meter == "System.Net.Http" && entry.Text.Contains(PortTag(port), StringComparison.Ordinal));
	}
}
